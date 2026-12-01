import { describe, it, expect, vi, beforeEach } from 'vitest'
import axios from 'axios'

const sgtm = await import('./sgtmConversion.cjs')
const axiosPost = vi.fn()

function timeoutError() {
  return new axios.AxiosError('timeout of 6000ms exceeded', 'ECONNABORTED')
}

type Outputs = {
  sgtm_status?: string
  http_status?: string
  event_sent?: string
}

async function runMain(inputFields: Record<string, string>): Promise<Outputs> {
  const result = (await sgtm.main({ inputFields })) as { outputFields: Outputs }
  return result.outputFields
}

async function runSend(inputFields: Record<string, string>, eventName: string): Promise<Outputs> {
  const result = (await sgtm.sendConversion(inputFields, eventName)) as {
    outputFields: Outputs
  }
  return result.outputFields
}

async function runMainExpectingThrow(inputFields: Record<string, string>) {
  return { run: sgtm.main({ inputFields }) }
}

const CONSENTED_CONTACT = {
  email: 'test@example.com',
  phone: '12345678',
  mobilephone: '',
  firstname: 'Test',
  lastname: 'User',
  address: 'Testvej 1',
  city: 'København',
  zip: '2100',
  country: 'Danmark',
  ga: 'GA1.1.111',
  ga_session: 'GS1.1.222',
  fbp: 'fb.1.1786099056123.1098765432',
  fbc: 'fb.1.1786099056123.IwAR2dummy',
  gcl_au: '1.1.1234567890.1786099056',
  ttp: '2Kd9XqDummyTtpValue0000',
  li_fat_id: 'li-uuid-from-contact',
  np_partnership_attr: 'savier-partnership-value',
  landing_page: 'https://laaneberegner.finobo.dk/?utm_content=hero',
  page_location: 'https://laaneberegner.finobo.dk/',
  cookie_consent_marketing: 'true',
  cookie_consent_statistics: 'true',
  hs_object_id: '12345',
}

function sentEvents(): string[] {
  return axiosPost.mock.calls.map((call) => call[1].event_name)
}

beforeEach(() => {
  axiosPost.mockReset()
  axiosPost.mockResolvedValue({ status: 200, data: 'ok' })
  sgtm.setHttpPostForTests(axiosPost)
})

describe('endpoint', () => {
  it('posts to the HubSpot sGTM endpoint', () => {
    expect(sgtm.SGTM_URL).toBe('https://etskrrwe.finobo.dk/hs')
  })
})

describe('main', () => {
  it("sends the workflow's EVENT_NAME, whatever the current value is", async () => {
    const outputs = await runMain({
      ...CONSENTED_CONTACT,
      konverteringspunkt__c: 'Diamant: Omlægningsberegner_v5',
    })
    expect(outputs).toEqual({
      sgtm_status: 'sent',
      http_status: '200',
      event_sent: sgtm.EVENT_NAME,
    })
    expect(sentEvents()).toEqual([sgtm.EVENT_NAME])
  })

  it('ships with EVENT_NAME set to a known conversion', () => {
    expect(sgtm.CONVERSIONS).toContain(sgtm.EVENT_NAME)
  })
})

describe('sendConversion', () => {
  it.each(['guld', 'diamant', 'selvbook'])('sends %s with marketing consent', async (eventName) => {
    const outputs = await runSend(CONSENTED_CONTACT, eventName)
    expect(outputs).toEqual({
      sgtm_status: 'sent',
      http_status: '200',
      event_sent: eventName,
    })
    expect(sentEvents()).toEqual([eventName])
  })

  it('lets one lead send guld, diamant and selvbook in a row', async () => {
    for (const eventName of ['guld', 'diamant', 'selvbook']) {
      await runSend(CONSENTED_CONTACT, eventName)
    }
    expect(sentEvents()).toEqual(['guld', 'diamant', 'selvbook'])
  })

  it.each(['false', '', undefined])(
    'sends nothing without marketing consent (%j)',
    async (consent) => {
      const outputs = await runSend(
        { ...CONSENTED_CONTACT, cookie_consent_marketing: consent as string },
        'diamant',
      )
      expect(outputs).toEqual({
        sgtm_status: 'skipped_no_marketing_consent',
        http_status: '',
        event_sent: '',
      })
      expect(axiosPost).not.toHaveBeenCalled()
    },
  )

  it('fails once, without a POST or a retry, when EVENT_NAME is not a known conversion', async () => {
    const outputs = await runSend(CONSENTED_CONTACT, 'lead')
    expect(outputs).toEqual({
      sgtm_status: 'failed',
      http_status: '',
      event_sent: '',
    })
    expect(axiosPost).not.toHaveBeenCalled()
  })
})

