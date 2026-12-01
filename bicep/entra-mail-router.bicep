// The Entra mail router's container app: the endpoint the customer tenant's custom email provider
// calls. Deployed by release-staging.yml (to staging, then prod, then dev); never by
// infrastructure, and never as a pull request preview, so it takes no pull request number.

targetScope = 'resourceGroup'

import {
  EnvironmentName
  containerRegistryName as defaultContainerRegistryName
  defaultWorkload
  environmentResourceNames
  platformResourceGroupName
} from './modules/naming.bicep'

import { workloadProfileName } from './modules/container-apps-environment.bicep'

import { aspNetCoreEnvironments } from './modules/container-app.bicep'

import { customHostnames } from './modules/custom-hostnames.bicep'

import { containerAppPasses } from './modules/managed-certificates.bicep'

import { entraCustomers } from './modules/entra-customers.bicep'

import { appSecretNames } from './modules/key-vault.bicep'

import { mailSenderSettings, sentryDsn } from './modules/shared-app-settings.bicep'

param environmentName EnvironmentName

param workload string = defaultWorkload()

param location string = resourceGroup().location

@minLength(5)
@maxLength(50)
param containerRegistryName string = defaultContainerRegistryName(workload)

param containerImageRepository string = 'finobo/entra-mail-router'

@description('Commit sha the release is named after. Label only — the revision pins the digest.')
param containerImageTag string

@description('Manifest to run (`sha256:<64 hex>`). 71 is the length of a sha256 digest with prefix.')
@minLength(71)
param containerImageDigest string

@description('Hostnames the resource group\'s container apps already serve with a certificate, read by deploy-entra-mail-router.yml before it deploys. No default, so a deploy by hand cannot omit it and unbind one: without TLS, Entra sends no code.')
param certificateBoundHostnames string[]

param tags object = {
  workload: workload
  managedBy: 'bicep'
}

var names = environmentResourceNames(workload, environmentName)

type StringByEnvironment = {
  dev: string
  staging: string
  prod: string
}

// The finobo-entra-mail-router registration in each customer tenant. Blank until it exists, so the
// revision refuses to start: docs/setup/entra-tenant-setup.md creates it.
var mailRouterClientIds StringByEnvironment = {
  dev: 'd7635c02-4e59-44f4-9a46-cf2fd2c6d623'
  staging: '049e13d2-1816-4c47-be75-23a8add0bf71'
  prod: '8813fb5a-bf9b-427c-afae-ea84265790b1'
}

resource entraMailRouterIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: names.entraMailRouterIdentity
  scope: resourceGroup(platformResourceGroupName(workload))
}

resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2026-01-01' existing = {
  name: names.containerAppsEnvironment
}

resource keyVault 'Microsoft.KeyVault/vaults@2026-02-01' existing = {
  name: names.keyVault
}

var customHostname = toLower(customHostnames.entraMailRouter[environmentName])

// Derived rather than read back from the app, so the App ID URI is right on the first deploy too.
var host = empty(customHostname)
  ? '${names.containerAppEntraMailRouter}.${containerAppsEnvironment.properties.defaultDomain}'
  : customHostname

var clientId = mailRouterClientIds[environmentName]

// fail() because the default domain is only known at deploy time; Entra's portal refuses 120 characters or more.
var appIdUri = 'api://${host}/${clientId}'
var checkedAppIdUri = empty(clientId)
  ? ''
  : length(appIdUri) < 120
      ? appIdUri
      : fail('The Application ID URI is ${length(appIdUri)} characters and Entra accepts under 120. Set a shorter custom hostname for ${environmentName} in modules/custom-hostnames.bicep.')

var appSettings = {
  Entra__AuthenticationEvents__Instance: entraCustomers[environmentName].instance
  Entra__AuthenticationEvents__TenantId: entraCustomers[environmentName].tenantId
  Entra__AuthenticationEvents__ClientId: clientId
  // The registration's identifierUris must be exactly this, or Entra refuses the extension (1003014).
  Entra__AuthenticationEvents__AppIdUri: checkedAppIdUri
  ...mailSenderSettings(environmentName)
  Sentry__Dsn: sentryDsn
}

var passes = containerAppPasses(
  customHostname,
  certificateBoundHostnames,
  containerAppsEnvironment.id,
  names.entraMailRouterCertificate
)

// Its own nested deployment names, so they cannot collide with the API's.
// The router has no vault provider: Container Apps fetches its one secret with the router's identity.
@batchSize(1)
module containerApp 'modules/container-app.bicep' = [
  for (pass, index) in passes: {
    name: 'entra-mail-router-container-app-${index}'
    params: {
      name: names.containerAppEntraMailRouter
      containerName: 'entra-mail-router'
      location: location
      tags: union(tags, { environment: environmentName, entraMailRouterImageTag: containerImageTag })
      managedEnvironmentId: containerAppsEnvironment.id
      workloadProfileName: workloadProfileName
      registryLoginServer: '${containerRegistryName}${environment().suffixes.acrLoginServer}'
      containerImageRepository: containerImageRepository
      containerImageDigest: containerImageDigest
      identityResourceId: entraMailRouterIdentity.id
      identityClientId: entraMailRouterIdentity.properties.clientId
      aspNetCoreEnvironment: aspNetCoreEnvironments[environmentName]
      // One replica everywhere: a cold start can outlast Entra's 2-second callout window, and the
      // per-recipient send cap lives in process memory.
      minReplicas: 1
      containerCpu: '0.25'
      containerMemory: '0.5Gi'
      appSettings: appSettings
      secretEnvironmentVariables: [
        {
          name: 'Resend__ApiKey'
          secretName: 'resend-api-key'
          keyVaultUrl: '${keyVault.properties.vaultUri}secrets/${appSecretNames.resendApiKey}'
        }
      ]
      customDomains: pass.customDomains
      managedCertificates: pass.managedCertificates
      // No allowlist in any environment: Entra's callout service calls from the internet, and the
      // router authenticates every call with Entra's token instead.
      allowedIpAddressRanges: []
    }
  }
]

var origin = 'https://${host}'

output containerAppName string = names.containerAppEntraMailRouter
output containerAppFqdn string = containerApp[length(passes) - 1].outputs.fqdn
output healthUrl string = '${origin}/health'
output otpSendUrl string = '${origin}/otp-send'
output appIdUri string = checkedAppIdUri
