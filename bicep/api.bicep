// The container app. Deployed by the release pipeline, never by infrastructure.

targetScope = 'resourceGroup'

import {
  EnvironmentName
  PullRequestNumber
  containerRegistryName as defaultContainerRegistryName
  defaultWorkload
  environmentResourceNames
  platformResourceGroupName
  postgresServerFqdn
  previewResourceNames
  serviceBusNamespaceFqdn
} from './modules/naming.bicep'

import { workloadProfileName } from './modules/container-apps-environment.bicep'

import { aspNetCoreEnvironments } from './modules/container-app.bicep'

import { entraCustomers } from './modules/entra-customers.bicep'

import { mailSenderSettings, sentryDsn } from './modules/shared-app-settings.bicep'

import { developerIpAddresses, ingressIpAddressRanges } from './modules/allowed-ip-addresses.bicep'

import { customHostnames } from './modules/custom-hostnames.bicep'

import { containerAppPasses } from './modules/managed-certificates.bicep'

import { alertsEnabled } from './modules/alert-recipients.bicep'

import { apiAlertTuning } from './modules/api-alert-tuning.bicep'

import {
  hubSpotUploadMaxDeliveryCount
  hubSpotUploadQueueProperties
  meetingInvitationMaxDeliveryCount
  meetingInvitationQueueProperties
} from './modules/service-bus.bicep'

param environmentName EnvironmentName

@description('Set by preview-deploy.yml only: deploys that pull request\'s preview API beside dev\'s own.')
param pullRequestNumber PullRequestNumber?

@description('A preview only: true connects it to its own database, which migrate.bicep creates; false to dev\'s `platform`.')
param ownDatabase bool = false

param workload string = defaultWorkload()

param location string = resourceGroup().location

@minLength(5)
@maxLength(50)
param containerRegistryName string = defaultContainerRegistryName(workload)

param containerImageRepository string = 'finobo/api'

@description('Commit sha the release is named after. Label only — the revision pins the digest.')
param containerImageTag string

@description('Manifest to run (`sha256:<64 hex>`). 71 is the length of a sha256 digest with prefix.')
@minLength(71)
param containerImageDigest string

@description('Hostnames the resource group\'s container apps already serve with a certificate, read by deploy-app.yml before it deploys. No default, so a deploy by hand cannot omit it and unbind one.')
param certificateBoundHostnames string[]

param tags object = {
  workload: workload
  managedBy: 'bicep'
}

var names = environmentResourceNames(workload, environmentName)

// fail() rather than a compile error: the two parameters only meet at deploy time.
var preview = pullRequestNumber == null
  ? null
  : environmentName == 'dev'
      ? previewResourceNames(workload, pullRequestNumber!)
      : fail('A pull request preview deploys to dev only, and this deployment names ${environmentName}')

var containerAppName = preview.?containerApp ?? names.containerApp
// The hostname names the environment's own API, so a preview never carries it.
var customHostname = preview == null ? toLower(customHostnames.api[environmentName]) : ''
var hasManagedCertificate = !empty(customHostname)
var databaseName = ownDatabase ? preview.?postgresDatabase ?? names.postgresDatabase : names.postgresDatabase
var hubSpotUploadQueueName = preview.?hubSpotUploadQueue ?? names.hubSpotUploadQueue
var meetingInvitationQueueName = preview.?meetingInvitationQueue ?? names.meetingInvitationQueue

var environmentTags = union(
  tags,
  {
    environment: environmentName
    apiImageTag: containerImageTag
  },
  preview == null ? {} : { pullRequest: string(pullRequestNumber) }
)

// Non-secret app config. Secrets stay in Key Vault. A key set in both
// resolves to the vault — AddPlatformConfiguration appends that provider last.

// No password: the API's identity signs in with an Entra token, so the string holds nothing secret.
// The exception to the rule above: the API skips a vault copy of this one (D182).
var platformConnectionString = 'Host=${postgresServerFqdn(names.postgresServer)};Database=${databaseName};Username=${names.apiIdentity};SSL Mode=VerifyFull'

// The rate is a string because Bicep has no decimal literal. Every environment tries Raadtilbolig's live rate;
// the configured one is the fallback whenever the live rate fails.
type RefinancingMarket = {
  useRaadtilboligRates: bool
  benchmarkRatePercent: string
}

type RefinancingMarketByEnvironment = {
  dev: RefinancingMarket
  staging: RefinancingMarket
  prod: RefinancingMarket
}

var refinancingMarkets RefinancingMarketByEnvironment = {
  dev: {
    useRaadtilboligRates: true
    benchmarkRatePercent: '4'
  }
  staging: {
    useRaadtilboligRates: true
    benchmarkRatePercent: '4'
  }
  prod: {
    useRaadtilboligRates: true
    benchmarkRatePercent: '4'
  }
}

type ConsultantGroupIdByEnvironment = {
  dev: string
  staging: string
  prod: string
}

