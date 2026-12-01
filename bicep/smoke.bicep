// The staging smoke test: a Manual-trigger job that smoke-staging.yml deploys and starts after every
// staging release, the way deploy-migrations.yml runs migrate.bicep's job. It runs inside the
// environment because the apps admit only the VPN, which a GitHub runner is not on.

targetScope = 'resourceGroup'

import {
  containerAppByNameUrl
  containerRegistryName as defaultContainerRegistryName
  defaultWorkload
  environmentResourceNames
  platformResourceGroupName
} from './modules/naming.bicep'

import { workloadProfileName } from './modules/container-apps-environment.bicep'

// Staging only: the test books a real meeting, which prod must never do (PLAT-986).
@allowed([
  'staging'
])
param environmentName string

param workload string = defaultWorkload()

param location string = resourceGroup().location

@minLength(5)
@maxLength(50)
param containerRegistryName string = defaultContainerRegistryName(workload)

@description('The web image the release just deployed. The test needs only its Node runtime.')
param containerImageTag string

@description('Manifest to run (`sha256:<64 hex>`).')
@minLength(71)
param containerImageDigest string

@description('A phone number Finobo owns, E.164 (`+45…`). The booking puts it in a consultant\'s calendar.')
param attendeePhone string

@description('The address to book under, new each run: smoke-staging.yml passes a plus address of a mailbox Finobo owns, which receives the invitation.')
param attendeeEmail string

param tags object = {
  workload: workload
  managedBy: 'bicep'
}

var names = environmentResourceNames(workload, environmentName)

var registryLoginServer = '${containerRegistryName}${environment().suffixes.acrLoginServer}'

// The web app's identity: it already pulls this image and reads the proof secret, so the job holds
// nothing the web server does not.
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

module smokeJob 'br/public:avm/res/app/job:0.7.2' = {
  name: 'smoke-job'
  params: {
    name: names.smokeJob
    location: location
    tags: union(tags, {
      environment: environmentName
      webImageTag: containerImageTag
    })
    environmentResourceId: containerAppsEnvironment.id
    workloadProfileName: workloadProfileName

    managedIdentities: {
      userAssignedResourceIds: [
        webIdentity.id
      ]
    }

    registries: [
      {
        server: registryLoginServer
        identity: webIdentity.id
      }
    ]

    // Named as the web app names it, the one secret it is granted (modules/key-vault.bicep).
    secrets: [
      {
        name: 'onboarding-proof-secret'
        identity: webIdentity.id
        keyVaultUrl: '${keyVault.properties.vaultUri}secrets/OnboardingProof--Secret'
      }
    ]

    triggerType: 'Manual'
    manualTriggerConfig: {
      parallelism: 1
      replicaCompletionCount: 1
    }
    replicaTimeout: 300
    // No retry: a second booking would hide the first failure and take another slot.
    replicaRetryLimit: 0

    containers: [
      {
        name: 'smoke'
        image: '${registryLoginServer}/finobo/web@${containerImageDigest}'
        // Inline, so the test needs no image of its own.
        command: [
          'node'
          '--input-type=module'
          '--eval'
          loadTextContent('smoke.mjs')
        ]
        resources: {
          // Strings, as in migrate.bicep: ARM rejects a number at the module boundary.
          cpu: '0.25'
          memory: '0.5Gi'
        }
        // By name, as the web server calls the API: the public hostnames leave through the
        // environment's outbound address, which the apps' IP rules refuse (D184).
        env: [
          {
            name: 'API_URL'
            value: containerAppByNameUrl(names.containerApp)
          }
          {
            name: 'WEB_URL'
            value: containerAppByNameUrl(names.containerAppWeb)
          }
          {
            name: 'ONBOARDING_PROOF_SECRET'
            secretRef: 'onboarding-proof-secret'
          }
          {
            name: 'SMOKE_PHONE'
            value: attendeePhone
          }
          {
            name: 'SMOKE_EMAIL'
            value: attendeeEmail
          }
        ]
      }
    ]

    enableTelemetry: false
  }
}

output jobName string = smokeJob.outputs.name
