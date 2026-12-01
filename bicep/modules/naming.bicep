// Single source of truth for resource names, so `platform.bicep` and `main.bicep` cannot drift
// apart on what a given environment's resources are called.
//
// The convention is `<abbreviation>-<environment>-<workload>`: the environment sits immediately
// after the resource-type abbreviation so it is always in the same place and always easy to find.
// Abbreviations follow the Azure CAF resource-abbreviation list. bicep/naming-convention.md is the
// write-up, including every length limit.
//
// Four names carry a company token as well, because they are globally unique across all of Azure
// rather than unique within a resource group, and `platform` alone is not a name anyone else would
// leave untaken. The company goes last.

// Only the globally unique names use this. A file-scope var is readable from inside a func body
// and travels across an import as `_1.company`, both confirmed against the compiled ARM.
var company = 'finobo'

@export()
@description('The workload segment of every resource name. Defaulted from here so the two entry points cannot disagree about it.')
func defaultWorkload() string => 'platform'

@export()
@description('The three environments decided in D95. Constrained as a union so a typo in a parameter file is a compile error rather than a fourth environment.')
type EnvironmentName = 'dev' | 'staging' | 'prod'

@export()
@description('Names of the per-environment resources. Grouped into one type so a caller receives all of them or none, instead of re-deriving individual names.')
type EnvironmentResourceNames = {
  resourceGroup: string
  virtualNetwork: string
  containerAppsSubnet: string
  privateEndpointSubnet: string
  logAnalyticsWorkspace: string
  keyVault: string
  containerAppsEnvironment: string
  containerApp: string
  containerAppWeb: string
  containerAppEntraMailRouter: string
  entraMailRouterCertificate: string
  apiCertificate: string
  webCertificate: string
  keyVaultPrivateEndpoint: string
  postgresServer: string
  postgresDatabase: string
  postgresPrivateEndpoint: string
  migrationJob: string
  smokeJob: string
  serviceBusNamespace: string
  hubSpotUploadQueue: string
  hubSpotDeadLetterAlert: string
  hubSpotNotDrainingAlert: string
  meetingInvitationQueue: string
  meetingInvitationDeadLetterAlert: string
  meetingInvitationNotDrainingAlert: string
  apiCpuAlert: string
  apiMemoryAlert: string
  apiReplicaFailureAlert: string
  webReplicaFailureAlert: string
  entraMailRouterReplicaFailureAlert: string
  postgresDownAlert: string
  postgresStorageAlert: string
  postgresCpuAlert: string
  postgresCpuCreditsAlert: string
  alertActionGroup: string
  alertActionGroupShortName: string
  resolvedAlertsProcessingRule: string
  deployIdentity: string
  apiIdentity: string
  webIdentity: string
  entraMailRouterIdentity: string
  migratorIdentity: string
  graphIdentity: string
}

@export()
@description('Derives every per-environment name from the workload and the environment. Takes no region: see the note on the region in naming-convention.md — a second region would collide with the first, which is accepted while the platform is single-region.')
func environmentResourceNames(workload string, environmentName string) EnvironmentResourceNames => {
  resourceGroup: 'rg-${environmentName}-${workload}'
  virtualNetwork: 'vnet-${environmentName}-${workload}'
  // Subnet names are unique only within their VNet, and there is one VNet per environment, so
  // repeating the environment here would say nothing. They describe what the subnet is for instead.
  containerAppsSubnet: 'snet-container-apps'
  privateEndpointSubnet: 'snet-private-endpoints'
  logAnalyticsWorkspace: 'log-${environmentName}-${workload}'
  // The workload is ABBREVIATED here, and only here, because Key Vault's limit is 24 characters
  // against 64-128 for everything else. The arithmetic, so nobody tidies it back and finds out at
  // deploy time: 'kv-' + environment + '-' + workload + '-' + company is 19 + len(environment),
  // which is 22 for dev and 23 for prod but 26 for staging — two over. Truncating the workload to
  // four characters gives 15 + len(environment): 18, 22 and 19, and the longest still has two
  // characters spare. take() rather than a literal 'plat', so the name stays derived from workload.
  keyVault: 'kv-${environmentName}-${take(workload, 4)}-${company}'
  containerAppsEnvironment: 'cae-${environmentName}-${workload}'
  // Where a resource needs a further qualifier, it goes LAST, after the workload. Putting it before
  // the environment would push the environment out of the slot the convention exists to keep it in.
  containerApp: 'ca-${environmentName}-${workload}-api'
  containerAppWeb: 'ca-${environmentName}-${workload}-web'
  // Short because Entra's Application ID URI carries this host and must stay under 120 characters
  // (24 of the 32 a container app may have, in staging).
  containerAppEntraMailRouter: 'ca-${environmentName}-${workload}-mail'
  // Managed certificates inside the environment. CAF has no abbreviation for one.
  entraMailRouterCertificate: 'cert-${environmentName}-${workload}-mail'
  apiCertificate: 'cert-${environmentName}-${workload}-api'
  webCertificate: 'cert-${environmentName}-${workload}-web'
  keyVaultPrivateEndpoint: 'pep-${environmentName}-${workload}-kv'
  // Globally unique (it is the DNS label), and `psql-dev-platform` was already taken.
  postgresServer: 'psql-${environmentName}-${workload}-${company}'
  // Not an Azure resource; the server name already carries the environment.
  postgresDatabase: workload
  postgresPrivateEndpoint: 'pep-${environmentName}-${workload}-psql'
  migrationJob: 'caj-${environmentName}-${workload}-migrate'
  smokeJob: 'caj-${environmentName}-${workload}-smoke'
  // Globally unique (it is the DNS label under servicebus.windows.net).
  serviceBusNamespace: 'sbns-${environmentName}-${workload}-${company}'
  // Unique only inside its namespace, which already carries the environment, like a subnet.
  hubSpotUploadQueue: 'sbq-hubspot-upload'
  // CAF has no abbreviation for a metric or log search alert rule.
  hubSpotDeadLetterAlert: 'alert-${environmentName}-${workload}-hubspot-dead-letters'
  hubSpotNotDrainingAlert: 'alert-${environmentName}-${workload}-hubspot-not-draining'
  meetingInvitationQueue: 'sbq-meeting-invitations'
  meetingInvitationDeadLetterAlert: 'alert-${environmentName}-${workload}-invitation-dead-letters'
  meetingInvitationNotDrainingAlert: 'alert-${environmentName}-${workload}-invitation-not-draining'
  apiCpuAlert: 'alert-${environmentName}-${workload}-api-cpu-high'
  apiMemoryAlert: 'alert-${environmentName}-${workload}-api-memory-high'
  apiReplicaFailureAlert: 'alert-${environmentName}-${workload}-api-replica-failures'
  webReplicaFailureAlert: 'alert-${environmentName}-${workload}-web-replica-failures'
  entraMailRouterReplicaFailureAlert: 'alert-${environmentName}-${workload}-mail-replica-failures'
  postgresDownAlert: 'alert-${environmentName}-${workload}-postgres-down'
  postgresStorageAlert: 'alert-${environmentName}-${workload}-postgres-storage-high'
  postgresCpuAlert: 'alert-${environmentName}-${workload}-postgres-cpu-high'
  postgresCpuCreditsAlert: 'alert-${environmentName}-${workload}-postgres-cpu-credits-low'
  alertActionGroup: 'ag-${environmentName}-${workload}'
  // Not a resource name: the contract caps it at 12, which `plat-staging` fills exactly.
  alertActionGroupShortName: '${take(workload, 4)}-${environmentName}'
  resolvedAlertsProcessingRule: 'apr-${environmentName}-${workload}-mute-resolved'
  deployIdentity: 'id-${environmentName}-${workload}-deploy'
  apiIdentity: 'id-${environmentName}-${workload}-api'
  webIdentity: 'id-${environmentName}-${workload}-web'
  entraMailRouterIdentity: 'id-${environmentName}-${workload}-mail'
  migratorIdentity: 'id-${environmentName}-${workload}-migrator'
  graphIdentity: 'id-${environmentName}-${workload}-graph'
}

