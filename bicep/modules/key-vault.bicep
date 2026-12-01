// The vault is declared here; its secret values are not. Nothing in this directory ever holds a
// secret value — the template wires the reference and a person sets the contents out of band.

@export()
@description('The secrets an app other than the API reads. Named once, so the grant on a secret and the reference to it cannot differ.')
var appSecretNames = {
  trustedProxy: 'TrustedProxy--Secret'
  onboardingProof: 'OnboardingProof--Secret'
  resendApiKey: 'Resend--ApiKey'
}

param name string
param location string
param tags object

param privateEndpointName string
param privateEndpointSubnetId string
param virtualNetworkId string

@description('Public IPv4 addresses or CIDR ranges allowed through the vault firewall — in practice the company VPN egress address, so developers reach the vault at all times rather than an allowlist being opened around each seeding session. Two service constraints, both from the Key Vault network-security documentation: the address must be PUBLIC, because RFC 1918 ranges (10.x, 172.16-31.x, 192.168.x) are rejected outright, so a VPN internal range does not belong here; and only IPv4 is supported. Empty by default, which yields the fully private configuration.')
param allowedIpAddresses string[] = []

@description('true only for prod. Not the thing that reserves the vault name — that is enableSoftDelete below, which is on unconditionally in all three environments, so EVERY environment leaves its name reserved for softDeleteRetentionInDays after a delete. What purge protection changes is whether the reservation can be lifted: without it, az keyvault purge releases the name straight away; with it, nothing can, and the name stays taken until the window expires. dev and staging keep the escape hatch because they are destroyed and rebuilt while the team learns Bicep — and they have to use it: the first rebuild under the same name fails until the soft-deleted vault is purged. README.md carries the command.')
param enablePurgeProtection bool

// The three network-control values below are declared as unions, and that is load-bearing rather
// than decorative. The resource contract types all three as open strings — no API version in the
// Bicep type index types them as enums, checked from 2022-07-01 to 2026-03-01-preview — so a
// misspelling is invisible to the compiler and deploys a vault whose firewall does not do what the
// template appears to say. Assigning through a union-typed variable restores the check: Bicep
// validates the literal against the declared set at compile time regardless of the underlying
// property's type, and a typo becomes BCP033.
//
// This is not a vault-specific hazard and not a vault-specific remedy. Every closed-set string
// property in this directory is declared the same way, in the module that uses it; the audit that
// found them is in README.md.
@description('Only the two values this module emits. The resource contract documents no enumeration at all for publicNetworkAccess, so unlike the two below this set is a self-imposed constraint rather than a transcription — adding SecuredByPerimeter for a network security perimeter means widening it deliberately.')
type PublicNetworkAccess = 'Disabled' | 'Enabled'

@description('The complete set the resource contract enumerates.')
type NetworkAclDefaultAction = 'Allow' | 'Deny'

@description('The complete set the resource contract enumerates. AzureServices is the service default.')
type NetworkAclBypass = 'AzureServices' | 'None'

@description('The complete set the resource contract enumerates: A is the only SKU family. Guarded anyway because the contract types it as an open string, while sku.name beside it is one of the few properties the type index does check.')
type VaultSkuFamily = 'A'

@description('The private-endpoint subresource for a key vault, from the Azure private-endpoint DNS table. Closed per resource type — a vault exposes only this one.')
type VaultSubresource = 'vault'

@description('Only the value this module emits. location is a generic open string on every resource type, so this is a self-imposed constraint rather than a transcription; global is what a private DNS zone requires.')
type PrivateDnsZoneLocation = 'global'

// Derived, not set independently: ipRules are consulted only while there is a public endpoint for
// them to apply to. The resource contract is explicit that disabling public access "will override
// the set firewall rules, meaning that even if the firewall rules are present we will not honor the
// rules" — so "Disabled plus an allowlist" is not a configuration that exists; the rules would be
// stored and silently ignored. An empty allowlist therefore closes the vault by construction,
// rather than leaving an open endpoint that happens to deny everyone.
//
// Both arms are type-checked, not just the first: misspelling either one alone was confirmed to
// fail the build with BCP033.
var publicNetworkAccess PublicNetworkAccess = empty(allowedIpAddresses) ? 'Disabled' : 'Enabled'

