// The HubSpot upload queue, the meeting invitation queue and their alerts. The data roles are granted in
// environment-role-assignments.bicep, before this namespace exists.

import {
  DimensionOperator
  ThresholdOperator
  TimeAggregation
} from './alert-types.bicep'

import { infrastructureAlertTuning } from './infrastructure-alert-tuning.bicep'

param namespaceName string
param queueName string
param deadLetterAlertName string
param hubSpotNotDrainingAlertName string
param invitationQueueName string
param invitationDeadLetterAlertName string
param invitationNotDrainingAlertName string
param location string
param tags object

@description('The environment\'s action group, from modules/alert-action-group.bicep.')
param alertActionGroupId string

@description('From alertsEnabled in modules/alert-recipients.bicep.')
param alertsEnabled bool

// sku.name is checked by the Bicep type index; this is not.
@description('The complete set the namespaces contract enumerates.')
type MinimumTlsVersion = '1.0' | '1.1' | '1.2' | '1.3'

// v4's six attempts. Exported so api.bicep hands the API the same count, which it dead-letters on.
@export()
var hubSpotUploadMaxDeliveryCount = 6

// Exported so a preview's queue in api.bicep is created exactly like this one.
@export()
var hubSpotUploadQueueProperties = {
  // One session per contact keeps that contact's writes in order. Neither flag can change after
  // creation.
  requiresSession: true
  requiresDuplicateDetection: true
  // Covers the sender's retries of one enqueue, which its short send timeout keeps to seconds.
  duplicateDetectionHistoryTimeWindow: 'PT10M'
  // The handler's own backoff runs inside each delivery, under a renewed lock.
  maxDeliveryCount: hubSpotUploadMaxDeliveryCount
  // If a renewal fails or the replica dies, the session frees within a minute, and each locked
  // message spends one of its six deliveries either way.
  lockDuration: 'PT1M'
  // One expired message expires its whole session, so this outlasts a long weekend of outage.
  defaultMessageTimeToLive: 'P7D'
  // An expired write is a lost lead update; dead-lettering it puts it in front of the alert.
  deadLetteringOnMessageExpiration: true
  // The portal's Purge messages is batch delete, which partitioned queues refuse.
  enablePartitioning: false
}

// Exported so api.bicep hands the API the same count, which it dead-letters on.
@export()
var meetingInvitationMaxDeliveryCount = 6

// Exported so a preview's queue in api.bicep is created exactly like this one.
@export()
var meetingInvitationQueueProperties = {
  // Covers the sender's retries of one booking's invitation, which go under the booking's id.
  requiresDuplicateDetection: true
  duplicateDetectionHistoryTimeWindow: 'PT10M'
  // The processor backs off inside each delivery and dead-letters the invitation itself on the last.
  maxDeliveryCount: meetingInvitationMaxDeliveryCount
  // An invitation after the meeting is of no use.
  defaultMessageTimeToLive: 'P1D'
  deadLetteringOnMessageExpiration: true
  enablePartitioning: false
}

var minimumTlsVersion MinimumTlsVersion = '1.2'
var thresholdOperator ThresholdOperator = 'GreaterThan'
// Both counts are point-in-time, offered as Average, Minimum or Maximum only.
var highestCount TimeAggregation = 'Maximum'
var lowestCount TimeAggregation = 'Minimum'
var dimensionOperator DimensionOperator = 'Include'

resource namespace 'Microsoft.ServiceBus/namespaces@2026-01-01' = {
  name: namespaceName
  location: location
  tags: tags
  // The cheapest tier with sessions and duplicate detection. Premium adds a private endpoint for
  // about $677 a month per namespace.
  sku: {
    name: 'Standard'
    tier: 'Standard'
  }
  properties: {
    // Every caller signs in with Entra, so a SAS key would only be a credential to leak.
    disableLocalAuth: true
    minimumTlsVersion: minimumTlsVersion
  }
}

resource queue 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = {
  parent: namespace
  name: queueName
  properties: hubSpotUploadQueueProperties
}

resource invitationQueue 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = {
  parent: namespace
  name: invitationQueueName
  properties: meetingInvitationQueueProperties
}

var queueAlerts = [
  {
    name: deadLetterAlertName
    queueName: queue.name
    metricName: 'DeadletteredMessages'
    timeAggregation: highestCount
    tuning: infrastructureAlertTuning.deadLetters
    description: 'A HubSpot write on ${queueName} reached the dead-letter queue and will not be retried.'
  }
  {
    name: invitationDeadLetterAlertName
    queueName: invitationQueue.name
    metricName: 'DeadletteredMessages'
    timeAggregation: highestCount
    tuning: infrastructureAlertTuning.deadLetters
    description: 'A meeting invitation on ${invitationQueueName} reached the dead-letter queue, so its customer is not invited.'
  }
  {
    name: hubSpotNotDrainingAlertName
    queueName: queue.name
    metricName: 'ActiveMessages'
    // The lowest count, so it fires only when the queue never emptied in the whole window.
    timeAggregation: lowestCount
    tuning: infrastructureAlertTuning.hubSpotNotDraining
    description: 'HubSpot writes on ${queueName} are not draining, so its processor may have stopped.'
  }
  {
    name: invitationNotDrainingAlertName
    queueName: invitationQueue.name
    metricName: 'ActiveMessages'
    timeAggregation: lowestCount
    tuning: infrastructureAlertTuning.invitationNotDraining
    description: 'Meeting invitations on ${invitationQueueName} are not draining, so its processor may have stopped and customers are not invited.'
  }
]

module queueMetricAlerts 'single-resource-metric-alerts.bicep' = {
  name: '${deployment().name}-alerts'
  params: {
    scopeId: namespace.id
    metricNamespace: 'Microsoft.ServiceBus/namespaces'
    alerts: [
      for alert in queueAlerts: {
        name: alert.name
        metricName: alert.metricName
        dimensions: [
          {
            name: 'EntityName'
            operator: dimensionOperator
            values: [
              alert.queueName
            ]
          }
        ]
        operator: thresholdOperator
        timeAggregation: alert.timeAggregation
        tuning: alert.tuning
        description: alert.description
      }
    ]
    tags: tags
    alertActionGroupId: alertActionGroupId
    alertsEnabled: alertsEnabled
  }
}