@export()
@description('A pull request number, as a preview takes it. 99999 is where the job name reaches its 32-character limit.')
@minValue(1)
@maxValue(99999)
type PullRequestNumber = int

@export()
@description('Names of the resources a pull request preview adds to dev. Everything else a preview uses is dev\'s own.')
type PreviewResourceNames = {
  containerApp: string
  containerAppWeb: string
  migrationJob: string
  postgresDatabase: string
  hubSpotUploadQueue: string
  meetingInvitationQueue: string
}

@export()
@description('Previews live in dev only, so `dev` is written here rather than taken, and the qualifier `pr<N>` goes last. naming-convention.md has the lengths.')
func previewResourceNames(workload string, pullRequestNumber PullRequestNumber) PreviewResourceNames => {
  // No hyphen inside pr<N>: with one, the job name is 33 characters at five digits.
  containerApp: 'ca-dev-${workload}-pr${pullRequestNumber}-api'
  containerAppWeb: 'ca-dev-${workload}-pr${pullRequestNumber}-web'
  migrationJob: 'caj-dev-${workload}-pr${pullRequestNumber}-migrate'
  // An underscore, so the SQL that names it needs no quoting.
  postgresDatabase: '${workload}_pr${pullRequestNumber}'
  // In dev's namespace, so the qualifier alone tells it from dev's queue.
  hubSpotUploadQueue: 'sbq-hubspot-upload-pr${pullRequestNumber}'
  meetingInvitationQueue: 'sbq-meeting-invitations-pr${pullRequestNumber}'
}

@export()
func containerAppUrl(appName string, defaultDomain string) string => 'https://${appName}.${defaultDomain}'

@export()
@description('Another app in the same environment, reached by name. Plain http because the environment\'s peer-to-peer encryption covers the hop.')
func containerAppByNameUrl(appName string) string => 'http://${appName}'

@export()
@description('Derived, not read: an `existing` lookup fails in environments that have no server yet.')
func postgresServerFqdn(serverName string) string => '${serverName}.postgres.database.azure.com'

@export()
@description('Derived, not read: an `existing` lookup fails in environments that have no namespace yet.')
func serviceBusNamespaceFqdn(namespaceName string) string => '${namespaceName}.servicebus.windows.net'

@export()
@description('The resource group holding everything shared across environments: the single registry and the managed identities. `shared` stands in the environment slot, so the three-segment shape has no exception.')
func platformResourceGroupName(workload string) string => 'rg-shared-${workload}'

@export()
@description('The one identity pull requests run Azure what-if as, for all three environments. Shared, so `shared` stands in the environment slot.')
func whatIfIdentityName(workload string) string => 'id-shared-${workload}-whatif'

@export()
@description('The one identity that writes the redirect URIs of dev\'s staff registration, for dev\'s previews. Dev only, so it has no staging or prod twin.')
func redirectsIdentityName(workload string) string => 'id-dev-${workload}-redirects'

@export()
@description('The one registry all three environments share. Two departures from the convention, both forced by Azure: the registry namespace rejects hyphens, and the name is globally unique so it carries the company token. It takes no environment because there is one registry, not three.')
func containerRegistryName(workload string) string => 'cr${workload}${company}'
