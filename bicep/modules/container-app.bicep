// Image is a digest parameter. A tag can move after the release looked at it.

import { CustomDomain, ManagedCertificate } from 'managed-certificates.bicep'

import { livenessProbeFailureThreshold, probeTimeoutSeconds } from 'probes.bicep'

param name string
param location string
param tags object

@description('The container inside the app, as the portal and the log tables name it.')
param containerName string = 'api'

param managedEnvironmentId string

@description('Must name a workload profile the target environment declares. Passed from that module so the two cannot disagree.')
param workloadProfileName string

param registryLoginServer string

@description('Repository path inside the registry, without the registry host and without the tag.')
param containerImageRepository string

@description('Manifest to run (`sha256:<64 hex>`).')
@minLength(71)
param containerImageDigest string

@description('The identity the app runs as: it pulls the image and fetches the secrets with it.')
param identityResourceId string

@description('Client id of that identity, passed to the app as AZURE_CLIENT_ID.')
param identityClientId string

@description('A second user-assigned identity, attached beside the first; the app names it itself, so AZURE_CLIENT_ID stays the first.')
param graphIdentityResourceId string?

@description('Set for an app that reads the vault; the app reads no vault without it.')
param keyVaultUri string?

@description('Non-secret env vars, merged after the four the container needs. Secrets stay in Key Vault; a key set in both resolves to the vault.')
param appSettings object

@description('A vault secret the container sees as an environment variable, fetched with the app\'s identity.')
type SecretEnvironmentVariable = {
  @description('The environment variable, such as Resend__ApiKey.')
  name: string

  @description('The Container Apps secret that holds it: lowercase letters, digits and dashes.')
  secretName: string

  @description('The secret\'s URL in the vault, without a version, so a rotated value needs no template change.')
  keyVaultUrl: string
}

@description('For an app that reads no vault itself; appended after appSettings.')
param secretEnvironmentVariables SecretEnvironmentVariable[] = []

@allowed(['Development', 'Staging', 'Production'])
param aspNetCoreEnvironment string

// @allowed on the parameter only checks a literal; a typed map catches a misspelling in a caller's map.
type AspNetCoreEnvironment = 'Development' | 'Staging' | 'Production'

type AspNetCoreEnvironmentByEnvironment = {
  dev: AspNetCoreEnvironment
  staging: AspNetCoreEnvironment
  prod: AspNetCoreEnvironment
}

@export()
@description('What each environment runs as. Exported so every app this module deploys runs as the same one.')
var aspNetCoreEnvironments AspNetCoreEnvironmentByEnvironment = {
  dev: 'Development'
  staging: 'Staging'
  prod: 'Production'
}

param containerPort int = 8080

@description('GET /health is 200; GET /api/health is 404. The /api prefix is the client base URL, not the host.')
param healthProbePath string = '/health'

@description('0 lets the app scale to zero between requests.')
@minValue(0)
param minReplicas int

@description('CPU cores as a string. Bicep has no decimal literal, so the value is parsed with json() rather than written as 0.5.')
param containerCpu string = '0.5'

param containerMemory string = '1Gi'

@description('CIDR ranges allowed through ingress, one Allow rule each. Empty adds no rules, so the app stays open to the internet.')
param allowedIpAddressRanges string[]

@description('The complete set the containerApps contract enumerates.')
type ManagedServiceIdentityType = 'None' | 'SystemAssigned' | 'SystemAssigned,UserAssigned' | 'UserAssigned'

@description('The complete set the containerApps contract enumerates.')
type ActiveRevisionsMode = 'Multiple' | 'Single'

@description('The complete set the containerApps contract enumerates.')
type IngressTransport = 'auto' | 'http' | 'http2' | 'tcp'

@description('The complete set the containerApps contract enumerates.')
type ContainerProbeType = 'Liveness' | 'Readiness' | 'Startup'

@description('Custom hostnames on the ingress; none by default.')
param customDomains CustomDomain[] = []

@description('Issued once the app carries their hostnames, which Container Apps requires first. A later deployment binds them.')
param managedCertificates ManagedCertificate[] = []

@description('The complete set the containerApps contract enumerates.')
type IpSecurityRestrictionAction = 'Allow' | 'Deny'

// Every value below is an open string in the resource contract, so a misspelling deploys rather
// than failing. Assigning through union-typed variables is what makes each one a compile error.
var identityType ManagedServiceIdentityType = 'UserAssigned'
var activeRevisionsMode ActiveRevisionsMode = 'Single'
var ingressTransport IngressTransport = 'auto'
var startupProbeType ContainerProbeType = 'Startup'
var readinessProbeType ContainerProbeType = 'Readiness'
var livenessProbeType ContainerProbeType = 'Liveness'
// One action for every rule, because Azure rejects a mix of Allow and Deny. Any address not listed is refused.
var ipSecurityRestrictionAction IpSecurityRestrictionAction = 'Allow'

