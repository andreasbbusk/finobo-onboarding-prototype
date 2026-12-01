import {
  AlertLocation
  AlertTuning
  CriterionType
  DimensionOperator
  ThresholdOperator
  TimeAggregation
} from './alert-types.bicep'

type MetricDimension = {
  name: string
  operator: DimensionOperator
  values: string[]
}

type MetricAlert = {
  name: string
  metricName: string
  dimensions: MetricDimension[]?
  operator: ThresholdOperator
  timeAggregation: TimeAggregation?
  tuning: AlertTuning
  description: string
}

param scopeId string
param metricNamespace string
param alerts MetricAlert[]
param tags object

@description('The environment\'s action group, from modules/alert-action-group.bicep.')
param alertActionGroupId string

@description('From alertsEnabled in modules/alert-recipients.bicep.')
param alertsEnabled bool

var criterionType CriterionType = 'StaticThresholdCriterion'
var defaultTimeAggregation TimeAggregation = 'Average'
var alertLocation AlertLocation = 'global'

// Stateful: fires once, and resolves when the aggregated value is back on the right side of the threshold.
resource metricAlerts 'Microsoft.Insights/metricAlerts@2026-01-01' = [
  for alert in alerts: {
    name: alert.name
    location: alertLocation
    tags: tags
    properties: {
      description: alert.description
      severity: alert.tuning.severity
      enabled: alertsEnabled
      scopes: [
        scopeId
      ]
      evaluationFrequency: alert.tuning.evaluationFrequency
      windowSize: alert.tuning.windowSize
      autoMitigate: true
      criteria: {
        'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
        allOf: [
          {
            criterionType: criterionType
            name: alert.metricName
            metricNamespace: metricNamespace
            metricName: alert.metricName
            dimensions: alert.?dimensions
            operator: alert.operator
            threshold: alert.tuning.threshold
            timeAggregation: alert.?timeAggregation ?? defaultTimeAggregation
          }
        ]
      }
      actions: [
        {
          actionGroupId: alertActionGroupId
        }
      ]
    }
  }
]
