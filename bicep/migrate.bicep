// Deployed by the release pipeline, not deploy-infrastructure.yml: the image is a deployment, not
// infrastructure. The job comes from the AVM module (D164); README.md covers the tag pin.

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
} from './modules/naming.bicep'

import { workloadProfileName } from './modules/container-apps-environment.bicep'

param environmentName EnvironmentName

@description('Set by preview-deploy.yml only: creates that pull request\'s database on dev\'s server, and a job that migrates it.')
param pullRequestNumber PullRequestNumber?

param workload string = defaultWorkload()

param location string = resourceGroup().location

@minLength(5)
@maxLength(50)
param containerRegistryName string = defaultContainerRegistryName(workload)

param containerImageRepository string = 'finobo/migrator'

@description('Tag the release is named after: a commit sha, or pr-<N>-<sha> for a preview. Label only — the job pins the digest.')
param containerImageTag string

@description('Manifest to run (`sha256:<64 hex>`).')
@minLength(71)
param containerImageDigest string

@description('CPU cores. A string because the AVM module types it so.')
param containerCpu string = '0.5'

param containerMemory string = '1Gi'

// An untimed ceiling, so a migration blocked on a lock fails the release instead of hanging it.
@minValue(1)
param replicaTimeoutSeconds int = 900

// No retry: a second attempt after a partial failure hides the first failure.
@minValue(0)
param replicaRetryLimit int = 0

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

var jobName = preview.?migrationJob ?? names.migrationJob
var databaseName = preview.?postgresDatabase ?? names.postgresDatabase

var environmentTags = union(
  tags,
  {
    environment: environmentName
    migratorImageTag: containerImageTag
  },
  preview == null ? {} : { pullRequest: string(pullRequestNumber) }
)

var registryLoginServer = '${containerRegistryName}${environment().suffixes.acrLoginServer}'

resource migratorIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: names.migratorIdentity
  scope: resourceGroup(platformResourceGroupName(workload))
}

resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2026-01-01' existing = {
  name: names.containerAppsEnvironment
}

resource postgresServer 'Microsoft.DBforPostgreSQL/flexibleServers@2025-08-01' existing = {
  name: names.postgresServer
}

// The environment's own database belongs to main.bicep; only a preview's is created here, the same
// way modules/postgres.bicep creates that one.
resource previewDatabase 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2025-08-01' = if (preview != null) {
  parent: postgresServer
  name: databaseName
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

// Suffixed so a preview's nested deployment cannot collide with dev's own release. A preview gets
// a job of its own because `az containerapp job start --args` is ignored (azure-container-apps#1360).
module migrationJob 'br/public:avm/res/app/job:0.7.2' = {
  name: preview == null ? 'migration-job' : 'migration-job-pr${pullRequestNumber}'
  params: {
    name: jobName
    location: location
    tags: environmentTags
    environmentResourceId: containerAppsEnvironment.id
    // Imported so it cannot disagree with the environment's declared profile.
    workloadProfileName: workloadProfileName

    managedIdentities: {
      userAssignedResourceIds: [
        migratorIdentity.id
      ]
    }

    // Pull by identity. The registry has no admin user, so the job holds no registry credential.
    registries: [
      {
        server: registryLoginServer
        identity: migratorIdentity.id
      }
    ]

    triggerType: 'Manual'
    manualTriggerConfig: {
      parallelism: 1
      // Two replicas would race each other for the same migration lock.
      replicaCompletionCount: 1
    }
    replicaTimeout: replicaTimeoutSeconds
    replicaRetryLimit: replicaRetryLimit

    containers: [
      {
        name: 'migrate'
        // Digest, because a tag can move after the release resolved it.
        image: '${registryLoginServer}/${containerImageRepository}@${containerImageDigest}'
        // Here, not at start time: `az containerapp job start --args` is ignored
        // (azure-container-apps#1360).
        args: [
          '--grant-principal'
          names.apiIdentity
        ]
        resources: {
          // Must stay a string: ARM rejects a number at the module boundary, and what-if then
          // silently drops the job from the plan.
          cpu: containerCpu
          memory: containerMemory
        }
        // Postgres matches the login on the principal (resource) name; the token is requested for
        // the client id. Both are needed.
        env: [
          {
            name: 'Migrator__Host'
            value: postgresServerFqdn(names.postgresServer)
          }
          {
            name: 'Migrator__Database'
            value: databaseName
          }
          {
            name: 'Migrator__ManagedIdentityClientId'
            value: migratorIdentity.properties.clientId
          }
          {
            name: 'Migrator__ManagedIdentityPrincipal'
            value: names.migratorIdentity
          }
        ]
      }
    ]

    // Off: it adds a usage-reporting deployment to the resource group on every release.
    enableTelemetry: false
  }
}

output jobName string = migrationJob.outputs.name
output postgresServerFqdn string = postgresServerFqdn(names.postgresServer)
