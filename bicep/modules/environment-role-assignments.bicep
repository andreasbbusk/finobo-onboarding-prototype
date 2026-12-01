// Role assignments in one environment's resource group. The ones at resource-group scope are made
// before it holds anything, so the deploy identity that fills it needs no role-assignment rights.

import { builtInRoleIds, PrincipalType } from './roles.bicep'
import { appSecretNames } from './key-vault.bicep'

param deployIdentityPrincipalId string
param apiIdentityPrincipalId string
param webIdentityPrincipalId string
param entraMailRouterIdentityPrincipalId string
param whatIfIdentityPrincipalId string
param whatIfRoleDefinitionId string

param keyVaultName string

// Both assigned through union-typed variables because principalType is an open string in the
// resource contract. Getting one wrong does not fail the template; it produces a grant whose
// principal type does not match the principal.
var servicePrincipal PrincipalType = 'ServicePrincipal'
var group PrincipalType = 'Group'

@description('Object id of the Entra security group that carries human access (D93). Never an individual user: granting and revoking a person becomes a group membership change, with no template edit and nothing per-person to audit.')
param humanAccessGroupObjectId string

resource deployCanManageEnvironment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, deployIdentityPrincipalId, builtInRoleIds.contributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.contributor)
    principalId: deployIdentityPrincipalId
    principalType: servicePrincipal
  }
}

// The API's vault provider loads every secret, so its identity reads the whole vault. Resource-group
// scope because the vault does not exist when this runs, and the resource group holds one vault.
resource apiCanReadSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, apiIdentityPrincipalId, builtInRoleIds.keyVaultSecretsUser)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.keyVaultSecretsUser)
    principalId: apiIdentityPrincipalId
    principalType: servicePrincipal
  }
}

var secretReaders = [
  { secretName: appSecretNames.trustedProxy, principalId: webIdentityPrincipalId }
  { secretName: appSecretNames.onboardingProof, principalId: webIdentityPrincipalId }
  { secretName: appSecretNames.resendApiKey, principalId: entraMailRouterIdentityPrincipalId }
]

// Scoped to the one secret so an app reads only its own; `scope` would need an `existing` secret,
// which ARM reads at deploy time, before the vault exists, so the name is built by hand.
#disable-next-line BCP174
resource appsCanReadTheirSecrets 'Microsoft.KeyVault/vaults/secrets/providers/roleAssignments@2022-04-01' = [
  for reader in secretReaders: {
    name: '${keyVaultName}/${reader.secretName}/Microsoft.Authorization/${guid(keyVaultName, reader.secretName, reader.principalId, builtInRoleIds.keyVaultSecretsUser)}'
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.keyVaultSecretsUser)
      principalId: reader.principalId
      principalType: servicePrincipal
    }
  }
]

resource whatIfCanPreview 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, whatIfIdentityPrincipalId, whatIfRoleDefinitionId)
  properties: {
    roleDefinitionId: whatIfRoleDefinitionId
    principalId: whatIfIdentityPrincipalId
    principalType: servicePrincipal
  }
}

resource humansCanRead 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, humanAccessGroupObjectId, builtInRoleIds.reader)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.reader)
    principalId: humanAccessGroupObjectId
    principalType: group
  }
}

// Secret values are set out of band by a person, never by this directory and never by a workflow.
// That needs write access to secrets, which Reader does not carry and which the API's identity
// deliberately does not have either.
resource humansCanWriteSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, humanAccessGroupObjectId, builtInRoleIds.keyVaultSecretsOfficer)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.keyVaultSecretsOfficer)
    principalId: humanAccessGroupObjectId
    principalType: group
  }
}

// A person creates the API's Graph certificate in the vault and downloads its public half
// (docs/setup/entra-tenant-setup.md §6).
resource humansCanManageCertificates 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, humanAccessGroupObjectId, builtInRoleIds.keyVaultCertificatesOfficer)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.keyVaultCertificatesOfficer)
    principalId: humanAccessGroupObjectId
    principalType: group
  }
}

// Resource-group scope for the same reason as the vault: main.bicep creates the namespace later.
resource apiCanSendMessages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, apiIdentityPrincipalId, builtInRoleIds.serviceBusDataSender)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.serviceBusDataSender)
    principalId: apiIdentityPrincipalId
    principalType: servicePrincipal
  }
}

resource apiCanReceiveMessages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, apiIdentityPrincipalId, builtInRoleIds.serviceBusDataReceiver)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.serviceBusDataReceiver)
    principalId: apiIdentityPrincipalId
    principalType: servicePrincipal
  }
}

// Developers read and re-send dead letters themselves, in prod too, since a dead letter is a lead
// write or an invitation that is lost until someone acts on it.
resource developersCanReceiveMessages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, humanAccessGroupObjectId, builtInRoleIds.serviceBusDataReceiver)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.serviceBusDataReceiver)
    principalId: humanAccessGroupObjectId
    principalType: group
  }
}

resource developersCanSendMessages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, humanAccessGroupObjectId, builtInRoleIds.serviceBusDataSender)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.serviceBusDataSender)
    principalId: humanAccessGroupObjectId
    principalType: group
  }
}
