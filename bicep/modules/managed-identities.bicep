// One identity per job, so none can do another's; user-assigned so they and their role
// assignments survive the app or job being recreated.

param location string
param tags object

param deployIdentityName string
param apiIdentityName string
param webIdentityName string
param entraMailRouterIdentityName string

param migratorIdentityName string

param graphIdentityName string

@description('owner/repo of the GitHub repository allowed to exchange a token for the deploy identity.')
param gitHubOwnerRepo string

@description('The GitHub Environment this credential is scoped to. One credential per environment is what stops a workflow deploying an environment it was not authorised for.')
param gitHubEnvironmentName string

@description('Only the value this module emits. Azure workload identity federation documents this as the required audience rather than enumerating a set, so it is a self-imposed constraint rather than a transcription.')
type FederatedCredentialAudience = 'api://AzureADTokenExchange'

@description('Only the value this module emits. GitHub publishes exactly one OIDC issuer; the contract types it as any string, and a wrong one fails the token exchange with an authorisation error that names neither half.')
type FederatedCredentialIssuer = 'https://token.actions.githubusercontent.com'

var federatedCredentialAudiences FederatedCredentialAudience[] = [
  'api://AzureADTokenExchange'
]

var federatedCredentialIssuer FederatedCredentialIssuer = 'https://token.actions.githubusercontent.com'

resource deployIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: deployIdentityName
  location: location
  tags: tags
}

resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: apiIdentityName
  location: location
  tags: tags
}

// No federated credential: the deploy identity starts the job, GitHub never uses this one.
resource migratorIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: migratorIdentityName
  location: location
  tags: tags
}

// The internet-facing apps run as identities of their own, so code running in one reaches only
// that app's secrets and none of the API's database, queues or other secrets.
resource webIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: webIdentityName
  location: location
  tags: tags
}

resource entraMailRouterIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: entraMailRouterIdentityName
  location: location
  tags: tags
}

// Graph rights are granted by a script, on an identity that holds nothing else.
resource graphIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: graphIdentityName
  location: location
  tags: tags
}

// Federating GitHub directly to a user-assigned identity rather than to an app registration: it
// needs no Application Administrator rights in the tenant, and it leaves no client secret to
// expire. The subject must match GitHub's OIDC claim exactly or the exchange fails with a generic
// authorisation error that says nothing about which half is wrong.
resource deployFederatedCredential 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2024-11-30' = {
  parent: deployIdentity
  name: 'github-${gitHubEnvironmentName}'
  properties: {
    issuer: federatedCredentialIssuer
    subject: 'repo:${gitHubOwnerRepo}:environment:${gitHubEnvironmentName}'
    audiences: federatedCredentialAudiences
  }
}

output deployIdentityResourceId string = deployIdentity.id
output deployIdentityPrincipalId string = deployIdentity.properties.principalId
output deployIdentityClientId string = deployIdentity.properties.clientId
output apiIdentityPrincipalId string = apiIdentity.properties.principalId
output apiIdentityClientId string = apiIdentity.properties.clientId
output webIdentityPrincipalId string = webIdentity.properties.principalId
output entraMailRouterIdentityPrincipalId string = entraMailRouterIdentity.properties.principalId
output migratorIdentityResourceId string = migratorIdentity.id
output migratorIdentityPrincipalId string = migratorIdentity.properties.principalId
output migratorIdentityClientId string = migratorIdentity.properties.clientId