describe('buildSgtmPayload', () => {
  it('matches the agreed payload shape', () => {
    const payload = sgtm.buildSgtmPayload(
      {
        ...CONSENTED_CONTACT,
        gclid: 'gclid-1',
        fbclid: 'IwAR-1',
        ttclid: 'tt-1',
        utm_source__c: 'google',
        utm_medium__c: 'cpc',
        utm_campaign__c: 'brand',
        utm_content__c: 'hero',
      },
      'guld',
    )
    expect(payload).toMatchObject({
      event_name: 'guld',
      lead_source: 'laaneberegner',
      consent: { marketing: true, statistics: true },
      _ga: 'GA1.1.111',
      _ga_PK2HK1D1XV: 'GS1.1.222',
      _fbp: 'fb.1.1786099056123.1098765432',
      _fbc: 'fb.1.1786099056123.IwAR2dummy',
      _gcl_au: '1.1.1234567890.1786099056',
      _ttp: '2Kd9XqDummyTtpValue0000',
      li_fat_id: 'li-uuid-from-contact',
      np_partnership_attr: 'savier-partnership-value',
      gclid: 'gclid-1',
      fbclid: 'IwAR-1',
      ttclid: 'tt-1',
      utm_source: 'google',
      utm_medium: 'cpc',
      utm_campaign: 'brand',
      utm_content: 'hero',
      user_data: {
        email_address: 'test@example.com',
        phone_number: '+4512345678',
        address: {
          first_name: 'Test',
          city: 'København',
          postal_code: '2100',
          country: 'DK',
        },
      },
    })
    expect(payload.landing_page).toContain('utm_content=hero')
    expect(payload.timestamp_micros).toMatch(/^\d+$/)
  })

  it('builds a stable event_id from contact, event and day', () => {
    const nowMs = Date.UTC(2026, 8, 30, 6, 50)
    const payload = sgtm.buildSgtmPayload(CONSENTED_CONTACT, 'diamant', nowMs)
    expect(payload.event_id).toBe('12345_diamant_2026-09-30')
    expect(payload.timestamp_micros).toBe(String(nowMs * 1000))
  })

  // Beregneren sender "Danmark" (DSB-142); kontakter oprettet før det har
  // "Denmark". Begge skal blive til ISO-koden, ellers taber Google/Meta
  // adressematchet.
  it('maps both Danmark and Denmark to DK', () => {
    for (const country of ['Danmark', 'Denmark', 'danmark']) {
      const payload = sgtm.buildSgtmPayload({ ...CONSENTED_CONTACT, country }, 'guld')
      expect(payload.user_data.address.country).toBe('DK')
    }
  })

  it('sends the stored IP address and user agent as ip and user_agent', () => {
    const payload = sgtm.buildSgtmPayload(
      {
        ...CONSENTED_CONTACT,
        client_ip_address: '203.0.113.7',
        client_user_agent: 'Mozilla/5.0 Safari/605.1.15',
      },
      'guld',
    )
    expect(payload.ip).toBe('203.0.113.7')
    expect(payload.user_agent).toBe('Mozilla/5.0 Safari/605.1.15')
  })

  it('leaves out ip and user_agent when the contact has none (for example a direct booking)', () => {
    const payload = sgtm.buildSgtmPayload(CONSENTED_CONTACT, 'selvbook')
    expect(payload).not.toHaveProperty('ip')
    expect(payload).not.toHaveProperty('user_agent')
  })

  it('leaves out event_id when hs_object_id is missing', () => {
    const payload = sgtm.buildSgtmPayload({ ...CONSENTED_CONTACT, hs_object_id: '' }, 'guld')
    expect(payload).not.toHaveProperty('event_id')
  })

  it('leaves out GA identifiers without statistics consent', () => {
    const payload = sgtm.buildSgtmPayload(
      { ...CONSENTED_CONTACT, cookie_consent_statistics: 'false' },
      'guld',
    )
    expect(payload.consent).toEqual({ marketing: true, statistics: false })
    expect(payload).not.toHaveProperty('_ga')
    expect(payload).not.toHaveProperty('_ga_PK2HK1D1XV')
  })

  it('never builds _fbc from fbclid', () => {
    const payload = sgtm.buildSgtmPayload(
      { ...CONSENTED_CONTACT, fbc: '', fbclid: 'IwAR123' },
      'guld',
    )
    expect(payload).not.toHaveProperty('_fbc')
    expect(payload.fbclid).toBe('IwAR123')
  })

  it('omits np_partnership_attr from payload when contact property is empty', () => {
    const payload = sgtm.buildSgtmPayload({ ...CONSENTED_CONTACT, np_partnership_attr: '' }, 'guld')
    expect(payload).not.toHaveProperty('np_partnership_attr')
    expect(payload.li_fat_id).toBe('li-uuid-from-contact')
  })

  it('includes leadscore_farve when set on the contact', () => {
    const payload = sgtm.buildSgtmPayload({ ...CONSENTED_CONTACT, leadscore_farve: 'grøn' }, 'guld')
    expect(payload.leadscore_farve).toBe('grøn')
    expect(payload.event_name).toBe('guld')
  })

  it('omits leadscore_farve when empty or missing and still builds the event', () => {
    const empty = sgtm.buildSgtmPayload({ ...CONSENTED_CONTACT, leadscore_farve: '' }, 'diamant')
    expect(empty).not.toHaveProperty('leadscore_farve')
    expect(empty.event_name).toBe('diamant')

    const missing = sgtm.buildSgtmPayload(CONSENTED_CONTACT, 'selvbook')
    expect(missing).not.toHaveProperty('leadscore_farve')
    expect(missing.event_name).toBe('selvbook')
  })

  it('falls back through gclid, gclid__c and hs_google_click_id', () => {
    const fromCustom = sgtm.buildSgtmPayload({ ...CONSENTED_CONTACT, gclid__c: 'custom' }, 'guld')
    const fromHubSpot = sgtm.buildSgtmPayload(
      { ...CONSENTED_CONTACT, hs_google_click_id: 'hs-gclid' },
      'guld',
    )
    expect(fromCustom.gclid).toBe('custom')
    expect(fromHubSpot.gclid).toBe('hs-gclid')
  })

  it('falls back to hs_facebook_click_id and ignores the Lead Ads UTM set', () => {
    const payload = sgtm.buildSgtmPayload(
      {
        ...CONSENTED_CONTACT,
        hs_facebook_click_id: 'hs-fbclid',
        utm_source: 'leadads',
      },
      'guld',
    )
    expect(payload.fbclid).toBe('hs-fbclid')
    expect(payload).not.toHaveProperty('utm_source')
  })

  it('rejects an unknown event name', () => {
    expect(() => sgtm.buildSgtmPayload(CONSENTED_CONTACT, 'lead')).toThrow(/Unknown conversion/)
  })
})

