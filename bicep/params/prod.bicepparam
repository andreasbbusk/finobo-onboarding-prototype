using '../main.bicep'

import { developerIpAddresses } from '../modules/allowed-ip-addresses.bicep'
import { prodDatabaseGroupName as groupName, prodDatabaseGroupObjectId as groupObjectId } from '../modules/human-access.bicep'

param environmentName = 'prod'

param virtualNetworkAddressPrefix = '10.30.0.0/16'
param containerAppsSubnetPrefix = '10.30.0.0/23'
param privateEndpointSubnetPrefix = '10.30.2.0/24'

param keyVaultAllowedIpAddresses = developerIpAddresses

// The VPN address only. Signing in takes an active PIM assignment on Platform Prod Database (D198).
param postgresAllowedIpAddresses = developerIpAddresses

// On, and irreversible. Nothing may purge this vault and re-create its secret URIs.
param enablePurgeProtection = true

param humanAccessGroupObjectId = groupObjectId
param humanAccessGroupName = groupName
