import { describe, expect, it } from 'vitest'

import da from '../messages/da.json'

// The economic check's loss line, fallback and buttons match the reference
// `laaneberegner-v4-azure` word for word: loss framing there lifted conversion about 120%.
// Update this snapshot only on the team's explicit decision (conversion-copy skill).
const economicCheckCopy = (catalog: Record<string, string>) =>
  Object.fromEntries(
    Object.entries(catalog).filter(([key]) => /^onboarding_(advisor_)?economic_check/.test(key)),
  )

describe('economic-check copy (frozen to laaneberegner-v4-azure, ~120% conversion lift)', () => {
  // Danish only: English is not served (PLAT-740).
  it('is unchanged in da', () => {
    expect(economicCheckCopy(da)).toMatchInlineSnapshot(`
      {
        "onboarding_advisor_economic_check": "{firstName}, lige nu går du muligvis glip af {savings}. Et 20-min gratis tjek viser dig, om det er realistisk for dig at opnå et øget rådighedsbeløb eller at få penge ud til dét, du drømmer om - eller om din økonomi allerede er optimeret. Helt uforpligtende.",
        "onboarding_advisor_economic_check_low": "{firstName}, lige nu går du muligvis glip af optimeringsmuligheder, som du måske slet ikke vidste var tilgængelige. Et 20-min gratis tjek viser dig, om du bør overveje at gennemgå din økonomi - eller om den allerede er optimeret. Helt uforpligtende.",
        "onboarding_advisor_economic_check_savings": "{amount} kr om året",
        "onboarding_economic_check_accept": "Ja tak, tjek min økonomi",
        "onboarding_economic_check_body": "Gratis · 20 min. · Uforpligtende",
        "onboarding_economic_check_decline": "Nej tak alligevel",
      }
    `)
  })
})