describe('deriveLeadSource', () => {
  it.each([
    [{ page_location: 'https://laaneberegner.finobo.dk/' }, 'selvbook', 'laaneberegner'],
    [{ page_location: 'https://app.finobo.dk/onboarding' }, 'guld', 'laaneberegner'],
    [{ page_location: 'https://app.beta.finobo.dk/' }, 'diamant', 'laaneberegner'],
    [{ page_location: 'https://app.evil.finobo.dk/' }, 'guld', 'other'],
    [{}, 'selvbook', 'hubspot_meetings'],
    [{ hs_object_source_label: 'MEETINGS' }, 'diamant', 'hubspot_meetings'],
    [{ page_location: 'not a url' }, 'guld', 'other'],
  ])('derives %j with %s as %s', (input, eventName, expected) => {
    expect(sgtm.deriveLeadSource(input, eventName)).toBe(expected)
  })

  it('ignores konverteringspunkt__c, which may have changed during the delay', () => {
    const contact = {
      ...CONSENTED_CONTACT,
      page_location: '',
      konverteringspunkt__c: 'Diamant: Inbound',
    }
    const payload = sgtm.buildSgtmPayload(contact, 'selvbook')
    expect(payload.lead_source).toBe('hubspot_meetings')
    expect(payload).not.toHaveProperty('conversion_point')
  })
})