// Deny, so an address that is not listed is refused rather than merely unrouted.
var networkAclDefaultAction NetworkAclDefaultAction = 'Deny'

// Trusted Azure services keep their bypass even when public access is Disabled, and do not need the
// private endpoint to reach the vault.
var networkAclBypass NetworkAclBypass = 'AzureServices'

var skuFamily VaultSkuFamily = 'A'

var vaultSubresources VaultSubresource[] = [
  'vault'
]

var privateDnsZoneLocation PrivateDnsZoneLocation = 'global'

// Not derivable from environment(): the private-link zone is vaultcore.azure.net while
// environment().suffixes.keyvaultDns is vault.azure.net, and using the latter produces a zone that
// resolves nothing. Verified against the Azure private-endpoint DNS table on 2026-08-27.
var privateDnsZoneName = 'privatelink.vaultcore.azure.net'

resource keyVault 'Microsoft.KeyVault/vaults@2026-02-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    tenantId: subscription().tenantId
    sku: {
      family: skuFamily
      name: 'standard'
    }
    // RBAC rather than access policies. An access policy names object ids inside the vault's own
    // properties, which cannot express "this Entra group" without listing every member — the exact
    // per-person bookkeeping D93 exists to remove.
    enableRbacAuthorization: true
    // This, not enablePurgeProtection, is what holds the vault name after a delete, and it applies
    // to every environment. A destroyed dev vault therefore keeps its name for the 90 days below
    // unless it is purged, which is why a destroy-and-rebuild has a purge step in README.md.
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    // null, never false. Enabling this is irreversible, so ARM refuses to set it back to false on
    // a vault that already has it — and passing false would be the shape of that refused request.
    // null means "not enabled" and stays valid on every re-deployment.
    enablePurgeProtection: enablePurgeProtection ? true : null
    publicNetworkAccess: publicNetworkAccess
    networkAcls: {
      defaultAction: networkAclDefaultAction
      bypass: networkAclBypass
      ipRules: [
        for ipAddress in allowedIpAddresses: {
          value: ipAddress
        }
      ]
      virtualNetworkRules: []
    }
  }
}

resource privateDnsZone 'Microsoft.Network/privateDnsZones@2024-06-01' = {
  name: privateDnsZoneName
  location: privateDnsZoneLocation
  tags: tags
}

// Without this link the VNet never consults the zone, and the app resolves the vault's public name
// to a public address that the firewall then refuses. The failure looks like an auth error.
resource privateDnsZoneLink 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2024-06-01' = {
  parent: privateDnsZone
  name: 'link-to-vnet'
  location: privateDnsZoneLocation
  tags: tags
  properties: {
    virtualNetwork: {
      id: virtualNetworkId
    }
    registrationEnabled: false
  }
}

resource privateEndpoint 'Microsoft.Network/privateEndpoints@2025-07-01' = {
  name: privateEndpointName
  location: location
  tags: tags
  properties: {
    subnet: {
      id: privateEndpointSubnetId
    }
    privateLinkServiceConnections: [
      {
        name: 'vault'
        properties: {
          privateLinkServiceId: keyVault.id
          groupIds: vaultSubresources
        }
      }
    ]
  }
}

// Writes the A record for the vault into the zone. Doing it here rather than by hand is what keeps
// the record correct after the private endpoint is destroyed and re-created with a new address.
resource privateDnsZoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2025-07-01' = {
  parent: privateEndpoint
  name: 'default'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'vault'
        properties: {
          privateDnsZoneId: privateDnsZone.id
        }
      }
    ]
  }
}

output id string = keyVault.id
output name string = keyVault.name
output vaultUri string = keyVault.properties.vaultUri
