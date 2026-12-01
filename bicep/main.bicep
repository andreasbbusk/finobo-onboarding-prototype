// One environment's infrastructure. Stops at the Container Apps environment —
// the container app is api.bicep. Declares no role assignments (see platform.bicep).

targetScope = 'resourceGroup'

import {
  EnvironmentName
  defaultWorkload
  environmentResourceNames
  platformResourceGroupName
} from './modules/naming.bicep'

import {
  BackupRetentionDays
  HighAvailabilityMode
  ServerTier
  StorageSizeGB
} from './modules/postgres.bicep'

import { alertChannelEmailAddresses, alertsEnabled } from './modules/alert-recipients.bicep'

import { infrastructureAlertTuning } from './modules/infrastructure-alert-tuning.bicep'

param environmentName EnvironmentName

// Defaulted from modules/naming.bicep, which is where the coupling is written down: this file
// locates the shared resource group by deriving its name from this, so overriding it here alone
// sends it to a resource group that platform.bicep never created.
param workload string = defaultWorkload()

// The only place a region is named. Resource names carry none, so nothing derives from this.
param location string = resourceGroup().location

@description('One /16 per environment, non-overlapping, so the VNets can be peered later without renumbering. Azure Postgres sits on the private data path.')
param virtualNetworkAddressPrefix string

param containerAppsSubnetPrefix string
param privateEndpointSubnetPrefix string

param logAnalyticsRetentionInDays int = 30

@description('Public IPv4 addresses allowed through the Key Vault firewall. Empty leaves the vault with no public data plane at all. See the parameter of the same name in modules/key-vault.bicep for the RFC 1918 and IPv4 constraints.')
param keyVaultAllowedIpAddresses string[] = []

@description('Public IPv4 addresses allowed through the Postgres firewall, one rule each. Empty leaves the server with no public endpoint, reachable only through its private endpoint.')
param postgresAllowedIpAddresses string[] = []

@description('true only for prod. No default, so every parameter file has to state which it is.')
param enablePurgeProtection bool

@description('The database\'s Entra administrator group (D93): Platform Developers in dev and staging, Platform Prod Database in prod (D198).')
@minLength(36)
@maxLength(36)
param humanAccessGroupObjectId string

@description('Display name of that group; the Postgres role name people sign in as.')
param humanAccessGroupName string

@description('Immutable after the Container Apps environment is created.')
param zoneRedundant bool = false

param tags object = {
  workload: workload
  managedBy: 'bicep'
}

var names = environmentResourceNames(workload, environmentName)

var environmentTags = union(tags, {
  environment: environmentName
})

// Typed maps so a misspelled environment is a compile error. The value types come from
// modules/postgres.bicep because a runtime index defers the module's own checks to what-if.
type SkuNameByEnvironment = {
  dev: string
  staging: string
  prod: string
}

type SkuTierByEnvironment = {
  dev: ServerTier
  staging: ServerTier
  prod: ServerTier
}

type StorageSizeByEnvironment = {
  dev: StorageSizeGB
  staging: StorageSizeGB
  prod: StorageSizeGB
}

type BackupRetentionByEnvironment = {
  dev: BackupRetentionDays
  staging: BackupRetentionDays
  prod: BackupRetentionDays
}

type HighAvailabilityByEnvironment = {
  dev: HighAvailabilityMode
  staging: HighAvailabilityMode
  prod: HighAvailabilityMode
}

var postgresSkuNames SkuNameByEnvironment = {
  dev: 'Standard_B1ms'
  staging: 'Standard_B1ms'
  prod: 'Standard_D2ds_v5'
}

var postgresSkuTiers SkuTierByEnvironment = {
  dev: 'Burstable'
  staging: 'Burstable'
  prod: 'GeneralPurpose'
}

// 32 GiB is the service minimum. Prod's figure is a placeholder until its cost is decided.
var postgresStorageSizesGB StorageSizeByEnvironment = {
  dev: 32
  staging: 32
  prod: 128
}

var postgresBackupRetentionDays BackupRetentionByEnvironment = {
  dev: 7
  staging: 7
  prod: 35
}

// West Europe has no zone-redundant HA, only SameZone. Off until prod's recovery need is decided.
var postgresHighAvailabilityModes HighAvailabilityByEnvironment = {
  dev: 'Disabled'
  staging: 'Disabled'
  prod: 'Disabled'
}

resource migratorIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: names.migratorIdentity
  scope: resourceGroup(platformResourceGroupName(workload))
}

module logAnalytics 'modules/log-analytics.bicep' = {
  name: 'log-analytics'
  params: {
    name: names.logAnalyticsWorkspace
    location: location
    tags: environmentTags
    retentionInDays: logAnalyticsRetentionInDays
    apiContainerAppName: names.containerApp
  }
}

module network 'modules/network.bicep' = {
  name: 'network'
  params: {
    name: names.virtualNetwork
    location: location
    tags: environmentTags
    addressPrefix: virtualNetworkAddressPrefix
    containerAppsSubnetName: names.containerAppsSubnet
    containerAppsSubnetPrefix: containerAppsSubnetPrefix
    privateEndpointSubnetName: names.privateEndpointSubnet
    privateEndpointSubnetPrefix: privateEndpointSubnetPrefix
  }
}

module keyVault 'modules/key-vault.bicep' = {
  name: 'key-vault'
  params: {
    name: names.keyVault
    location: location
    tags: environmentTags
    privateEndpointName: names.keyVaultPrivateEndpoint
    privateEndpointSubnetId: network.outputs.privateEndpointSubnetId
    virtualNetworkId: network.outputs.virtualNetworkId
    allowedIpAddresses: keyVaultAllowedIpAddresses
    enablePurgeProtection: enablePurgeProtection
  }
}

