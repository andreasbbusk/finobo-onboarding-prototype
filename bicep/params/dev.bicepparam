using '../main.bicep'

import { humanAccessGroupObjectId as groupObjectId, humanAccessGroupName as groupName } from '../modules/human-access.bicep'
import { developerIpAddresses } from '../modules/allowed-ip-addresses.bicep'

param environmentName = 'dev'

param virtualNetworkAddressPrefix = '10.10.0.0/16'
param containerAppsSubnetPrefix = '10.10.0.0/23'
param privateEndpointSubnetPrefix = '10.10.2.0/24'

param keyVaultAllowedIpAddresses = developerIpAddresses
param postgresAllowedIpAddresses = developerIpAddresses

// Off: dev gets destroyed and rebuilt, and purge protection would reserve the vault name for 90 days.
param enablePurgeProtection = false

param humanAccessGroupObjectId = groupObjectId
param humanAccessGroupName = groupName
