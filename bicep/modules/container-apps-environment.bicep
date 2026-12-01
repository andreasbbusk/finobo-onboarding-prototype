param name string
param location string
param tags object

param infrastructureSubnetId string
param logAnalyticsWorkspaceId string

@description('False in all three environments — René, 2026-08-27. A considered decision, not an unexamined default: zone redundancy requires standing capacity across availability zones and so carries a cost in every environment including dev, and it was decided before prod had users: re-check now that there are real users (as of 2026-11-18). It is immutable after creation, so revisiting it means destroying the Container Apps environment and every app inside it; that is the price of the decision and the reason it is recorded here.')
param zoneRedundant bool = false

@description('The complete set, from the contract description: "can be log-analytics, azure-monitor or none". The Value column says only string, so this set comes from the prose rather than from an enumerated column.')
type AppLogsDestination = 'log-analytics' | 'azure-monitor' | 'none'

@description('Only the value this module emits. The contract documents no enumeration — the legal profile types are region-dependent (D-series, E-series and so on) — so this set is a self-imposed constraint rather than a transcription. Adding a dedicated profile means widening it deliberately.')
type WorkloadProfileType = 'Consumption'

@description('Only the value this module emits. The contract documents no enumeration for categoryGroup; the legal values depend on the resource type being monitored.')
type LogCategoryGroup = 'allLogs'

// azure-monitor, not log-analytics. The log-analytics destination takes the workspace's shared key
// as a template input, and no secret value belongs in this directory. The diagnostic setting below
// carries the same logs to the same workspace without one.
var appLogsDestination AppLogsDestination = 'azure-monitor'

// Declaring a workload profile is what makes this a workload-profiles environment rather than a
// consumption-only one. Consumption is the profile with no standing cost; a dedicated profile bills
// whether or not a replica is running, so it is not a default.
var workloadProfileType WorkloadProfileType = 'Consumption'

// allLogs rather than named categories, so a category Azure adds later is captured without a
// template change.
var logCategoryGroup LogCategoryGroup = 'allLogs'

// Free-form label. Exported so api.bicep imports the same name this environment declares.
@export()
var workloadProfileName = 'Consumption'

resource managedEnvironment 'Microsoft.App/managedEnvironments@2026-01-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: appLogsDestination
    }
    vnetConfiguration: {
      infrastructureSubnetId: infrastructureSubnetId
      // Public so customers reach the web app from the internet. An app's FQDN then resolves to the
      // public address, so the web server calls the API by name (containerAppByNameUrl in naming.bicep).
      internal: false
    }
    // The web server calls the API over plain http by name; this puts that hop under TLS.
    peerTrafficConfiguration: {
      encryption: {
        enabled: true
      }
    }
    workloadProfiles: [
      {
        name: workloadProfileName
        workloadProfileType: workloadProfileType
      }
    ]
    zoneRedundant: zoneRedundant
  }
}

// 2021-05-01-preview is the newest API version for diagnosticSettings that supports categoryGroup;
// the only stable version is 2016-09-01, which predates it and would require every log category to
// be listed by name and kept current by hand. Suppressed for that reason and no other.
#disable-next-line use-recent-api-versions
resource diagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'send-to-log-analytics'
  scope: managedEnvironment
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      {
        categoryGroup: logCategoryGroup
        enabled: true
      }
    ]
  }
}

output id string = managedEnvironment.id
output defaultDomain string = managedEnvironment.properties.defaultDomain

@description('The name of the workload profile a container app must ask for to run in this environment. Consumed by modules/container-app.bicep so the placement cannot drift from the declaration.')
output workloadProfileName string = workloadProfileName
