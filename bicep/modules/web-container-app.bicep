// The web container app. Same ingress, probe, scale and ACR-pull shape as
// modules/container-app.bicep, but Node env instead of ASP.NET.

import { CustomDomain, ManagedCertificate } from 'managed-certificates.bicep'
import { appSecretNames } from 'key-vault.bicep'

import { livenessProbeFailureThreshold, probeTimeoutSeconds } from 'probes.bicep'

param name string
param location string
param tags object

param managedEnvironmentId string

@description('Must name a workload profile the target environment declares.')
param workloadProfileName string

param registryLoginServer string

@description('Repository path inside the registry, without the registry host and without the tag.')
param containerImageRepository string = 'finobo/web'

@description('The exact manifest to run, as `sha256:<64 hex>`. Supplied per deployment; prod runs the image staging ran, by digest.')
@minLength(71)
param containerImageDigest string

@description('The identity the app runs as: it pulls the image and fetches the secrets with it.')
param identityResourceId string

param keyVaultUri string

@description('Backend base URL the server functions call. The browser never sees it. Names the API container app inside the environment.')
param apiUrl string

@description('Public origin of this web app. Used for redirects, cookies and absolute links.')
param webAppUrl string

@description('Node NODE_ENV. Deployed builds always run production.')
@allowed(['production'])
param nodeEnv string = 'production'

param containerPort int = 8080

@description('TanStack Start health route. GET /healthz returns 200 ok.')
param healthProbePath string = '/healthz'

@minValue(0)
param minReplicas int

@minValue(1)
param maxReplicas int = 10

@minValue(1)
param concurrentRequests int = 50

param containerCpu string = '0.5'

param containerMemory string = '1Gi'

@description('CIDR ranges allowed through ingress, one Allow rule each. Empty adds no rules, so the app stays open to the internet.')
param allowedIpAddressRanges string[]

@description('Custom hostnames on the ingress; none by default.')
param customDomains CustomDomain[] = []

@description('Issued once the app carries their hostnames, which Container Apps requires first. A later deployment binds them.')
param managedCertificates ManagedCertificate[] = []

type ManagedServiceIdentityType = 'None' | 'SystemAssigned' | 'SystemAssigned,UserAssigned' | 'UserAssigned'
type ActiveRevisionsMode = 'Multiple' | 'Single'
type IngressTransport = 'auto' | 'http' | 'http2' | 'tcp'
type ContainerProbeType = 'Liveness' | 'Readiness' | 'Startup'
type IpSecurityRestrictionAction = 'Allow' | 'Deny'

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

// Key Vault secret names use the .NET configuration provider's double-dash form.
var trustedProxySecretUrl = '${keyVaultUri}secrets/${appSecretNames.trustedProxy}'
var onboardingProofSecretUrl = '${keyVaultUri}secrets/${appSecretNames.onboardingProof}'

resource containerApp 'Microsoft.App/containerApps@2026-01-01' = {
  name: name
  location: location
  tags: tags
  identity: {
    type: identityType
    userAssignedIdentities: {
      '${identityResourceId}': {}
    }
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
      registries: [
        {
          server: registryLoginServer
          identity: identityResourceId
        }
      ]
      secrets: [
        {
          name: 'trusted-proxy-secret'
          identity: identityResourceId
          keyVaultUrl: trustedProxySecretUrl
        }
        {
          name: 'onboarding-proof-secret'
          identity: identityResourceId
          keyVaultUrl: onboardingProofSecretUrl
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'web'
          image: '${registryLoginServer}/${containerImageRepository}@${containerImageDigest}'
          resources: {
            cpu: json(containerCpu)
            memory: containerMemory
          }
          env: [
            {
              name: 'NODE_ENV'
              value: nodeEnv
            }
            {
              name: 'PORT'
              value: string(containerPort)
            }
            {
              name: 'HOST'
              value: '0.0.0.0'
            }
            {
              name: 'API_URL'
              value: apiUrl
            }
            {
              name: 'WEB_APP_URL'
              value: webAppUrl
            }
            {
              name: 'TRUSTED_PROXY_SECRET'
              secretRef: 'trusted-proxy-secret'
            }
            {
              name: 'ONBOARDING_PROOF_SECRET'
              secretRef: 'onboarding-proof-secret'
            }
          ]
          probes: [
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
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [
          {
            name: 'http-concurrency'
            http: {
              metadata: {
                concurrentRequests: string(concurrentRequests)
              }
            }
          }
        ]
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

output fqdn string = containerApp.properties.configuration.ingress.fqdn
output healthUrl string = 'https://${containerApp.properties.configuration.ingress.fqdn}${healthProbePath}'
