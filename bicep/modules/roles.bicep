// Built-in role definition GUIDs. Stable across tenants; principals are not.

@export()
@description('The complete set the roleAssignments contract enumerates. Declared whole rather than narrowed to Group and ServicePrincipal: D93 means a group object id today, but narrowing it would turn a legitimate future change into something that reads like a typo.')
type PrincipalType = 'Device' | 'ForeignGroup' | 'Group' | 'ServicePrincipal' | 'User'

@export()
@description('Built-in role definition GUIDs. Keyed by role name so an assignment reads as the role it grants.')
var builtInRoleIds = {
  // Pull only. Held by every identity an app or job runs as, so a revision can start.
  acrPull: '7f951dda-4ed3-4680-a7ca-43fe172d538d'
  // Push. Held by the deploy identity only, which is the half of D90's split that keeps a
  // workload able to read secrets from being able to replace the image it runs.
  acrPush: '8311e382-0749-4cb8-b61a-304f252e45ec'
  // The deploy identity's only Microsoft.ContainerRegistry/registries/read, which AcrPush lacks:
  // `az acr login --name` and `az acr repository show --name` look the registry up through ARM.
  // Its import action is unused since PLAT-1075 removed release-prod.
  containerRegistryDataImporterAndDataReader: '577a9874-89fd-4f24-9dbd-b5034d0ad23a'
  // Read secret values. The API's identity holds it on the whole vault, the web app's and the
  // mail router's on their own secrets only.
  keyVaultSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  // Write secret values. Granted to people, not to workloads: secret values are set out of band.
  keyVaultSecretsOfficer: 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7'
  // Create certificates and read their public half, which Secrets Officer does not cover.
  keyVaultCertificatesOfficer: 'a4417e6f-fecd-4de8-b567-7b0420556985'
  // Full resource management minus role assignments. Contributor's NotActions include
  // Microsoft.Authorization/*/Write, which is precisely why every role assignment in this
  // directory lives in platform.bicep and none in main.bicep.
  contributor: 'b24988ac-6180-42a0-ab88-20f7382dd24c'
  reader: 'acdd72a7-3385-48ef-bd42-f606fba81ae7'
  // Send to a Service Bus queue. Held by the API's identity, which enqueues, and by developers,
  // who re-send a dead letter.
  serviceBusDataSender: '69a216fc-b8fb-44d8-bc22-1f3c2cd27a39'
  // Receive, peek and settle, dead-letter queue included. Held by the API's consumer and by
  // developers.
  serviceBusDataReceiver: '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'
  // Grants userAssignedIdentities/*/assign/action. Without it a Contributor cannot attach an
  // identity that lives in another resource group to a container app.
  managedIdentityOperator: 'f1a07417-d97a-45cb-824c-7a7467783830'
}
