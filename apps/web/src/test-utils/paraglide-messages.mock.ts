type MessageFn = () => string

function message(key: string): MessageFn {
  return () => key
}

export const onboarding_address_label = message('onboarding_address_label')
export const onboarding_address_placeholder = message('onboarding_address_placeholder')
export const onboarding_address_clear = message('onboarding_address_clear')
export const onboarding_address_searching = message('onboarding_address_searching')
export const onboarding_address_results = message('onboarding_address_results')
export const onboarding_address_no_results = message('onboarding_address_no_results')
export const onboarding_address_helper = message('onboarding_address_helper')
export const onboarding_property_loading = message('onboarding_property_loading')
export const onboarding_advisor_address_greeting = message('onboarding_advisor_address_greeting')
export const onboarding_advisor_address_loading = message('onboarding_advisor_address_loading')
export const onboarding_advisor_address_found = message('onboarding_advisor_address_found')
export const onboarding_advisor_address_partial = message('onboarding_advisor_address_partial')
export const onboarding_result_hero_equity_lead = message('onboarding_result_hero_equity_lead')
export const onboarding_result_hero_savings_lead = message('onboarding_result_hero_savings_lead')
export const onboarding_result_trail_renovation = message('onboarding_result_trail_renovation')
export const onboarding_result_trail_renovation_month = message(
  'onboarding_result_trail_renovation_month',
)
export const onboarding_result_trail_renovation_year = message(
  'onboarding_result_trail_renovation_year',
)
export const onboarding_result_trail_investing = message('onboarding_result_trail_investing')
export const onboarding_result_trail_investing_month = message(
  'onboarding_result_trail_investing_month',
)
export const onboarding_result_trail_investing_year = message(
  'onboarding_result_trail_investing_year',
)
export const onboarding_result_trail_room = message('onboarding_result_trail_room')
export const onboarding_result_trail_purchase = message('onboarding_result_trail_purchase')
export const onboarding_result_trail_purchase_month = message(
  'onboarding_result_trail_purchase_month',
)
export const onboarding_result_trail_purchase_year = message(
  'onboarding_result_trail_purchase_year',
)
export const onboarding_result_trail_overview = message('onboarding_result_trail_overview')
export const onboarding_result_secondary_renovation_month = message(
  'onboarding_result_secondary_renovation_month',
)
export const onboarding_result_secondary_renovation_year = message(
  'onboarding_result_secondary_renovation_year',
)
export const onboarding_result_secondary_investing = message(
  'onboarding_result_secondary_investing',
)
export const onboarding_result_secondary_investing_year = message(
  'onboarding_result_secondary_investing_year',
)
export const onboarding_result_secondary_room = message('onboarding_result_secondary_room')
export const onboarding_result_secondary_purchase = message('onboarding_result_secondary_purchase')
export const onboarding_result_secondary_purchase_year = message(
  'onboarding_result_secondary_purchase_year',
)
export const onboarding_result_secondary_overview = message('onboarding_result_secondary_overview')
export const onboarding_result_savings_per_month = message('onboarding_result_savings_per_month')
export const onboarding_result_savings_per_year = message('onboarding_result_savings_per_year')
export const onboarding_advisor_economic_check = message('onboarding_advisor_economic_check')
export const onboarding_advisor_economic_check_savings = message(
  'onboarding_advisor_economic_check_savings',
)
export const onboarding_advisor_economic_check_low = message(
  'onboarding_advisor_economic_check_low',
)
