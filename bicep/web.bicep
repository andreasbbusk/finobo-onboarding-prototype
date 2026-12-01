// The web container app, and nothing else. Deployed by the release pipelines, after the API
// (.github/workflows/release-*.yml), never by deploy-infrastructure.yml.
//
// Same boundary as api.bicep: the environment is infrastructure; the image tag is
// a deployment. This file owns the one web resource that has to name one.

targetScope = 'resourceGroup'

import {
  EnvironmentName
  PullRequestNumber
  containerAppByNameUrl
  containerAppUrl
  containerRegistryName as defaultContainerRegistryName
  defaultWorkload
  environmentResourceNames
  platformResourceGroupName
  previewResourceNames
} from './modules/naming.bicep'

import { workloadProfileName } from './modules/container-apps-environment.bicep'

import { developerIpAddresses, ingressIpAddressRanges, testerIpAddresses } from './modules/allowed-ip-addresses.bicep'

import { customHostnames } from './modules/custom-hostnames.bicep'

import { containerAppPasses } from './modules/managed-certificates.bicep'

param environmentName EnvironmentName

@description('Set by preview-deploy.yml only: deploys that pull request\'s preview web app beside dev\'s own.')
param pullRequestNumber PullRequestNumber?

@description('A preview only: true points it at its own preview API; false at dev\'s API, for a pull request that leaves the API alone.')
param ownApi bool = false

param workload string = defaultWorkload()

param location string = resourceGroup().location

@minLength(5)
@maxLength(50)
param containerRegistryName string = defaultContainerRegistryName(workload)

param containerImageRepository string = 'finobo/web'

@description('Tag the release is named after: a commit sha, or pr-<N>-<sha> for a preview. The revision pins the digest. This tag is a label.')
param containerImageTag string

@description('The manifest that runs, as `sha256:<64 hex>`.')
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

var apiAppName = ownApi ? preview.?containerApp ?? names.containerApp : names.containerApp
var webAppName = preview.?containerAppWeb ?? names.containerAppWeb
// The hostname names the environment's own web app, so a preview never carries it.
var customHostname = preview == null ? toLower(customHostnames.web[environmentName]) : ''
var hasManagedCertificate = !empty(customHostname)

var environmentTags = union(
  tags,
  {
    environment: environmentName
    webImageTag: containerImageTag
  },
  preview == null ? {} : { pullRequest: string(pullRequestNumber) }
)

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

// 10 is the module's default; a preview serves one person looking at one pull request.
var maxReplicas = preview == null ? 10 : 1

// Prod's web app is public, its API is not (D197). Zero rules admit every caller.
var allowedIpAddressRanges = environmentName == 'prod'
  ? []
  : ingressIpAddressRanges(
      environmentName,
      union(developerIpAddresses, testerIpAddresses),
      webAppName,
      hasManagedCertificate
    )

// Dev's for a preview too, which is part of dev.
resource webIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: names.webIdentity
  scope: resourceGroup(platformResourceGroupName(workload))
}

resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2026-01-01' existing = {
  name: names.containerAppsEnvironment
}

resource keyVault 'Microsoft.KeyVault/vaults@2026-02-01' existing = {
  name: names.keyVault
}

// By name, not FQDN: the FQDN resolves to the environment's public address, so the call leaves
// through the outbound IP and the API's allowlist refuses it.
var apiUrl = containerAppByNameUrl(apiAppName)

// Redirects and absolute links use this, so it names the custom hostname or a preview's own host.
var webAppUrl = empty(customHostname)
  ? containerAppUrl(webAppName, containerAppsEnvironment.properties.defaultDomain)
  : 'https://${customHostname}'

var passes = containerAppPasses(
  customHostname,
  certificateBoundHostnames,
  containerAppsEnvironment.id,
  names.webCertificate
)

// Suffixed so a preview's nested deployments cannot collide with dev's own release.
var containerAppDeploymentName = preview == null ? 'web-container-app' : 'web-container-app-pr${pullRequestNumber}'

@batchSize(1)
module containerApp 'modules/web-container-app.bicep' = [
  for (pass, index) in passes: {
    name: '${containerAppDeploymentName}-${index}'
    params: {
      name: webAppName
      location: location
      tags: environmentTags
      managedEnvironmentId: containerAppsEnvironment.id
      workloadProfileName: workloadProfileName
      registryLoginServer: '${containerRegistryName}${environment().suffixes.acrLoginServer}'
      containerImageRepository: containerImageRepository
      containerImageDigest: containerImageDigest
      identityResourceId: webIdentity.id
      keyVaultUri: keyVault.properties.vaultUri
      apiUrl: apiUrl
      webAppUrl: webAppUrl
      nodeEnv: 'production'
      minReplicas: minReplicas[environmentName]
      maxReplicas: maxReplicas
      allowedIpAddressRanges: allowedIpAddressRanges
      customDomains: pass.customDomains
      managedCertificates: pass.managedCertificates
    }
  }
]

output containerAppFqdn string = containerApp[length(passes) - 1].outputs.fqdn
output healthUrl string = containerApp[length(passes) - 1].outputs.healthUrl
output containerAppName string = webAppName
output apiUrl string = apiUrl
output webAppUrl string = webAppUrl