var probeTarget = {
  path: healthProbePath
  port: containerPort
}

resource containerApp 'Microsoft.App/containerApps@2026-01-01' = {
  name: name
  location: location
  tags: tags
  identity: {
    type: identityType
    userAssignedIdentities: union(
      { '${identityResourceId}': {} },
      graphIdentityResourceId == null ? {} : { '${graphIdentityResourceId!}': {} }
    )
  }
  properties: {
    environmentId: managedEnvironmentId
    workloadProfileName: workloadProfileName
    configuration: {
      activeRevisionsMode: activeRevisionsMode
      ingress: {
        external: true
        targetPort: containerPort
        transport: ingressTransport
        allowInsecure: false
        customDomains: empty(customDomains) ? null : customDomains
        // Named by position because rule names must be unique within the app.
        ipSecurityRestrictions: [
          for (ipAddressRange, index) in allowedIpAddressRanges: {
            name: 'allow-${index}'
            ipAddressRange: ipAddressRange
            action: ipSecurityRestrictionAction
          }
        ]
      }
      // Pulled with the app identity's AcrPull. The registry admin user is disabled.
      registries: [
        {
          server: registryLoginServer
          identity: identityResourceId
        }
      ]
      secrets: empty(secretEnvironmentVariables)
        ? null
        : map(secretEnvironmentVariables, secret => {
            name: secret.secretName
            identity: identityResourceId
            keyVaultUrl: secret.keyVaultUrl
          })
    }
    template: {
      containers: [
        {
          name: containerName
          image: '${registryLoginServer}/${containerImageRepository}@${containerImageDigest}'
          resources: {
            cpu: json(containerCpu)
            memory: containerMemory
          }
          // Container-required vars first, then the environment's appSettings, then its vault secrets.
          env: concat(
            [
              {
                name: 'ASPNETCORE_ENVIRONMENT'
                value: aspNetCoreEnvironment
              }
              {
                name: 'ASPNETCORE_HTTP_PORTS'
                value: string(containerPort)
              }
              // DefaultAzureCredential picks a user-assigned identity only when it is told which one.
              // The app carries a user-assigned identity only, so omitting this does not fall back
              // to the right one — it fails to acquire a token at all.
              {
                name: 'AZURE_CLIENT_ID'
                value: identityClientId
              }
            ],
            // Address only. The app resolves secrets through the identity above.
            keyVaultUri == null
              ? []
              : [
                  {
                    name: 'KeyVault__Uri'
                    value: keyVaultUri
                  }
                ],
            map(items(appSettings), setting => {
              name: setting.key
              value: setting.value
            }),
            map(secretEnvironmentVariables, secret => {
              name: secret.name
              secretRef: secret.secretName
            })
          )
          probes: [
            // The startup probe is what turns a misconfigured revision into a failed revision:
            // it never becomes ready, so ingress keeps serving the previous one.
            {
              type: startupProbeType
              httpGet: probeTarget
              initialDelaySeconds: 2
              periodSeconds: 3
              failureThreshold: 20
            }
            {
              type: readinessProbeType
              httpGet: probeTarget
              periodSeconds: 10
              timeoutSeconds: probeTimeoutSeconds
              failureThreshold: 3
            }
            {
              type: livenessProbeType
              httpGet: probeTarget
              periodSeconds: 30
              timeoutSeconds: probeTimeoutSeconds
              failureThreshold: livenessProbeFailureThreshold
            }
          ]
        }
      ]
      // No rules: an app with ingress gets Container Apps' default HTTP rule, which wakes it from zero.
      scale: {
        minReplicas: minReplicas
        // One replica: the API's OTP counters and the mail router's send cap live in process memory.
        maxReplicas: 1
      }
    }
  }
}

// After the app: Container Apps refuses a managed certificate for a hostname no app carries yet.
module issuedCertificates 'managed-certificates.bicep' = if (!empty(managedCertificates)) {
  name: '${deployment().name}-certificates'
  params: {
    managedEnvironmentId: managedEnvironmentId
    location: location
    tags: tags
    managedCertificates: managedCertificates
  }
  dependsOn: [
    containerApp
  ]
}

output id string = containerApp.id
output fqdn string = containerApp.properties.configuration.ingress.fqdn
output healthUrl string = 'https://${containerApp.properties.configuration.ingress.fqdn}${healthProbePath}'
