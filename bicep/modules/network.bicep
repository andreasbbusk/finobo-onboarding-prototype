// Subnets are declared inline rather than as separate child resources. A separate
// Microsoft.Network/virtualNetworks/subnets resource is removed by the next deployment of its
// parent VNet unless every subnet is declared in both places, and that failure removes the subnet
// the Container Apps environment is sitting in.

param name string
param location string
param tags object

param addressPrefix string

param containerAppsSubnetName string

@description('Delegated to Microsoft.App/environments. A workload-profiles environment requires /27 or larger; /23 leaves room to scale without a second VNet.')
param containerAppsSubnetPrefix string

param privateEndpointSubnetName string
param privateEndpointSubnetPrefix string

@description('The complete set the virtualNetworks contract enumerates. Four values, not the two that would be guessed.')
type PrivateEndpointNetworkPolicies = 'Disabled' | 'Enabled' | 'NetworkSecurityGroupEnabled' | 'RouteTableEnabled'

@description('Only the value this module emits. The contract documents no enumeration for a delegation service name — any service name is syntactically legal — so this set is a self-imposed constraint rather than a transcription.')
type SubnetDelegationServiceName = 'Microsoft.App/environments'

// The delegation is what hands the Container Apps runtime control of this subnet. An environment
// cannot be created into an undelegated subnet, and a misspelling here is an open string as far as
// the resource contract is concerned.
var containerAppsDelegationServiceName SubnetDelegationServiceName = 'Microsoft.App/environments'

var privateEndpointNetworkPolicies PrivateEndpointNetworkPolicies = 'Disabled'

resource virtualNetwork 'Microsoft.Network/virtualNetworks@2025-07-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    addressSpace: {
      addressPrefixes: [
        addressPrefix
      ]
    }
    subnets: [
      {
        name: containerAppsSubnetName
        properties: {
          addressPrefix: containerAppsSubnetPrefix
          delegations: [
            {
              name: 'container-apps'
              properties: {
                serviceName: containerAppsDelegationServiceName
              }
            }
          ]
        }
      }
      {
        name: privateEndpointSubnetName
        properties: {
          addressPrefix: privateEndpointSubnetPrefix
          privateEndpointNetworkPolicies: privateEndpointNetworkPolicies
        }
      }
    ]
  }
}

// Addressed through the parent rather than by string concatenation so a renamed subnet is a
// compile error instead of a dangling resource id.
resource containerAppsSubnet 'Microsoft.Network/virtualNetworks/subnets@2025-07-01' existing = {
  parent: virtualNetwork
  name: containerAppsSubnetName
}

resource privateEndpointSubnet 'Microsoft.Network/virtualNetworks/subnets@2025-07-01' existing = {
  parent: virtualNetwork
  name: privateEndpointSubnetName
}

output virtualNetworkId string = virtualNetwork.id
output containerAppsSubnetId string = containerAppsSubnet.id
output privateEndpointSubnetId string = privateEndpointSubnet.id
