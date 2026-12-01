import { describe, it, expect, vi, beforeEach } from 'vitest'
import axios from 'axios'

const posthog = await import('./posthogSelvbook.cjs')
const axiosPost = vi.fn()

type Outputs = {
  posthog_status?: string
  http_status?: string
  event_sent?: string
}

async function runMain(inputFields: Record<string, string>): Promise<Outputs> {
  const result = (await posthog.main({ inputFields })) as {
    outputFields: Outputs
  }
  return result.outputFields
}

const BASE = {
  konverteringspunkt__c: 'Diamant: Selvbook',
  posthog_distinct_id: 'ph-user-1',
  cookie_consent_statistics: 'true',
  hs_object_id: '999',
  hs_object_source_label: 'Omlægningsberegner_v5',
}

beforeEach(() => {
  axiosPost.mockReset()
  axiosPost.mockResolvedValue({ status: 200, data: 'ok' })
  posthog.setHttpPostForTests(axiosPost)
})

describe('posthogSelvbook', () => {
  it('sends conversion_selvbook when distinct id and statistics consent are present', async () => {
    const outputs = await runMain(BASE)
    expect(outputs).toEqual({
      posthog_status: 'sent',
      http_status: '200',
      event_sent: 'conversion_selvbook',
    })
    expect(axiosPost).toHaveBeenCalledWith(
      posthog.POSTHOG_CAPTURE_URL,
      expect.objectContaining({
        event: 'conversion_selvbook',
        distinct_id: 'ph-user-1',
      }),
      expect.any(Object),
    )
  })

  it('returns failed on a timeout, which HubSpot does not retry', async () => {
    axiosPost.mockRejectedValue(new axios.AxiosError('timeout of 8000ms exceeded', 'ECONNABORTED'))
    expect(await runMain(BASE)).toEqual({
      posthog_status: 'failed',
      http_status: 'error',
      event_sent: '',
    })
  })

  it('throws a 5xx for HubSpot to retry, without the request config', async () => {
    const failure = new axios.AxiosError(
      'Request failed',
      'ERR_BAD_RESPONSE',
      { data: '{"distinct_id":"ph-user-1"}' } as never,
      undefined,
      {
        status: 503,
      } as never,
    )
    axiosPost.mockRejectedValue(failure)
    const thrown = await posthog.main({ inputFields: BASE }).catch((error: unknown) => error)
    // The .cjs file loads axios's CommonJS build, so compare by shape, not class.
    expect(thrown).toMatchObject({ isAxiosError: true, response: { status: 503 } })
    expect((thrown as { config?: unknown }).config).toBeUndefined()
  })

  it('skips without distinct id', async () => {
    const outputs = await runMain({ ...BASE, posthog_distinct_id: '' })
    expect(outputs.posthog_status).toBe('skipped_no_distinct_id')
    expect(axiosPost).not.toHaveBeenCalled()
  })

  it('skips without statistics consent', async () => {
    const outputs = await runMain({ ...BASE, cookie_consent_statistics: 'false' })
    expect(outputs.posthog_status).toBe('skipped_no_statistics_consent')
    expect(axiosPost).not.toHaveBeenCalled()
  })

  it('skips wrong konverteringspunkt', async () => {
    const outputs = await runMain({ ...BASE, konverteringspunkt__c: 'Guld' })
    expect(outputs.posthog_status).toBe('skipped_wrong_conversion_point')
    expect(axiosPost).not.toHaveBeenCalled()
  })
})
