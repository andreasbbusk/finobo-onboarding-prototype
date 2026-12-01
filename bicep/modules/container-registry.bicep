// The one registry shared by all three environments. Not three, because promotion means staging
// and prod run the identical image referenced by the same digest, and three registries would make
// "the same tag" mean three different artifacts.

@description('Globally unique registry name. Alphanumeric only — the registry namespace does not accept hyphens, which is why this name breaks the hyphenated CAF pattern used everywhere else.')
param name string

param location string
param tags object

@description('The complete set the registries contract enumerates. Declared as a type rather than an @allowed decorator so that every closed set in this directory is written one way; measured on Bicep 0.46.1, the two are equivalent — both reject a bad literal with BCP036 and both compile to the same allowedValues in the ARM output, and neither catches a caller passing a computed string.')
type RegistrySku = 'Basic' | 'Standard' | 'Premium'

@description('Standard is the cheapest SKU with webhooks and geo-independent throughput. Premium is only needed for private endpoints and geo-replication, neither of which is used. Unlike Key Vault, sku.name here is an open string in the resource contract — confirmed by feeding it a bogus value and watching the build stay green — so this set is the only thing checking it.')
param sku RegistrySku = 'Standard'

@description('The complete set the registries contract enumerates.')
type PublicNetworkAccess = 'Disabled' | 'Enabled'

// Public: the GitHub-hosted runner pushes from the internet and the Container Apps environment
// pulls over its own egress. Restricting this needs Premium plus a runner inside the VNet, which is
// a later decision, not a silent one. Union-typed because the property is an open string in the
// resource contract.
var publicNetworkAccess PublicNetworkAccess = 'Enabled'

resource registry 'Microsoft.ContainerRegistry/registries@2025-11-01' = {
  name: name
  location: location
  tags: tags
  sku: {
    name: sku
  }
  properties: {
    // A shared username and password that no rotation story covers. Every identity that pushes or
    // pulls authenticates with an Entra token, so enabling this would only add a credential to leak.
    adminUserEnabled: false
    anonymousPullEnabled: false
    publicNetworkAccess: publicNetworkAccess
  }
}

output id string = registry.id
output loginServer string = registry.properties.loginServer

@description('The registry name, returned so a caller can reach it through this module rather than by re-stating the parameter it passed in.')
// Reading this output is what puts containerRegistry ahead of the role assignments in the deployment
// graph. modules/platform-role-assignments.bicep resolves the registry with `existing` by name, and
// an `existing` resource plus resourceId() produces no dependency edge at all: before this output
// was threaded through, the compiled ARM had platformRoleAssignments depending on the identities and
// the resource group and NOT on containerRegistry, so AcrPush and AcrPull could be attempted against
// a registry that did not exist yet. That fails a first deployment onto an empty subscription and
// succeeds on the re-run, which is the worst shape a defect can have.
output name string = registry.name
