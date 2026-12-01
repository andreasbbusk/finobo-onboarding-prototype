// Entra authentication only. Never add administratorLogin: it cannot be changed once set, and
// disabling passwordAuth afterwards leaves the role in place.

param name string
param location string
param tags object

param databaseName string

param privateEndpointName string
param privateEndpointSubnetId string
param virtualNetworkId string

@description('Public IPv4 addresses allowed through the server firewall, one single-address rule each; in practice the company VPN egress address. Empty leaves the private endpoint as the only way in.')
param allowedIpAddresses string[] = []

param logAnalyticsWorkspaceId string

@description('Registered as an Entra administrator so the migrator owns the schema.')
param migratorIdentityPrincipalId string

param migratorIdentityName string

@description('The database\'s Entra administrator group (D93): Platform Developers in dev and staging, Platform Prod Database in prod (D198). People reach the database only through it.')
param humanAccessGroupObjectId string

@description('Display name of that group; the Postgres role name people sign in as.')
param humanAccessGroupName string

param skuName string

// Exported so main.bicep's per-environment maps are checked at compile time; a runtime index
// defers @minValue to what-if, which silently drops the module.
@export()
type ServerTier = 'Burstable' | 'GeneralPurpose' | 'MemoryOptimized'

param skuTier ServerTier

@export()
@description('Flexible Server storage steps in GiB.')
type StorageSizeGB = 32 | 64 | 128 | 256 | 512 | 1024 | 2048 | 4096 | 8192 | 16384 | 32768

param storageSizeGB StorageSizeGB

@export()
@description('7 for a rebuildable environment, 35 for one holding real data.')
type BackupRetentionDays = 7 | 14 | 35

param backupRetentionDays BackupRetentionDays

@export()
@description('No ZoneRedundant: West Europe does not support it.')
type HighAvailabilityMode = 'Disabled' | 'SameZone'

param highAvailabilityMode HighAvailabilityMode

// Pinned: an unstated major defaults to 18.
type ServerVersion = '17'

type ActiveDirectoryAuth = 'Disabled' | 'Enabled'

type PasswordAuth = 'Disabled' | 'Enabled'

type GeoRedundantBackup = 'Disabled' | 'Enabled'

type StorageAutoGrow = 'Disabled' | 'Enabled'

type PublicNetworkAccess = 'Disabled' | 'Enabled'

type AdministratorPrincipalType = 'Group' | 'ServicePrincipal' | 'User'

type PostgresSubresource = 'postgresqlServer'

type PrivateDnsZoneLocation = 'global'

type LogCategoryGroup = 'allLogs'

var serverVersion ServerVersion = '17'
var activeDirectoryAuth ActiveDirectoryAuth = 'Enabled'
var passwordAuth PasswordAuth = 'Disabled'
var geoRedundantBackup GeoRedundantBackup = 'Disabled'
var storageAutoGrow StorageAutoGrow = 'Disabled'
// Derived because the service does not enforce firewall rules while public access is Disabled,
// so an empty list closes the public endpoint by construction.
var publicNetworkAccess PublicNetworkAccess = empty(allowedIpAddresses) ? 'Disabled' : 'Enabled'
var servicePrincipal AdministratorPrincipalType = 'ServicePrincipal'
var group AdministratorPrincipalType = 'Group'
var privateDnsZoneLocation PrivateDnsZoneLocation = 'global'
var logCategoryGroup LogCategoryGroup = 'allLogs'

var postgresSubresources PostgresSubresource[] = [
  'postgresqlServer'
]

// environment() publishes no Postgres suffix.
#disable-next-line no-hardcoded-env-urls
var privateDnsZoneName = 'privatelink.postgres.database.azure.com'

resource server 'Microsoft.DBforPostgreSQL/flexibleServers@2025-08-01' = {
  name: name
  location: location
  tags: tags
  sku: {
    name: skuName
    tier: skuTier
  }
  properties: {
    version: serverVersion
    authConfig: {
      activeDirectoryAuth: activeDirectoryAuth
      passwordAuth: passwordAuth
      tenantId: subscription().tenantId
    }
    storage: {
      storageSizeGB: storageSizeGB
      autoGrow: storageAutoGrow
    }
    backup: {
      backupRetentionDays: backupRetentionDays
      geoRedundantBackup: geoRedundantBackup
    }
    highAvailability: {
      mode: highAvailabilityMode
    }
    network: {
      publicNetworkAccess: publicNetworkAccess
    }
  }
}

resource database 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2025-08-01' = {
  parent: server
  name: databaseName
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

resource migratorAdministrator 'Microsoft.DBforPostgreSQL/flexibleServers/administrators@2025-08-01' = {
  parent: server
  name: migratorIdentityPrincipalId
  properties: {
    principalType: servicePrincipal
    principalName: migratorIdentityName
    tenantId: subscription().tenantId
  }
}

// Serialised: ARM would otherwise write the same administrator list in parallel.
resource humanAdministrator 'Microsoft.DBforPostgreSQL/flexibleServers/administrators@2025-08-01' = {
  parent: server
  name: humanAccessGroupObjectId
  properties: {
    principalType: group
    principalName: humanAccessGroupName
    tenantId: subscription().tenantId
  }
  dependsOn: [
    migratorAdministrator
  ]
}

// Waits for the administrators because Flexible Server can refuse a child write with ServerBusy
// while another one is in progress.
resource firewallRules 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2025-08-01' = [
  for ipAddress in allowedIpAddresses: {
    parent: server
    name: 'allow-${replace(ipAddress, '.', '-')}'
    properties: {
      startIpAddress: ipAddress
      endIpAddress: ipAddress
    }
    dependsOn: [
      humanAdministrator
    ]
  }
]

#disable-next-line use-recent-api-versions
resource diagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'send-to-log-analytics'
  scope: server
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      {
        categoryGroup: logCategoryGroup
        enabled: true
      }
    ]
  }
}

resource privateDnsZone 'Microsoft.Network/privateDnsZones@2024-06-01' = {
  name: privateDnsZoneName
  location: privateDnsZoneLocation
  tags: tags
}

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
        name: 'postgres'
        properties: {
          privateLinkServiceId: server.id
          groupIds: postgresSubresources
        }
      }
    ]
  }
}

resource privateDnsZoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2025-07-01' = {
  parent: privateEndpoint
  name: 'default'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'postgres'
        properties: {
          privateDnsZoneId: privateDnsZone.id
        }
      }
    ]
  }
}

output id string = server.id
output name string = server.name
output fullyQualifiedDomainName string = server.properties.fullyQualifiedDomainName
output databaseName string = database.name
