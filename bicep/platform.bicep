// Layer 1 of two. Declares every resource group and everything shared across environments, and
// makes every role assignment in the whole design.
//
// Run by a person (or a group member) holding Owner or Contributor + User Access Administrator on
// the subscription. It is deliberately not runnable by the pipeline: Contributor's NotActions
// include Microsoft.Authorization/*/Write, so a deploy identity cannot create role assignments,
// and giving it that right would erase the point of having a narrow deploy identity at all.
//
// main.bicep is layer 2 and runs per environment as that environment's deploy identity.

targetScope = 'subscription'

import {
  EnvironmentName
  containerRegistryName as defaultContainerRegistryName
  defaultWorkload
  environmentResourceNames
  platformResourceGroupName
  redirectsIdentityName
  whatIfIdentityName
} from './modules/naming.bicep'

@description('West Europe. EU data residency is a hard requirement (E10).')
param location string = 'westeurope'

@description('Defaulted from modules/naming.bicep, which is where the coupling with main.bicep is written down: both layers derive the shared resource group name from this, so overriding it here alone points main.bicep at a resource group that was never created. There is no region parameter — names carry no region, and location above is the only place a region is named.')
param workload string = defaultWorkload()

@description('All three environments exist from the first deployment (D95). Adding a third later would mean revisiting every resource name, every federated credential subject and every secret.')
param environments EnvironmentName[] = [
  'dev'
  'staging'
  'prod'
]

@description('Globally unique across all of Azure, alphanumeric only, 5-50 characters. Derived from modules/naming.bicep rather than stated in a parameter file, so the name this creates and the login server main.bicep builds cannot be two strings maintained apart. It stays a parameter, and keeps its length constraints, because the derived name can be taken already: registry names are global, and if it is, the deployment fails on the registry and nothing else, and an override here is the fix.')
@minLength(5)
@maxLength(50)
param containerRegistryName string = defaultContainerRegistryName(workload)

@description('Object id of the Entra security group that receives all human access (D93). No default on purpose: there is no correct value to guess, and a wrong one would grant a stranger. Pinned to exactly 36 characters, which is the length of a canonical GUID and the most a Bicep parameter can express — there is no pattern decorator (BCP057), so hex digits and hyphen positions go unchecked and only a deployment discovers a well-formed but wrong id. It still earns its place with a real value present: measured, it rejects the 32-character unhyphenated form, the 38-character brace-wrapped form, and a group display name pasted in place of an id, all during parameter validation before a resource is touched.')
@minLength(36)
@maxLength(36)
param humanAccessGroupObjectId string

@description('owner/repo whose workflows may exchange a GitHub OIDC token for a deploy identity.')
param gitHubOwnerRepo string = 'Finobo-Group-ApS/finobo-monorepo'

param tags object = {
  workload: workload
  managedBy: 'bicep'
}

resource platformResourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: platformResourceGroupName(workload)
  location: location
  tags: tags
}

// Declared, not created by hand, so no step in standing this platform up lives only in a shell
// history.
resource environmentResourceGroups 'Microsoft.Resources/resourceGroups@2025-04-01' = [
  for environmentName in environments: {
    name: environmentResourceNames(workload, environmentName).resourceGroup
    location: location
    tags: union(tags, {
      environment: environmentName
    })
  }
]

module containerRegistry 'modules/container-registry.bicep' = {
  scope: platformResourceGroup
  name: 'container-registry'
  params: {
    name: containerRegistryName
    location: location
    tags: tags
  }
}

// Every environment's identities live in the platform resource group, so destroying an
// environment leaves its identities — and therefore the role assignments below — intact.
module managedIdentities 'modules/managed-identities.bicep' = [
  for environmentName in environments: {
    scope: platformResourceGroup
    name: 'managed-identities-${environmentName}'
    params: {
      location: location
      tags: union(tags, {
        environment: environmentName
      })
      deployIdentityName: environmentResourceNames(workload, environmentName).deployIdentity
      apiIdentityName: environmentResourceNames(workload, environmentName).apiIdentity
      webIdentityName: environmentResourceNames(workload, environmentName).webIdentity
      entraMailRouterIdentityName: environmentResourceNames(workload, environmentName).entraMailRouterIdentity
      migratorIdentityName: environmentResourceNames(workload, environmentName).migratorIdentity
      graphIdentityName: environmentResourceNames(workload, environmentName).graphIdentity
      gitHubOwnerRepo: gitHubOwnerRepo
      gitHubEnvironmentName: environmentName
    }
  }
]

// Only staging's code gets this subject, and the identity's only rights are in Entra, granted by hand: docs/setup/entra-tenant-setup.md#preview-callbacks-on-devs-staff-registration
module redirectsIdentity 'modules/github-oidc-identity.bicep' = {
  scope: platformResourceGroup
  name: 'redirects-identity'
  params: {
    location: location
    tags: union(tags, {
      environment: 'dev'
    })
    name: redirectsIdentityName(workload)
    credentialName: 'github-dev-redirects'
    subject: 'repo:${gitHubOwnerRepo}:environment:dev-redirects'
  }
}

// infra-what-if.yml's identity, one for all three environments: the pull_request subject names none.
// Any same-repository pull request gets that subject (a fork's run gets no token), so whatIfRole bounds it.
module whatIfIdentity 'modules/github-oidc-identity.bicep' = {
  scope: platformResourceGroup
  name: 'what-if-identity'
  params: {
    location: location
    tags: tags
    name: whatIfIdentityName(workload)
    credentialName: 'github-pull-request'
    subject: 'repo:${gitHubOwnerRepo}:pull_request'
  }
}

