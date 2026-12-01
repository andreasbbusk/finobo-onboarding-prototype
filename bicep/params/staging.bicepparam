using '../main.bicep'

import { humanAccessGroupObjectId as groupObjectId, humanAccessGroupName as groupName } from '../modules/human-access.bicep'
import { developerIpAddresses } from '../modules/allowed-ip-addresses.bicep'

param environmentName = 'staging'

param virtualNetworkAddressPrefix = '10.20.0.0/16'
param containerAppsSubnetPrefix = '10.20.0.0/23'
param privateEndpointSubnetPrefix = '10.20.2.0/24'

param keyVaultAllowedIpAddresses = developerIpAddresses
param postgresAllowedIpAddresses = developerIpAddresses

// Off, for the same reason as dev.
param enablePurgeProtection = false

param humanAccessGroupObjectId = groupObjectId
param humanAccessGroupName = groupName
