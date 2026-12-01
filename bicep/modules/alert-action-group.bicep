// Who an environment's alerts email: the Teams alert channel, where one is set, and only when an alert fires.

param name string

@description('Shown in the notification. The contract caps it at 12 characters.')
@maxLength(12)
param shortName string

param tags object

@description('The Teams alert channel\'s email address. Blank adds no email receiver.')
param alertChannelEmailAddress string

@description('The rule that keeps resolved alerts out of the channel.')
param resolvedAlertsProcessingRuleName string

@description('Only the value this module emits; the contract types location as an open string.')
type ActionGroupLocation = 'Global'

var location ActionGroupLocation = 'Global'

resource actionGroup 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    groupShortName: shortName
    enabled: true
    emailReceivers: empty(alertChannelEmailAddress)
      ? []
      : [
          {
            name: 'teams-alert-channel'
            emailAddress: alertChannelEmailAddress
            useCommonAlertSchema: true
          }
        ]
  }
}

// The channel should hear only that something broke; a resolved alert still shows as resolved in the portal.
resource muteResolvedAlerts 'Microsoft.AlertsManagement/actionRules@2021-08-08' = {
  name: resolvedAlertsProcessingRuleName
  location: 'global'
  tags: tags
  properties: {
    enabled: true
    scopes: [
      resourceGroup().id
    ]
    conditions: [
      {
        field: 'MonitorCondition'
        operator: 'Equals'
        values: [
          'Resolved'
        ]
      }
    ]
    actions: [
      {
        actionType: 'RemoveAllActionGroups'
      }
    ]
  }
}

output id string = actionGroup.id