describe('toE164Phone', () => {
  it.each([
    ['12345678', '', '+4512345678'],
    ['+45 12 34 56 78', '', '+4512345678'],
    ['4512345678', '', '+4512345678'],
    ['123', '87654321', '+4587654321'],
    ['', '+46 70 123 45 67', '+46701234567'],
    ['', '', ''],
  ])('phone %j, mobile %j gives %j', (phone, mobile, expected) => {
    expect(sgtm.toE164Phone(phone, mobile)).toBe(expected)
  })
})

describe('main: failed sends', () => {
  it.each([429, 503])('rethrows on %i so HubSpot retries', async (status) => {
    axiosPost.mockResolvedValue({ status, data: '' })
    const { run } = await runMainExpectingThrow(CONSENTED_CONTACT)
    // A throw returns no outputFields on Node 24; the retry is the whole point.
    await expect(run).rejects.toThrow(`status ${status}`)
  })

  it('rethrows 429/5xx as an AxiosError that carries no request data', async () => {
    axiosPost.mockResolvedValue({ status: 503, data: '' })
    const { run } = await runMainExpectingThrow(CONSENTED_CONTACT)
    const error = await run.catch((caught: unknown) => caught)
    expect(axios.isAxiosError(error)).toBe(true)
    expect(JSON.stringify(error)).not.toContain(CONSENTED_CONTACT.email)
  })

  it('sends on the second try after a timeout', async () => {
    axiosPost
      .mockRejectedValueOnce(timeoutError())
      .mockResolvedValueOnce({ status: 200, data: 'ok' })
    const outputs = await runMain(CONSENTED_CONTACT)
    expect(outputs.sgtm_status).toBe('sent')
    expect(axiosPost).toHaveBeenCalledTimes(2)
  })

  it('reports failed without throwing after two timeouts, since HubSpot does not retry them', async () => {
    axiosPost.mockRejectedValue(timeoutError())
    const outputs = await runMain(CONSENTED_CONTACT)
    expect(outputs).toEqual({
      sgtm_status: 'failed',
      http_status: 'error',
      event_sent: '',
    })
    expect(axiosPost).toHaveBeenCalledTimes(2)
  })

  it('does not retry a status response in code', async () => {
    axiosPost.mockResolvedValue({ status: 500, data: '' })
    const { run } = await runMainExpectingThrow(CONSENTED_CONTACT)
    await expect(run).rejects.toThrow('status 500')
    expect(axiosPost).toHaveBeenCalledTimes(1)
  })

  it("does not rethrow on 400, so a bad request isn't resent", async () => {
    axiosPost.mockResolvedValue({ status: 400, data: 'bad request' })
    const outputs = await runMain(CONSENTED_CONTACT)
    expect(outputs).toEqual({
      sgtm_status: 'failed',
      http_status: '400',
      event_sent: '',
    })
  })
})
