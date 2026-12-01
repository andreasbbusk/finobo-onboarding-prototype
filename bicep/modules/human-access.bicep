// The human-access Entra group (D93), declared once so Azure RBAC and the dev and staging
// database administrator cannot drift onto different groups. Prod's database uses the second
// group below (D198): a standing member of Platform Developers must not be a prod administrator.

@export()
@description('Object id of the human-access Entra group. An identifier, not a credential.')
var humanAccessGroupObjectId = 'dd6bdd11-7437-4e39-825e-d6272ac970b6'

// Must match the directory: Postgres uses it as the role name people sign in as.
@export()
@description('Display name of the same group, used as the Postgres administrator role name.')
var humanAccessGroupName = 'Platform Developers'

// Prod's database administrator (D198). Deliberately not Platform Developers: that membership
// is standing, so once prod's firewall admits the VPN every member would be a prod administrator
// whenever they connect. This group has no standing members. Platform Developers is an eligible
// member in PIM, and a developer activates that membership for themselves, for a limited time.
// The object id is the directory group's. Incremental mode does not remove the previous
// administrator, so a change of group needs the old one deleted by hand, before the deploy
// (bicep/README.md).
@export()
@description('Object id of the prod database Entra group. An identifier, not a credential.')
var prodDatabaseGroupObjectId = '3745cbe9-c5bb-4fd8-9b96-7455ae86df2a'

@export()
@description('Display name of that group; the Postgres role name people sign in as on prod.')
var prodDatabaseGroupName = 'Platform Prod Database'