module containerAppsEnvironment 'modules/container-apps-environment.bicep' = {
  name: 'container-apps-environment'
  params: {
    name: names.containerAppsEnvironment
    location: location
    tags: environmentTags
    infrastructureSubnetId: network.outputs.containerAppsSubnetId
    logAnalyticsWorkspaceId: logAnalytics.outputs.id
    zoneRedundant: zoneRedundant
  }
}

module postgres 'modules/postgres.bicep' = {
  name: 'postgres'
  params: {
    name: names.postgresServer
    location: location
    tags: environmentTags
    databaseName: names.postgresDatabase
    privateEndpointName: names.postgresPrivateEndpoint
    privateEndpointSubnetId: network.outputs.privateEndpointSubnetId
    virtualNetworkId: network.outputs.virtualNetworkId
    allowedIpAddresses: postgresAllowedIpAddresses
    logAnalyticsWorkspaceId: logAnalytics.outputs.id
    migratorIdentityPrincipalId: migratorIdentity.properties.principalId
    migratorIdentityName: names.migratorIdentity
    humanAccessGroupObjectId: humanAccessGroupObjectId
    humanAccessGroupName: humanAccessGroupName
    skuName: postgresSkuNames[environmentName]
    skuTier: postgresSkuTiers[environmentName]
    storageSizeGB: postgresStorageSizesGB[environmentName]
    backupRetentionDays: postgresBackupRetentionDays[environmentName]
    highAvailabilityMode: postgresHighAvailabilityModes[environmentName]
  }
}

module alertActionGroup 'modules/alert-action-group.bicep' = {
  name: 'alert-action-group'
  params: {
    name: names.alertActionGroup
    shortName: names.alertActionGroupShortName
    resolvedAlertsProcessingRuleName: names.resolvedAlertsProcessingRule
    tags: environmentTags
    alertChannelEmailAddress: alertChannelEmailAddresses[environmentName]
  }
}

module serviceBus 'modules/service-bus.bicep' = {
  name: 'service-bus'
  params: {
    namespaceName: names.serviceBusNamespace
    queueName: names.hubSpotUploadQueue
    deadLetterAlertName: names.hubSpotDeadLetterAlert
    hubSpotNotDrainingAlertName: names.hubSpotNotDrainingAlert
    invitationQueueName: names.meetingInvitationQueue
    invitationDeadLetterAlertName: names.meetingInvitationDeadLetterAlert
    invitationNotDrainingAlertName: names.meetingInvitationNotDrainingAlert
    location: location
    tags: environmentTags
    alertActionGroupId: alertActionGroup.outputs.id
    alertsEnabled: alertsEnabled(environmentName)
  }
}

// Each environment's own apps by name, so a preview's apps match none of these.
module replicaFailureAlerts 'modules/replica-failure-alerts.bicep' = {
  name: 'replica-failure-alerts'
  params: {
    alerts: [
      {
        containerAppName: names.containerApp
        alertName: names.apiReplicaFailureAlert
      }
      {
        containerAppName: names.containerAppWeb
        alertName: names.webReplicaFailureAlert
      }
      {
        containerAppName: names.containerAppEntraMailRouter
        alertName: names.entraMailRouterReplicaFailureAlert
      }
    ]
    location: location
    logAnalyticsWorkspaceId: logAnalytics.outputs.id
    tags: environmentTags
    alertActionGroupId: alertActionGroup.outputs.id
    alertsEnabled: alertsEnabled(environmentName)
  }
}

// Only a Burstable server earns and spends CPU credits.
var postgresCpuCreditsAlerts = postgresSkuTiers[environmentName] == 'Burstable'
  ? [
      {
        name: names.postgresCpuCreditsAlert
        metricName: 'cpu_credits_remaining'
        operator: 'LessThan'
        tuning: infrastructureAlertTuning.postgresCpuCredits
        description: 'The database server is running out of CPU credits. Without them it is held to its baseline CPU.'
      }
    ]
  : []

module postgresAlerts 'modules/single-resource-metric-alerts.bicep' = {
  name: 'postgres-alerts'
  params: {
    scopeId: postgres.outputs.id
    metricNamespace: 'Microsoft.DBforPostgreSQL/flexibleServers'
    alerts: [
      {
        name: names.postgresDownAlert
        metricName: 'is_db_alive'
        operator: 'LessThan'
        // The highest value, so one alive sample anywhere in the window keeps it quiet.
        timeAggregation: 'Maximum'
        tuning: infrastructureAlertTuning.postgresDown
        description: 'The database server did not report itself alive once in the alert window, so it is down or stopped.'
      }
      {
        name: names.postgresStorageAlert
        metricName: 'storage_percent'
        operator: 'GreaterThan'
        tuning: infrastructureAlertTuning.postgresStorage
        description: 'The database server used over ${infrastructureAlertTuning.postgresStorage.threshold}% of its storage, which does not grow by itself.'
      }
      {
        name: names.postgresCpuAlert
        metricName: 'cpu_percent'
        operator: 'GreaterThan'
        tuning: infrastructureAlertTuning.postgresCpu
        description: 'The database server used over ${infrastructureAlertTuning.postgresCpu.threshold}% of its CPU on average across the alert window.'
      }
      ...postgresCpuCreditsAlerts
    ]
    tags: environmentTags
    alertActionGroupId: alertActionGroup.outputs.id
    alertsEnabled: alertsEnabled(environmentName)
  }
}

output keyVaultUri string = keyVault.outputs.vaultUri
output logAnalyticsWorkspaceId string = logAnalytics.outputs.id
output postgresServerFqdn string = postgres.outputs.fullyQualifiedDomainName
output postgresDatabaseName string = postgres.outputs.databaseName
