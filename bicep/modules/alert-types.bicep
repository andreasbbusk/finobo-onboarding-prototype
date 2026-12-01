// The closed sets of the alert contracts, and the shape of each alert's tuning, shared by the alert
// modules. The values are in api-alert-tuning.bicep and infrastructure-alert-tuning.bicep.

@description('The complete set the metricAlerts and scheduledQueryRules contracts enumerate.')
type AlertSeverity = 0 | 1 | 2 | 3 | 4

@description('The contracts document no set: periods both metric and log search alert rules accept for evaluationFrequency and windowSize.')
type AlertPeriod = 'PT1M' | 'PT5M' | 'PT15M' | 'PT30M' | 'PT1H'

@export()
@description('The complete set the metricAlerts contract enumerates for a single-resource criterion.')
type CriterionType = 'DynamicThresholdCriterion' | 'StaticThresholdCriterion'

@export()
@description('The set the metricAlerts contract enumerates for a static threshold; scheduledQueryRules takes these too.')
type ThresholdOperator = 'Equals' | 'GreaterThan' | 'GreaterThanOrEqual' | 'LessThan' | 'LessThanOrEqual'

@export()
@description('The complete set the metricAlerts and scheduledQueryRules contracts enumerate.')
type TimeAggregation = 'Average' | 'Count' | 'Maximum' | 'Minimum' | 'Total'

@export()
@description('The contract types it as a string and says only these are supported.')
type DimensionOperator = 'Exclude' | 'Include'

@export()
@description('Only the value the metric alert module emits; a single-resource metric alert is a global resource.')
type AlertLocation = 'global'

@export()
type AlertTuning = {
  severity: AlertSeverity
  evaluationFrequency: AlertPeriod
  @description('At least evaluationFrequency.')
  windowSize: AlertPeriod
  threshold: int
}