// The Object ID of the consultant group; staging and a preview use dev's, as they share its Exchange scope. Empty until the
// rights script has run and Exchange's cache has passed; the API's stub then offers no time, as its consultants have no rows there.
var consultantGroupIds ConsultantGroupIdByEnvironment = {
  dev: 'b8ce379b-e231-4195-bde1-ff275caa2c2f'
  staging: 'b8ce379b-e231-4195-bde1-ff275caa2c2f'
  prod: 'd8dfe8fc-e2d1-47f5-b998-d173e7babcc5'
}

var consultantGroupId = consultantGroupIds[environmentName]

// Only with a group: the identity may not exist yet, and its rights must be granted before a token is minted.
var usesGraph = !empty(consultantGroupId)

// In dev, its previews and staging the consultant sync fills an empty active_from with the day it runs. Never prod,
// where a person sets each consultant's start.
var activatesConsultants = environmentName == 'dev' || environmentName == 'staging'

var meetingsGraphSettings = usesGraph
  ? {
      Meetings__Graph__ManagedIdentityClientId: graphIdentity!.properties.clientId
      Meetings__Graph__ConsultantGroupId: consultantGroupId
      ...(activatesConsultants ? { Meetings__Graph__ActivateConsultants: 'true' } : {})
    }
  : {}

var appSettings = {
  Calculators__Refinancing__BenchmarkRatePercent: refinancingMarkets[environmentName].benchmarkRatePercent
  Calculators__Refinancing__UseRaadtilboligRates: string(refinancingMarkets[environmentName].useRaadtilboligRates)
  ConnectionStrings__Platform: platformConnectionString
  Entra__Customers__Instance: entraCustomers[environmentName].instance
  Entra__Customers__TenantId: entraCustomers[environmentName].tenantId
  Entra__Customers__ClientId: entraCustomers[environmentName].clientId
  Entra__Customers__Domain: entraCustomers[environmentName].domain
  Entra__Customers__NativeClientId: entraCustomers[environmentName].nativeClientId
  InMobile__Sender: 'Finobo'
  Raadtilbolig__CognitoClientId: '4pn4o2ea1si9e8ifq5jtvbqucs'
  Raadtilbolig__CognitoTokenUrl: 'https://auth.raadtilbolig.dk/oauth2/token'
  ...hubSpotSettings
  ...hubSpotUploadSettings
  ...mailSenderSettings(environmentName)
  ...meetingsGraphSettings
  ...meetingInvitationSettings
  Sentry__Dsn: sentryDsn
  // The ingress reaches the app over loopback (seen as ::ffff:127.0.0.1) and appends the caller as the
  // rightmost X-Forwarded-For entry; ForwardLimit's default of 1 takes that entry only.
  TrustedProxy__KnownNetworks__0: '127.0.0.1/32'
}

// The HubSpot portal each environment writes to. The access token is the vault's HubSpot--AccessToken, and the
// API refuses every call until HubSpot confirms the token belongs to this portal.
type HubSpotPortal = {
  portalId: string
  @description('The portal\'s own pe<portalId>_ event name. Absent until the event definition exists, and the API then skips the event.')
  calculatorEventName: string?
}

type HubSpotPortalByEnvironment = {
  dev: HubSpotPortal
  staging: HubSpotPortal
  prod: HubSpotPortal
}

var hubSpotSandbox HubSpotPortal = {
  portalId: '149544227'
}

// The live portal. Its calculator event name stays unset until the event definition is confirmed there,
// and the API skips the event meanwhile.
var hubSpotLive HubSpotPortal = {
  portalId: '144844872'
}

// Dev, its previews and staging write to the sandbox, so beta leads never reach sales.
var hubSpotPortals HubSpotPortalByEnvironment = {
  dev: hubSpotSandbox
  staging: hubSpotSandbox
  prod: hubSpotLive
}

var hubSpotPortal = hubSpotPortals[environmentName]

var hubSpotSettings = {
  HubSpot__PortalId: hubSpotPortal.portalId
  ...(hubSpotPortal.?calculatorEventName == null ? {} : { HubSpot__CalculatorEventName: hubSpotPortal.calculatorEventName! })
}

// No secret: the API's identity signs in with Entra. A preview gets a queue of its own, so it runs
// the whole upload with its own code and its processor never takes dev's sessions.
var hubSpotUploadSettings = {
  HubSpotUpload__ServiceBusNamespace: serviceBusNamespaceFqdn(names.serviceBusNamespace)
  HubSpotUpload__QueueName: hubSpotUploadQueueName
  HubSpotUpload__MaxDeliveryCount: string(hubSpotUploadMaxDeliveryCount)
}

// The API uses them only where Graph is configured too. A preview has a queue of its own, so its processor
// never takes dev's invitations.
var meetingInvitationSettings = {
  Meetings__Invitations__ServiceBusNamespace: serviceBusNamespaceFqdn(names.serviceBusNamespace)
  Meetings__Invitations__QueueName: meetingInvitationQueueName
  Meetings__Invitations__MaxDeliveryCount: string(meetingInvitationMaxDeliveryCount)
}

