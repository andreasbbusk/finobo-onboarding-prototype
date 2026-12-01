// An identity a GitHub Actions job signs in as through OIDC, trusting one subject. Who may get that
// subject, and what bounds the identity, is written at each call site.

param location string
param tags object
param name string
param credentialName string

@description('The full GitHub OIDC subject this identity trusts, such as repo:owner/repo:pull_request.')
param subject string

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: name
  location: location
  tags: tags
}

resource gitHubFederatedCredential 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2024-11-30' = {
  parent: identity
  name: credentialName
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: subject
    audiences: [
      'api://AzureADTokenExchange'
    ]
  }
}

output principalId string = identity.properties.principalId
output clientId string = identity.properties.clientId
