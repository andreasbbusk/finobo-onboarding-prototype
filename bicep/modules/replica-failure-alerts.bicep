// An alert per container app on its containers restarting more than once, read from the environment's
// system logs. The API and the Entra mail router run one replica, so a restart there is downtime.

import { ThresholdOperator, TimeAggregation } from './alert-types.bicep'

import { infrastructureAlertTuning } from './infrastructure-alert-tuning.bicep'

type ReplicaFailureAlert = {
  containerAppName: string
  alertName: string
}

param alerts ReplicaFailureAlert[]
param location string
param logAnalyticsWorkspaceId string
param tags object

@description('The environment\'s action group, from modules/alert-action-group.bicep.')
param alertActionGroupId string

@description('From alertsEnabled in modules/alert-recipients.bicep.')
param alertsEnabled bool

var thresholdOperator ThresholdOperator = 'GreaterThan'
var timeAggregation TimeAggregation = 'Total'
var tuning = infrastructureAlertTuning.replicaFailures
// What a deploy or a scale-in logs when it stops a container.
var plannedStopReason = 'ManuallyStopped'

// Stateful: resolves once the restarts stop, so the next ones after a quiet spell alert again.
resource replicaFailureAlerts 'Microsoft.Insights/scheduledQueryRules@2026-03-01' = [
  for alert in alerts: {
    name: alert.alertName
    location: location
    tags: tags
    properties: {
      description: 'Containers of ${alert.containerAppName} restarted repeatedly, other than by a deploy or a scale-in.'
      severity: tuning.severity
      enabled: alertsEnabled
      scopes: [
        logAnalyticsWorkspaceId
      ]
      evaluationFrequency: tuning.evaluationFrequency
      windowSize: tuning.windowSize
      autoMitigate: true
      criteria: {
        allOf: [
          {
            query: join(
              [
                // The empty table keeps the query valid before the first system log creates the real one.
                'union isfuzzy=true ContainerAppSystemLogs, (datatable(ContainerAppName:string, ReplicaName:string, Reason:string, Log:string, Count:int)[])'
                '| where ContainerAppName == "${alert.containerAppName}"'
                // A liveness kill logs its own exit with reason ProbeFailure, so exits count crashes and kills alike.
                '| where Reason in ("ContainerTerminated", "Error", "Evicted") and Log !has "${plannedStopReason}"'
                // An event's Count is cumulative from before the window and can be logged twice, so count its rise here.
                '| summarize countRise = max(Count) - min(Count) + 1 by ReplicaName, Log'
                '| summarize restarts = sum(countRise)'
              ],
              '\n'
            )
            timeAggregation: timeAggregation
            metricMeasureColumn: 'restarts'
            operator: thresholdOperator
            threshold: tuning.threshold
          }
        ]
      }
      actions: {
        actionGroups: [
          alertActionGroupId
        ]
      }
    }
  }
]