type ReplicaCountByEnvironment = {
  dev: int
  staging: int
  prod: int
}

var minReplicas ReplicaCountByEnvironment = {
  dev: 0
  staging: 1
  prod: 1
}

// Developers only, so testers reach the web app but not the API.
// The web server calls the API by app name, and that hop passed these rules on dev (D184).
var allowedIpAddressRanges = ingressIpAddressRanges(
  environmentName,
  developerIpAddresses,
  containerAppName,
  hasManagedCertificate
)

resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: names.apiIdentity
  scope: resourceGroup(platformResourceGroupName(workload))
}

// Created by platform.bicep, which therefore has to have run before a group id is set.
resource graphIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = if (usesGraph) {
  name: names.graphIdentity
  scope: resourceGroup(platformResourceGroupName(workload))
}

resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2026-01-01' existing = {
  name: names.containerAppsEnvironment
}

resource keyVault 'Microsoft.KeyVault/vaults@2026-02-01' existing = {
  name: names.keyVault
}

resource alertActionGroup 'Microsoft.Insights/actionGroups@2023-01-01' existing = {
  name: names.alertActionGroup
}

resource serviceBusNamespace 'Microsoft.ServiceBus/namespaces@2026-01-01' existing = {
  name: names.serviceBusNamespace
}

// main.bicep owns the environment's queue. A preview's has no dead-letter alert, for the reason its API
// has no alerts below, and preview-cleanup.yml deletes it.
resource previewHubSpotUploadQueue 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = if (preview != null) {
  parent: serviceBusNamespace
  name: hubSpotUploadQueueName
  properties: hubSpotUploadQueueProperties
}

resource previewMeetingInvitationQueue 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = if (preview != null) {
  parent: serviceBusNamespace
  name: meetingInvitationQueueName
  properties: meetingInvitationQueueProperties
}

var passes = containerAppPasses(
  customHostname,
  certificateBoundHostnames,
  containerAppsEnvironment.id,
  names.apiCertificate
)

// Suffixed so a preview's nested deployments cannot collide with dev's own release.
var containerAppDeploymentName = preview == null ? 'container-app' : 'container-app-pr${pullRequestNumber}'

@batchSize(1)
module containerApp 'modules/container-app.bicep' = [
  for (pass, index) in passes: {
    name: '${containerAppDeploymentName}-${index}'
    params: {
      name: containerAppName
      location: location
      tags: environmentTags
      managedEnvironmentId: containerAppsEnvironment.id
      workloadProfileName: workloadProfileName
      registryLoginServer: '${containerRegistryName}${environment().suffixes.acrLoginServer}'
      containerImageRepository: containerImageRepository
      containerImageDigest: containerImageDigest
      identityResourceId: apiIdentity.id
      identityClientId: apiIdentity.properties.clientId
      graphIdentityResourceId: usesGraph ? graphIdentity!.id : null
      keyVaultUri: keyVault.properties.vaultUri
      aspNetCoreEnvironment: aspNetCoreEnvironments[environmentName]
      minReplicas: minReplicas[environmentName]
      appSettings: appSettings
      allowedIpAddressRanges: allowedIpAddressRanges
      customDomains: pass.customDomains
      managedCertificates: pass.managedCertificates
    }
    // The processors start with the app, and each raises an issue for a missing queue.
    dependsOn: [previewHubSpotUploadQueue, previewMeetingInvitationQueue]
  }
]

// Not on a preview: preview-cleanup.yml deletes the app by name and would leave its alerts behind.
module apiAlerts 'modules/single-resource-metric-alerts.bicep' = if (preview == null) {
  name: 'api-alerts'
  params: {
    scopeId: containerApp[length(passes) - 1].outputs.id
    metricNamespace: 'Microsoft.App/containerApps'
    // On one replica, load shows as slowness rather than as scale-out, so a sustained share of the
    // container's CPU or memory limit is the signal.
    alerts: [
      {
        name: names.apiCpuAlert
        metricName: 'CpuPercentage'
        operator: 'GreaterThan'
        tuning: apiAlertTuning.apiCpu
        description: 'The API used over ${apiAlertTuning.apiCpu.threshold}% of its CPU limit on average across the alert window.'
      }
      {
        name: names.apiMemoryAlert
        metricName: 'MemoryPercentage'
        operator: 'GreaterThan'
        tuning: apiAlertTuning.apiMemory
        description: 'The API used over ${apiAlertTuning.apiMemory.threshold}% of its memory limit on average across the alert window.'
      }
    ]
    tags: environmentTags
    alertActionGroupId: alertActionGroup.id
    alertsEnabled: alertsEnabled(environmentName)
  }
}

output containerAppFqdn string = containerApp[length(passes) - 1].outputs.fqdn
output healthUrl string = containerApp[length(passes) - 1].outputs.healthUrl
output containerAppName string = containerAppName
