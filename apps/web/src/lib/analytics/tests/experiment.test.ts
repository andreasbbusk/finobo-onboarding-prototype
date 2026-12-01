import { describe, expect, it, vi } from 'vitest'

async function load() {
  vi.resetModules()
  return import('../experiment')
}

describe('takeRedirectAssignment', () => {
  it('keeps the id and variant and returns the URL without them', async () => {
    const experiment = await load()
    const url = experiment.takeRedirectAssignment(
      'https://app.finobo.dk/onboarding?utm_source=google&ph_distinct_id=019a-id&ph_variant=test#top',
    )

    expect(url?.href).toBe('https://app.finobo.dk/onboarding?utm_source=google#top')
    expect(experiment.redirectAssignment()).toEqual({ distinctId: '019a-id', variant: 'test' })
  })

  it('returns null and keeps nothing for a direct visit', async () => {
    const experiment = await load()

    expect(experiment.takeRedirectAssignment('https://app.finobo.dk/onboarding?gclid=1')).toBeNull()
    expect(experiment.redirectAssignment()).toBeUndefined()
  })

  it('strips but ignores a half or malformed pair', async () => {
    const experiment = await load()

    expect(
      experiment.takeRedirectAssignment('https://app.finobo.dk/onboarding?ph_distinct_id=019a')
        ?.search,
    ).toBe('')
    expect(
      experiment.takeRedirectAssignment(
        'https://app.finobo.dk/onboarding?ph_distinct_id=019a&ph_variant=%3Cscript%3E',
      )?.search,
    ).toBe('')
    expect(experiment.redirectAssignment()).toBeUndefined()
  })

  it('keeps the first assignment when the stripped URL is read again', async () => {
    const experiment = await load()
    experiment.takeRedirectAssignment(
      'https://app.finobo.dk/onboarding?ph_distinct_id=a&ph_variant=test',
    )
    experiment.takeRedirectAssignment(
      'https://app.finobo.dk/onboarding?ph_distinct_id=b&ph_variant=control',
    )

    expect(experiment.redirectAssignment()).toEqual({ distinctId: 'a', variant: 'test' })
  })
})
