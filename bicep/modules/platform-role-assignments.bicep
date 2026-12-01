import { builtInRoleIds, PrincipalType } from './roles.bicep'

param registryName string
param apiIdentityName string
param webIdentityName string
param entraMailRouterIdentityName string
param migratorIdentityName string
param graphIdentityName string
param deployIdentityPrincipalId string
param apiIdentityPrincipalId string
param webIdentityPrincipalId string
param entraMailRouterIdentityPrincipalId string
param migratorIdentityPrincipalId string
param whatIfIdentityPrincipalId string
param whatIfRoleDefinitionId string

resource registry 'Microsoft.ContainerRegistry/registries@2025-11-01' existing = {
  name: registryName
}

var appIdentityPrincipals = [
  { name: apiIdentityName, principalId: apiIdentityPrincipalId }
  { name: webIdentityName, principalId: webIdentityPrincipalId }
  { name: entraMailRouterIdentityName, principalId: entraMailRouterIdentityPrincipalId }
]

resource appIdentities 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = [
  for appIdentity in appIdentityPrincipals: {
    name: appIdentity.name
  }
]

resource migratorIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: migratorIdentityName
}

resource graphIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: graphIdentityName
}

var servicePrincipal PrincipalType = 'ServicePrincipal'

resource deployCanPushImages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: registry
  name: guid(registry.id, deployIdentityPrincipalId, builtInRoleIds.acrPush)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.acrPush)
    principalId: deployIdentityPrincipalId
    principalType: servicePrincipal
  }
}

var importRoleId = builtInRoleIds.containerRegistryDataImporterAndDataReader

resource deployCanImportImages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: registry
  name: guid(registry.id, deployIdentityPrincipalId, importRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', importRoleId)
    principalId: deployIdentityPrincipalId
    principalType: servicePrincipal
  }
}

resource appsCanPullImages 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for appIdentity in appIdentityPrincipals: {
    scope: registry
    name: guid(registry.id, appIdentity.principalId, builtInRoleIds.acrPull)
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.acrPull)
      principalId: appIdentity.principalId
      principalType: servicePrincipal
    }
  }
]

resource deployCanAssignAppIdentities 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for (appIdentity, index) in appIdentityPrincipals: {
    scope: appIdentities[index]
    name: guid(appIdentities[index].id, deployIdentityPrincipalId, builtInRoleIds.managedIdentityOperator)
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.managedIdentityOperator)
      principalId: deployIdentityPrincipalId
      principalType: servicePrincipal
    }
  }
]

// Pull only: the migrator authenticates to Postgres with its own token and reads no secret.
resource migratorCanPullImages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: registry
  name: guid(registry.id, migratorIdentityPrincipalId, builtInRoleIds.acrPull)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.acrPull)
    principalId: migratorIdentityPrincipalId
    principalType: servicePrincipal
  }
}

resource deployCanAssignMigratorIdentity 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: migratorIdentity
  name: guid(migratorIdentity.id, deployIdentityPrincipalId, builtInRoleIds.managedIdentityOperator)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.managedIdentityOperator)
    principalId: deployIdentityPrincipalId
    principalType: servicePrincipal
  }
}

// main.bicep reads the migrator identity's principal id from this resource group, so a what-if of
// main.bicep reads it too. Scoped to the identity, not the resource group: the group also holds the
// registry, and */read there would pull images.
resource whatIfCanReadMigratorIdentity 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: migratorIdentity
  name: guid(migratorIdentity.id, whatIfIdentityPrincipalId, whatIfRoleDefinitionId)
  properties: {
    roleDefinitionId: whatIfRoleDefinitionId
    principalId: whatIfIdentityPrincipalId
    principalType: servicePrincipal
  }
}

resource deployCanAssignGraphIdentity 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: graphIdentity
  name: guid(graphIdentity.id, deployIdentityPrincipalId, builtInRoleIds.managedIdentityOperator)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.managedIdentityOperator)
    principalId: deployIdentityPrincipalId
    principalType: servicePrincipal
  }
}