// Any same-repository pull request can run a job as the what-if identity, so this role is all that
// bounds it. Reader's */read plus the what-if call, minus log queries: Reader can query a Log
// Analytics workspace, and prod's logs are no business of a pull request. Minus the workspace's
// shared keys too, which Log Analytics Reader also excludes: they write logs. listKeys is excluded
// as well: unlike most list* operations it has a /read form, which */read would grant. It carries no
// DataActions, so no secret value, queue message or registry content, and no other list* action, so
// no other keys.
resource whatIfRole 'Microsoft.Authorization/roleDefinitions@2022-04-01' = {
  name: guid(subscription().id, 'bicep-what-if')
  properties: {
    roleName: 'Bicep what-if (${workload})'
    description: 'Read resources and preview a deployment with what-if. Held by the pull request what-if identity.'
    type: 'CustomRole'
    assignableScopes: [
      subscription().id
    ]
    permissions: [
      {
        actions: [
          '*/read'
          'Microsoft.Resources/deployments/whatIf/action'
        ]
        notActions: [
          'Microsoft.OperationalInsights/workspaces/query/*/read'
          'Microsoft.Insights/logs/*/read'
          'Microsoft.OperationalInsights/workspaces/sharedKeys/*'
          'Microsoft.OperationalInsights/workspaces/listKeys/read'
        ]
      }
    ]
  }
}

module platformRoleAssignments 'modules/platform-role-assignments.bicep' = [
  for (environmentName, index) in environments: {
    scope: platformResourceGroup
    name: 'platform-role-assignments-${environmentName}'
    params: {
      // The module output, not the containerRegistryName parameter. Both hold the same string, but
      // platform-role-assignments.bicep resolves the registry with `existing` by name, and neither
      // `existing` nor resourceId() creates a dependency edge — so passing the parameter left the
      // compiled graph with these assignments depending on the identities and the resource group and
      // not on the registry, free to attempt AcrPush before the registry existed.
      registryName: containerRegistry.outputs.name
      apiIdentityName: environmentResourceNames(workload, environmentName).apiIdentity
      webIdentityName: environmentResourceNames(workload, environmentName).webIdentity
      entraMailRouterIdentityName: environmentResourceNames(workload, environmentName).entraMailRouterIdentity
      migratorIdentityName: environmentResourceNames(workload, environmentName).migratorIdentity
      graphIdentityName: environmentResourceNames(workload, environmentName).graphIdentity
      deployIdentityPrincipalId: managedIdentities[index].outputs.deployIdentityPrincipalId
      apiIdentityPrincipalId: managedIdentities[index].outputs.apiIdentityPrincipalId
      webIdentityPrincipalId: managedIdentities[index].outputs.webIdentityPrincipalId
      entraMailRouterIdentityPrincipalId: managedIdentities[index].outputs.entraMailRouterIdentityPrincipalId
      migratorIdentityPrincipalId: managedIdentities[index].outputs.migratorIdentityPrincipalId
      whatIfIdentityPrincipalId: whatIfIdentity.outputs.principalId
      whatIfRoleDefinitionId: whatIfRole.id
    }
  }
]

// Reader for the access group on the platform resource group, so its members can see the shared
// registry and the identities. Its own module, deployed once, because everything else on this scope
// is per-environment — modules/platform-human-access.bicep explains why that distinction matters.
module platformHumanAccess 'modules/platform-human-access.bicep' = {
  scope: platformResourceGroup
  name: 'platform-human-access'
  params: {
    humanAccessGroupObjectId: humanAccessGroupObjectId
  }
}

module environmentRoleAssignments 'modules/environment-role-assignments.bicep' = [
  for (environmentName, index) in environments: {
    scope: environmentResourceGroups[index]
    name: 'environment-role-assignments-${environmentName}'
    params: {
      deployIdentityPrincipalId: managedIdentities[index].outputs.deployIdentityPrincipalId
      apiIdentityPrincipalId: managedIdentities[index].outputs.apiIdentityPrincipalId
      webIdentityPrincipalId: managedIdentities[index].outputs.webIdentityPrincipalId
      entraMailRouterIdentityPrincipalId: managedIdentities[index].outputs.entraMailRouterIdentityPrincipalId
      whatIfIdentityPrincipalId: whatIfIdentity.outputs.principalId
      whatIfRoleDefinitionId: whatIfRole.id
      keyVaultName: environmentResourceNames(workload, environmentName).keyVault
      humanAccessGroupObjectId: humanAccessGroupObjectId
    }
  }
]

output containerRegistryLoginServer string = containerRegistry.outputs.loginServer

@description('Per-environment identity facts the GitHub workflow needs. Client ids and resource ids are identifiers, not credentials — the credential is the OIDC exchange, which holds no stored secret.')
output environmentIdentities array = [
  for (environmentName, index) in environments: {
    environment: environmentName
    resourceGroup: environmentResourceNames(workload, environmentName).resourceGroup
    deployIdentityClientId: managedIdentities[index].outputs.deployIdentityClientId
    apiIdentityClientId: managedIdentities[index].outputs.apiIdentityClientId
    migratorIdentityClientId: managedIdentities[index].outputs.migratorIdentityClientId
  }
]

@description('The repository variable AZURE_WHAT_IF_CLIENT_ID. An identifier, not a credential.')
output whatIfIdentityClientId string = whatIfIdentity.outputs.clientId
