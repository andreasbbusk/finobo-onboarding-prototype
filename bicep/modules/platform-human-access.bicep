// The human access group's grant on the PLATFORM resource group. Deliberately not in
// modules/platform-role-assignments.bicep, even though that module targets the same resource group:
// that one is invoked once per environment, and a role assignment declared there derives the same
// name on every iteration, so three parallel deployments would race to write one assignment. This
// grant is not per-environment, so it is declared once, here.
//
// It lives on this side of the two-layer split for the same reason every other assignment does:
// Contributor's NotActions include Microsoft.Authorization/*/Write, so only the person running
// platform.bicep can create it — a deploy identity cannot.

import { builtInRoleIds, PrincipalType } from './roles.bicep'

@description('Object id of the Entra security group that carries human access (D93). A group, never an individual: granting and revoking a person is a membership change with no template edit.')
param humanAccessGroupObjectId string

// principalType is an open string in the resource contract, so it is assigned through a union-typed
// variable — see modules/roles.bicep for the declared set. Getting it wrong does not fail the
// template; it produces a grant whose principal type does not match the principal.
var group PrincipalType = 'Group'

// Reader, so the group can see the shared registry and the managed identities. Without this the
// group holds Reader on each ENVIRONMENT resource group and nothing at all on this one, so anyone
// but the subscription owner debugging a failed image pull cannot see that the registry exists —
// which reads as a missing resource rather than as a missing grant.
//
// Reader is the whole grant and the ceiling: it carries no write and no secret access, and there is
// no credential here for a reader to take, because the registry's admin user is disabled and both
// identities authenticate with Entra tokens. The role definition id is imported rather than written
// out, so no GUID in this file is one somebody recalled.
resource humansCanReadPlatformResources 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, humanAccessGroupObjectId, builtInRoleIds.reader)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', builtInRoleIds.reader)
    principalId: humanAccessGroupObjectId
    principalType: group
  }
}
