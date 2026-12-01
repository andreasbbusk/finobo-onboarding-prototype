# bicep/

Every Azure resource for the whole platform — the API, the web app and the database. At the repo
root because it belongs to none of the three things it deploys (D91). The diagram below is the
topology: which template creates what, and who runs it. What to call a new resource is in
[naming-convention.md](naming-convention.md), with every Azure length limit.

**Two kinds of entry point, and the split is the point.** `platform.bicep` and `main.bicep` are
infrastructure: they are run by hand, they name no container image, and they can be run at any
time without touching what is running. `api.bicep`, `web.bicep`, `migrate.bicep`,
`entra-mail-router.bicep` and `smoke.bicep` name an image each, and a release pipeline is the only thing
that deploys them.

That boundary is drawn around a **resource**, not a property, and it has to be. A `containerApps`
resource cannot exist without `template.containers[].image`, and ARM has no way to declare a
resource while leaving one property unmanaged — there is no equivalent of Terraform's
`ignore_changes`, so a template always asserts the whole resource. While `main.bicep` declared the
app, every infrastructure deployment re-asserted an image tag, which is how running it after a
release put the previous image back. D90 saw that failure from the pipeline's side and concluded
"one mechanism owns both"; the same reasoning, followed further, gives one **owner per resource**
instead.

```mermaid
flowchart LR
    PPARAM["params/platform.bicepparam"] --> PLATFORM["platform.bicep<br/>subscription scope<br/>run once, by a person"]
    EPARAM["params/dev · staging · prod<br/>.bicepparam"] --> MAIN["main.bicep<br/>resource group scope<br/>run by hand, per environment"]
    RELEASE["environmentName + image tag<br/>from the release pipeline"] --> API["api.bicep<br/>resource group scope<br/>run by the release"]
    RELEASE --> MIGRATE
    RELEASE --> WEB["web.bicep<br/>resource group scope<br/>run by the release, after api.bicep"]
    RELEASE --> ENTRAMAILROUTER["entra-mail-router.bicep<br/>resource group scope<br/>run by release-staging, never a preview"]
    PREVIEW["pull request number, ownDatabase, ownApi<br/>from preview-deploy.yml, dev only"] --> MIGRATE & API & WEB
    PLATFORM --> RGS["4 resource groups<br/>shared + 3 environments"]
    PLATFORM --> CR["container-registry<br/>one registry, shared"]
    PLATFORM --> MI["managed-identities<br/>deploy, api, web, mail router,<br/>migrator and graph, OIDC credential<br/>+ one shared what-if identity"]
    PLATFORM --> RA["platform-role-assignments<br/>environment-role-assignments<br/>platform-human-access"]
    MAIN --> LAW["log-analytics"]
    MAIN --> NET["network<br/>VNet, 2 subnets"]
    MAIN --> KV["key-vault<br/>vault, private endpoint, DNS"]
    MAIN --> CAE["container-apps-environment"]
    MAIN --> PG["postgres<br/>flexible server, private endpoint, DNS"]
    MAIN --> SB["service-bus<br/>namespace, upload and invitation queues"]
    MAIN --> METRICALERTS["single-resource-metric-alerts<br/>Postgres down, storage, CPU and CPU credit alerts,<br/>queue dead-letter and not-draining alerts,<br/>API CPU and memory alerts"]
    SB --> METRICALERTS
    MAIN --> REPLICAFAILURES["replica-failure-alerts<br/>one replica failure alert per app"]
    MAIN --> AG["alert-action-group<br/>emails Platform Alerts in prod,<br/>Platform Alerts Tests in staging"]
    MIGRATE["migrate.bicep<br/>resource group scope<br/>run by the release, before the API"] --> JOB["migration-job<br/>Container Apps job"]
    RELEASE --> SMOKE["smoke.bicep<br/>resource group scope<br/>run by release-staging, after staging's release"] --> SMOKEJOB["smoke-job<br/>Container Apps job, staging only"]
    MIGRATE -. "preview only" .-> PDB[("preview database<br/>platform_prN on dev's server")]
    API --> CA["container-app"]
    API --> METRICALERTS
    API -. "preview only" .-> PQ[("preview queues<br/>sbq-hubspot-upload-prN and<br/>sbq-meeting-invitations-prN<br/>in dev's namespace")]
    ENTRAMAILROUTER --> CA
    WEB --> WCA["web-container-app"]
    NAMING["modules/naming.bicep<br/>modules/roles.bicep"] -.-> PLATFORM & MAIN & API & MIGRATE & WEB & ENTRAMAILROUTER
    TENANTS["modules/entra-customers.bicep"] -.-> API & ENTRAMAILROUTER
```

`platform.bicep` makes every role assignment, because a Contributor cannot create one — so a person
with Owner rights runs it, once. `main.bicep` then provisions one environment as that environment's
deploy identity, from the Actions tab. `api.bicep` resolves everything it needs by name rather than
being handed it, so a release names an environment and a tag and can get nothing else wrong. Dotted
arrows are `import`s, not deployments, apart from the two marked preview only. Given a pull request
number, the three release templates deploy that pull request's preview into dev beside dev's own
apps: see [preview databases](#preview-databases) below and
[preview deployments](../docs/build-infra.md#preview-deployments) for the workflows.

## Three choices behind the layout

- **Bicep, not Terraform.** The platform is on one cloud, so a multi-cloud tool buys nothing.
  Bicep keeps no state file to host or lock — Azure Resource Manager is the state — and it is the
  toolchain Azure's own documentation and error messages assume.
- **One registry for three environments** (D95). Promotion means staging and prod run the
  identical image by digest: prod runs what staging ran and never rebuilds. Three registries
  would make "the same tag" three different artifacts.
- **Staging keeps a warm replica; dev scales to zero.** `minReplicas` in `api.bicep` and
  `web.bicep` is 1 for staging and prod and 0 for dev. A staging that cold-starts measures
  something prod never does; dev pays for nothing while idle. A preview scales between 0 and 1.
  The API runs one replica, because its OTP counters live in process memory. A deploy or platform
  maintenance runs two for a moment.
  The Entra mail router keeps exactly one replica everywhere, at 0.25 vCPU and 0.5 GiB: Entra waits
  at most two seconds for it, which a cold start can miss, and its per-recipient send cap lives in
  process memory.

## Seven things Bicep does differently

1. **`.bicep` is source; ARM JSON is the build output** — that JSON is all Azure ever receives.
   `az bicep build --file main.bicep --stdout` prints it. None of it is committed here.
2. **`targetScope` decides what a file may create.** `platform.bicep` is `'subscription'` scope
   because a resource group cannot be created from inside one; `main.bicep` runs inside an existing one.
3. **A `module` is one file calling another, and each call is its own named deployment.** In
   `main.bicep`, `module keyVault 'modules/key-vault.bicep'` with `name: 'key-vault'` appears in
   the portal as a deployment of that name, succeeding or failing on its own.
4. **`.bicepparam` files are the only place the environments differ.** All three run the same
   `main.bicep`; dev sets `enablePurgeProtection = false`, prod `true`. `api.bicep` has no parameter
   files at all — it takes an environment name and a tag on the command line and derives the rest,
   including the replica floor.
5. **Order comes from references, not declarations.** This surprises everyone. The only reason the
   VNet precedes Key Vault is `privateEndpointSubnetId: network.outputs.privateEndpointSubnetId` in
   `main.bicep`. There is no `dependsOn` here; needing one means a reference is missing. The trap is
   that resolving a resource by name — `existing` plus `resourceId()` — reads like a reference and
   creates no edge at all, so the compiled graph is the only place to check one. It is what
   `platform.bicep` passing `containerRegistry.outputs.name` rather than the parameter of the same
   value is for: `az bicep build --file platform.bicep --stdout` shows `containerRegistry` in
   `platformRoleAssignments`'s `dependsOn`, and without the output it was absent.
6. **Re-running with the same parameters changes nothing.** Which is why the tag being a parameter
   matters: were the pipeline to move it alone, the next infra deploy would put the old one back.
7. **Most string properties are unchecked, so every closed-set one is union-typed.** The
   properties probed with a deliberately wrong value all took it — `Deny`, `UserAssigned`, `Group`,
   `Microsoft.App/environments` and Container Registry's own `sku.name` among them — so without the
   union a typo deploys a resource that does not do what the template says. Two unions guard no ARM
   property: `EnvironmentName` constrains a parameter and the name segments built from it, and
   `AspNetCoreEnvironment` constrains a module parameter whose value ends up in a free-form
   environment variable. The control is Key Vault's `sku.name`, which needs no union: it is the one
   closed-set property the Bicep type index does check, rejecting `standardd` with `BCP088`. Each
   set is therefore assigned through a `type X = 'a' | 'b'`
   variable or parameter, which Bicep *does* check — `BCP033` for a variable, `BCP036` for a module
   parameter. Both catch a wrong literal and neither catches a caller passing a computed string, so
   the sets guard what is written here, not what a future caller computes. Sets are transcribed from
   the resource contract; where it documents none, the description says so.

## Who can reach the apps

The web app and the API are closed to everyone but the company VPN in every environment (PLAT-497,
D184), with one exception: prod's web app is public, so the internal test before launch and the
launch itself run on `app.finobo.dk` without the VPN (D197). Prod's API stays behind the allowlist
(D191). `modules/allowed-ip-addresses.bicep` holds three lists, and each
can hold many addresses:

| List | Holds | Reaches |
| --- | --- | --- |
| `developerIpAddresses` | the developers' VPN address, `9.205.161.246` for now | the web app, the API and Key Vault everywhere, and Postgres in every environment. Prod's database also requires an active PIM assignment (D198) |
| `testerIpAddresses` | other divisions' VPN addresses, for internal testing; empty for now | the web app only |
| `digicertValidationIpAddresses` | DigiCert's 12 domain-validation addresses, as of 2026-10-13 | an app with a [custom hostname](#custom-hostnames): the staging and prod web app and API |

The web and API Container Apps get an ingress allowlist (`ipSecurityRestrictions`, Allow rules).
Any other caller gets 403 `RBAC: Access Denied`. PR previews live in dev and get the same rules.
The web app allows both lists, except in prod, where it has no rules at all. The API allows `developerIpAddresses` only, so a tester can open the
web app but not call the API directly. Bruno against any environment's API needs the VPN too.

Both apps take their rules from one guard, `ingressIpAddressRanges`. An empty list fails the
deploy, because zero rules would admit every caller. The guard also adds DigiCert's addresses for
an app with a custom hostname. That list is not exported, so the guard is the only way in.

The Entra mail router has no allowlist in any environment, on purpose, so `entra-mail-router.bicep`
passes an empty list instead of calling the guard. Entra's callout service calls it from the
internet, and the router checks Entra's token on every call.

**The web server calls the API by app name.** `API_URL` is `http://<api app name>`, built by
`containerAppByNameUrl` in `modules/naming.bicep`: `http://ca-dev-platform-api` on dev,
`http://ca-dev-platform-pr<N>-api` for a preview. This holds in every environment, prod included.
Microsoft documents that with peer-to-peer encryption on, "calls made from app A to app B using
app B's app name are sent directly to app B and are TLS encrypted"
([source](https://learn.microsoft.com/en-us/azure/container-apps/ingress-environment-configuration)).
The environment has it on (`peerTrafficConfiguration.encryption.enabled` in
`modules/container-apps-environment.bicep`). Microsoft warns that it "may increase response latency
and reduce maximum throughput in high-load scenarios". That module is deployed by
`deploy-infrastructure.yml`, which a release runs when `main.bicep` or a file it reads has changed.

Measured on dev on 2026-10-13:

- From inside the web container, the API's public FQDN resolved to the environment's public
  address, `50.85.157.151`. A GET to `/health` there returned 403. The call leaves through the
  environment's outbound address, so the allowlist refuses it.
- With only the VPN `/32` in the API's allowlist, the web app's calls to `http://ca-dev-platform-api`
  reach it. By-name calls pass the IP rules without any rule for them.
- With peer-to-peer encryption switched on by `deploy-infrastructure`, sign-up and login through
  the web app still work.

The consequence is that the API's allowlist does not hold back other apps in the same environment.
Today every app there is ours. [The smoke job](#the-smoke-job) relies on the same: it calls both apps
by name, and Microsoft documents that jobs share the environment's networking with its apps
([source](https://learn.microsoft.com/en-us/azure/container-apps/jobs)).

Five options were rejected:

- **Allowing the environment's subnet.** It never matched the web server's calls. This shipped
  first and was found wrong on dev.
- **Allowing the environment's outbound IP.** Microsoft says outbound IPs "might change over time"
  ([source](https://learn.microsoft.com/en-us/azure/container-apps/networking)).
- **A NAT gateway with a fixed outbound IP.** It costs extra per environment and is not needed once
  the call goes by name.
- **An internal environment with a VPN gateway into the VNet.** It needs the environments
  recreated, because `internal` cannot be changed, and the gateway costs money every month.
- **Internal-only ingress on the API.** Bruno would lose the dev and staging API, even on the
  VPN.

**Troubleshooting:** a request refused by the IP rules (403 `RBAC: Access Denied`) leaves no row in
`ContainerAppHTTPLogs`. A by-name call does show up there, with an empty `XForwardedFor`. So a
missing row does not mean the request never arrived.

**To add a division's address:** append it to `testerIpAddresses`, one entry per address. The
allowlist has to hold several addresses because other divisions will get VPN access later; for now
it holds only the developer address. Every merge to staging whose CI passes releases it to staging, dev and prod with
`release-staging.yml`, unless only docs changed since prod's release ([a docs-only merge](../docs/build-infra.md#continuous-deployment)). A change to `developerIpAddresses` also reaches the Key Vault and
Postgres firewalls through `deploy-infrastructure.yml` (`main.bicep`), which the same releases run
first because the change is under `bicep/`.

**Where the VPN address comes from is unverified.** RIPE lists `9.205.161.246` inside
`9.205.128.0/17`, network name `cloud`, maintained by `MICROSOFT-MAINT`: a Microsoft cloud
address, not an ISP's. Whether Finobo alone egresses from it or shares it from a hosted VPN's
pool is not known. If it is shared, everyone behind it passes the web and API allowlists, and
nothing else stands in front of those apps. Key Vault and Postgres still require the Entra
sign-in. If the VPN egresses from more than one address, connections fail from some sessions
only. Add the missing address to the right list.

**The web and API releases do not curl `/health`**, because GitHub runners are not on the VPN
(D191). Check `/health` by hand on the VPN, in every environment. The revision-state check, which
goes through Azure Resource Manager, runs everywhere. The Entra mail router's release still curls
its own `/health`, since the router is open.

## The database

`modules/postgres.bicep` — one Flexible Server per environment, with a private endpoint in
`snet-private-endpoints` and `privatelink.postgres.database.azure.com` linked to the VNet. Dev's,
staging's and prod's servers are deployed.

**The API and the migrations job always connect through the private endpoint.** Every environment
also accepts developers from the company VPN on a public endpoint (PLAT-456, D198 for prod):
`postgresAllowedIpAddresses` is `developerIpAddresses` from
`modules/allowed-ip-addresses.bicep` ([above](#who-can-reach-the-apps)), the module writes
one firewall rule per address, and a non-empty list is what switches `publicNetworkAccess` to
`Enabled`. The firewall rule only lets a connection attempt through. On dev and staging, signing
in takes an Entra token for a member of `Platform Developers`. On prod the token has to belong
to someone with an **active** PIM assignment on `Platform Prod Database`; eligible is not enough,
and the assignment ends on its own. How to connect is in
[database access](../docs/setup/database-access.md).

Switching public access on is an in-place update of the existing server, and it is possible only
because these servers were created in the "public access" networking mode, which is also the mode
a private endpoint requires. On a server created with VNet integration the service ignores the
change without an error, so read it back after a deployment:
`az postgres flexible-server show --resource-group rg-<env>-platform --name psql-<env>-platform-finobo --query network.publicNetworkAccess`.

**Removing an address from the list does not revoke it.** `deploy-infrastructure.yml` runs
`az deployment group create` in its default incremental mode, which leaves in place a resource
the template no longer declares. A dropped address therefore keeps its firewall rule, and while
the list still holds another address the server stays public and keeps enforcing the stale rule.
Delete it by hand:
`az postgres flexible-server firewall-rule delete --resource-group rg-<env>-platform --server-name psql-<env>-platform-finobo --name allow-<ip-with-dashes> --yes`.
Emptying the list is safe without that step: public access goes to `Disabled`, and the service
does not enforce firewall rules while it is.

The module writes single-address rules, start equal to end, so each address in the list needs
to be one address, not a range. Where the VPN address comes from, and what happens if it is
shared, is under [Who can reach the apps](#who-can-reach-the-apps).

**There is no administrator login and no password.** `authConfig` is
`activeDirectoryAuth: 'Enabled'` with `passwordAuth: 'Disabled'`, and `administratorLogin` is
absent from the template rather than empty. Two consequences follow:

- **`az postgres flexible-server create` cannot create these servers.** Azure CLI 2.89.1 injects a
  generated `administratorLogin` even when `--password-auth Disabled` is passed with a full admin
  triple, and the resource provider then demands a password. Only ARM works, which is why no
  workflow here ever creates a server with the CLI.
- **On an Entra-only server, no role can be granted `BYPASSRLS`.** The only role that could grant
  it is a password administrator login: an Entra administrator holds `rolbypassrls = f` and is
  refused both `CREATE ROLE … BYPASSRLS` and `ALTER ROLE … BYPASSRLS`; only a password
  administrator holds `t`. A password
  admin could bootstrap the attribute, but it would stay for the server's life:
  `administratorLogin` cannot be changed once set, and disabling password auth afterwards leaves
  the role in place (`modules/postgres.bicep`). The rule that no database password exists
  anywhere excludes it.

  So the hardened role model uses one permissive `using (true)` policy per `platform` table for
  both `finobo_definer` and `service_role`. That is **not** the same guarantee as the attribute:
  `BYPASSRLS` is per **role** and applies to every table automatically, whereas a policy is per
  **table**, so a table added without one silently returns zero rows to a definer function rather
  than raising. The runner's post-migration invariant and `SchemaInvariantTests` exist to assert
  the policy is present on every table, and they are what makes the substitution safe.

  Decision D124. The SQL is the migration runner's, not this directory's.

Access is two Entra administrators and nothing else: the migrator identity, and one group
(D93 — humans reach the database through a group, never as named principals). On dev and staging
that group is `Platform Developers`. On prod it is `Platform Prod Database`. `Platform Developers`
is an eligible member of that group, so a developer activates the membership for themselves and
is not a member the rest of the time (D198). The two
`administrators` children are serialised with `dependsOn` because both write the same server's
administrator list. Incremental mode leaves an administrator the template no longer names, so
the old one has to be deleted by hand, and **before** the deploy that opens prod's firewall:
otherwise every member of `Platform Developers` on the VPN is a prod administrator until someone
remembers. With the firewall still closed nothing loses access it uses:
`az postgres flexible-server microsoft-entra-admin delete --resource-group rg-prod-platform --server-name psql-prod-platform-finobo --object-id dd6bdd11-7437-4e39-825e-d6272ac970b6 --yes`.

`what-if` cannot analyse the migrator administrator. Its ARM **name** must be the identity's
object id, which is a `reference()` resolved at deploy time, so what-if reports
`Unsupported: … cannot be calculated until the deployment is under way` for that one child on
every run. That is inherent to the resource contract, not a defect to fix.

### Per-environment database values

Typed maps in `main.bicep`, the way `api.bicep` carries the replica floor, rather than parameter
files — so all three environments are stated in one place and a misspelling is a compile error.

| | dev | staging | prod |
| --- | --- | --- | --- |
| `skuName` | `Standard_B1ms` | `Standard_B1ms` | `Standard_D2ds_v5` |
| `skuTier` | Burstable | Burstable | GeneralPurpose |
| `storageSizeGB` | 32 | 32 | 128 |
| `backupRetentionDays` | 7 | 7 | 35 |
| `highAvailabilityMode` | Disabled | Disabled | Disabled |

32 GiB is the service minimum and lands on storage tier P4 at 120 IOPS. **Prod's compute and
storage are placeholders** until prod's monthly cost is decided.

`highAvailabilityMode` is typed `'Disabled' | 'SameZone'`, and `ZoneRedundant` is deliberately
absent from the set: `az postgres flexible-server list-skus -l westeurope` reports
`zoneRedundantHaSupported: Disabled` for this subscription, so West Europe does not offer it.
Prod's recovery requirement is still an open decision; `SameZone` is the only upgrade available
without changing region.

`azure.extensions` is deliberately not set. The schema uses no extension — `gen_random_uuid()` is
core — and a new server ships with the allow-list empty.

### Preview databases

A preview API uses dev's `platform` database. Only a pull request whose schema differs from
staging's gets a database of its own on dev's server, `platform_pr<N>` (D195). `migrate.bicep`
declares it as a `databases` child with the charset and collation `postgres.bicep` gives
`platform`, and `api.bicep` connects to it when `ownDatabase` is true. It is kept between pushes.
When the schema changed since its last migration, `preview-deploy.yml` deletes the preview API,
then the database, and `migrate.bicep` creates it again before the preview's job migrates it. The
API goes first so that no pool of its holds a session on the database when the database is deleted.
How that delete treats a session someone else holds open has not been measured.

No deployment here runs in Complete mode, so neither `main.bicep` nor a release removes a preview's
database; only `preview-cleanup.yml` does. Roles are server-wide in Postgres, so a preview's
migration runs the bootstrap and grants against the same roles dev's `platform` database uses, and
a pull request that changes the role scripts changes them for the whole server. That is accepted
(D180).

Preview APIs share dev's connection budget, which is why a fifth preview with an API of its own is
the last:
[the data layer](../docs/api/reference/data-layer.md#where-the-pool-ceiling-comes-from) has the
arithmetic.

## The migrations job

`migrate.bicep` deploys one manual-trigger Container Apps job per environment, plus one per preview,
and `deploy-migrations.yml` starts it and waits. It runs **before** the API in every release path: a
revision must never start against a schema that has not been migrated.

The job resource is not ours: `migrate.bicep` calls
[`br/public:avm/res/app/job`](https://github.com/Azure/bicep-registry-modules/tree/main/avm/res/app/job),
the Azure Verified Module, at version **0.7.2** (D164). It is the only registry module in this
directory, and the one place the repository's pin-by-digest-or-commit-SHA rule does not hold —
container images are pinned by manifest digest and GitHub Actions by commit SHA, but AVM publishes
**tags only**, so `0.7.2` is the whole of the pin and it names something that could in principle be
re-pushed. The module is also **pre-1.0**, where semver promises nothing across a minor bump, so
read the module's changelog before moving the number rather than treating `0.8.0` as a safe upgrade.
The compiler restores it: `az bicep build` fetches it from `mcr.microsoft.com` into `~/.bicep/br/`
on first use, which makes the first build on a clean machine — a fresh devcontainer, a CI runner
with a cold cache — need network where every other template here needs none. Restoring 0.7.2 took
2.3 s from an empty cache, and once restored the build is offline again. It declares
`Microsoft.App/jobs@2026-01-01`, the API version the environment and the container apps here
use.

`replicaRetryLimit` is **0** on purpose. A migration that failed part-way leaves the database in a
state the same run would meet differently, so a retry hides the first failure rather than
repairing it. `replicaTimeout` is 900 s — a ceiling, not an estimate: a replay of every schema
script has never been timed against Azure Postgres. It is there so a migration blocked on a
lock fails the release instead of hanging it, and it should be tightened once a real replay has
been measured.

The runner reads four environment variables and one argument, all set by the container definition
`migrate.bicep` hands the module:

| Variable | Value |
| --- | --- |
| `Migrator__Host` | `psql-<env>-platform-finobo.postgres.database.azure.com`, derived from the server name |
| `Migrator__Database` | `platform`, or `platform_pr<N>` for a preview |
| `Migrator__ManagedIdentityClientId` | the migrator identity's client id — what the token is requested for |
| `Migrator__ManagedIdentityPrincipal` | the migrator identity's **resource name** — what Postgres matches the login against |
| `--grant-principal` (argument) | the **API** identity's resource name — the Postgres principal the runner creates and grants for the API |

The last two variables are both needed and are not interchangeable: a user-assigned identity
registered through `administrators` gets a Postgres role named after the resource, while the token
is issued against the client id.

`--grant-principal` is a container `args` entry rather than something the workflow passes, because
`az containerapp job start --args` is ignored ([azure-container-apps#1360](https://github.com/microsoft/azure-container-apps/issues/1360)).
The same limit is why a preview gets a job of its own, `caj-dev-platform-pr<N>-migrate`: the database
it migrates can only be named in the job's definition.
The grant is idempotent, so every migration run re-converges the API's principal.

When an execution does not succeed, its console output is read back into the Actions log from
`ContainerAppConsoleLogs`, filtered on its `JobName` column, so a failed migration is readable
without opening the portal. A successful run skips that wait for ingestion and only says in the
step summary where the log is.

The image is `finobo/migrator`, built from `apps/api/Dockerfile.migrator` by
`publish-image.yml` called with `app: migrator`. It packages
the runner in `apps/api/tools/FinoboPlatform.Migrator`, the same one that migrates a local database
and the integration harness.

## The smoke job

`smoke.bicep` deploys one manual-trigger Container Apps job, `caj-staging-platform-smoke`, and
[`smoke-staging.yml`](../.github/workflows/smoke-staging.yml) starts it after every staging release
and waits with [`run-container-apps-job.sh`](../.github/scripts/run-container-apps-job.sh), the script
`deploy-migrations.yml` runs the migrations job with. A failed execution fails
`release-staging`, and prod keeps its release: the run promotes to prod only after this job passes. It runs inside the environment because staging's apps admit only the VPN, which a
GitHub runner is not on (D184). It is the [AVM job module](#the-migrations-job) at the same pin.

The job runs [`smoke.mjs`](smoke.mjs) with `node --eval` in the web image staging now runs, so it
needs no image of its own: `loadTextContent` puts the script in the job's command. `bicep/`'s `test`
script runs [`smoke.test.mjs`](smoke.test.mjs) against a stand-in API in `workspace-check`. In order,
it checks:

1. `GET /health` on the API and `GET /healthz` on the web app.
2. `POST /onboarding/lead`: the contact step's lead, with the name, the phone, every UTM field, click
   id and tracking cookie, and both cookie consents granted.
3. `GET /onboarding/banks`, and takes Danske Bank from it, as the web app picks a bank. The run fails
   when the list does not name it.
4. `POST /onboarding/calculate`: one calculation with every loan kind up to its slot count (three
   `realkredit`, two `banklaan` and two each of `car`, `consumer`, `student` and `family`), every goal,
   2 adults and 3 children, both salaries, fixed expenses, that bank and the whole property, its
   Raadtilbolig slug included.
5. `POST /onboarding/economic-check`: the answer yes, with the figures the calculation answered.
6. `GET /meetings/slots`, from 12 months ahead back to this month, and takes the last free time of the
   first month that has one, far from the times people test with by hand.
7. `POST /meetings/book` for that time, which must answer `booked`.

Every call grants marketing consent, so together they fill every contact property the
[HubSpot upload](../docs/api/shared/hubspot-upload.md#the-mapping) maps, in staging's sandbox. Nothing
checks them there: look up the run's plus address in the sandbox to check each field by hand. The run
skips `POST /otp/verify`, but the lead sets the `phone` it would. Only the public valuation and its dates
can stay empty, when Raadtilbolig has nothing for the slug. Each select gets one option, so the run shows
that every field arrives, not that every option does: the three mortgages' variable rates all land on
`Andet`, which also fills each slot's own-words field.

**The booking is real.** Staging's consultants are the Platform Developers group, so the meeting lands
in a developer's calendar, and each run takes a free time at the far end of the window. Nothing
cancels it: the API has no cancel endpoint.

**Calculate, the economic check and the booking need the phone-verified proof**, which `POST /otp/verify` mints only for a code sent by
SMS. A job cannot read an SMS, so the script mints the proof itself, signed as
[the proof chain](../docs/api/shared/proof-chain.md) signs it, with the vault's
`OnboardingProof--Secret`. No SMS is sent. The job therefore runs as `id-staging-platform-web`, the web
app's identity (D200), which already pulls the web image and reads that one secret: the job holds nothing
the web server does not.

**The attendee is ours.** The phone and the mailbox come from the `staging` GitHub environment's
variables `SMOKE_PHONE` (E.164) and `SMOKE_EMAIL`, and the workflow stops before Azure when either is
missing. Each run books as a new person, `SMOKE_EMAIL` plus-addressed as `+smoke-<run id>-<attempt>`,
which the release's [Teams notice](../docs/build-infra.md#release-notices-in-teams) shows: a person asking for a time
they already hold gets `already_booked` and books nothing, so a fixed address would stop testing the
booking after its first run. The mailbox receives each invitation.

**Prod never runs it.** `environmentName` allows `staging` only, and only `release-commit.yml` calls
the workflow. `replicaRetryLimit` is 0, because a retry would book a second meeting.

**The booking limit does not stop a release.** `bookMeeting` allows five bookings an hour per number,
but the count is in memory per replica (N7), and every staging release starts a new API revision with
it at zero. It refuses only a sixth re-run of the same release within the hour, or every run once N7
moves to a shared limiter.

**If it fails,** read the job's console log, which `smoke-staging` prints into the Actions log: the
script names the check that failed and what the API answered. Fix the cause, then re-run only the
`smoke` job of that `release-staging` run, not the whole workflow. Each re-run books another real
meeting. A passing re-run promotes to prod, unless a newer commit is on `staging` by then: the tip
check then skips prod, and the newer commit's release promotes instead.

## The HubSpot upload queue

`modules/service-bus.bicep`, deployed by `main.bicep`, gives each environment one Standard
namespace, `sbns-<env>-platform-finobo`, holding the environment's queue, `sbq-hubspot-upload`
(PLAT-596, decision 2). The API puts each onboarding lead on the queue within a short send timeout
([the upload](../docs/api/shared/hubspot-upload.md)), and a `ServiceBusSessionProcessor` in the API
sends it on. Prod's namespace is declared and, like its database, is not deployed until prod's
infrastructure is.

**There is no key.** `disableLocalAuth` is on, so the namespace takes Entra tokens only: the API
signs in as the API identity through `DefaultAzureCredential`. Standard has no private endpoint,
and an IP rule could not hold the API's outbound address ([above](#who-can-reach-the-apps)),
so the public endpoint is guarded by Entra alone.

| Queue property | Value | Why |
| --- | --- | --- |
| `requiresSession` | `true` | One session per contact keeps that contact's writes in order |
| `requiresDuplicateDetection` | `true` | A retried send whose first attempt landed is dropped by `MessageId` |
| `duplicateDetectionHistoryTimeWindow` | 10 minutes | Covers the sender's own retries, which its short send timeout keeps to seconds |
| `maxDeliveryCount` | 6 | v4's six attempts; the handler backs off inside each delivery and dead-letters on the last. Exported as `hubSpotUploadMaxDeliveryCount`, which `api.bicep` passes to the API |
| `lockDuration` | 1 minute | If a renewal fails or the replica dies, the session frees within a minute, and each locked message spends one of its six deliveries either way |
| `defaultMessageTimeToLive` | 7 days | One expired message expires its whole session, so this outlasts a long weekend of outage |
| `deadLetteringOnMessageExpiration` | `true` | An expired write is a lost lead update, so it goes where the alert sees it |
| `enablePartitioning` | `false` | The portal's Purge messages is batch delete, which partitioned queues refuse |

`requiresSession`, `requiresDuplicateDetection` and `enablePartitioning` can only be set when the
queue is created. Changing any of them needs a new queue and a two-step move: first the API sends to
the new queue and keeps receiving from the old one, then, once the old one is empty, a later release
drops that receiver and the queue. Nothing else receives from the old queue, so retiring it any
earlier strands its messages until they dead-letter, and deleting it loses them. An expired message is not deleted: it moves to the dead-letter queue, which keeps
it until the API's [dead-letter purge](../docs/api/shared/hubspot-upload.md#purging-dead-letters) deletes
it once it is 30 days old.

**Access** is granted in `modules/environment-role-assignments.bicep` at resource-group scope,
before the namespace exists, the same way as Key Vault Secrets User:

| Who | Role | Environments |
| --- | --- | --- |
| the API identity | Azure Service Bus Data Sender and Data Receiver | all three |
| the human access group | Azure Service Bus Data Sender and Data Receiver | all three |

The web app and the Entra mail router run as [identities of their own](#one-identity-per-app) and
hold neither role.
Data Receiver is what peeking at and receiving from the dead-letter queue need, and Data Sender is what
re-sending a dead letter needs. Both reach every queue in the namespace, so a person in the group can
also send a message of their own, which the API then processes. Whether the portal's
Service Bus Explorer handles a session queue's dead-letter queue is unverified. The role reaches the
main queue too, so receiving there, rather than peeking, takes a message away from the API. A new
role assignment can take up to 10 minutes to apply.

**A preview gets a queue of its own**, `sbq-hubspot-upload-pr<N>` in dev's namespace (PLAT-653), so it
runs the whole upload with its pull request's code and writes to the sandbox like dev. `api.bicep`
creates it from the same `hubSpotUploadQueueProperties` as `service-bus.bicep`, with no dead-letter
alert, for the reason a preview has no [alerts](#the-alerts), and
`preview-cleanup.yml` deletes it. On dev's queue a preview's processor would take dev's sessions. A
preview's API runs as dev's API identity, whose roles cover every queue in the resource group, so it
needs no role of its own. A local run has no namespace configured, so it keeps `NullHubSpotUpload`.

| Setting | Value |
| --- | --- |
| `HubSpotUpload__ServiceBusNamespace` | `sbns-<env>-platform-finobo.servicebus.windows.net`, the fully qualified namespace `ServiceBusClient` takes |
| `HubSpotUpload__QueueName` | `sbq-hubspot-upload`, or `sbq-hubspot-upload-pr<N>` for a preview |
| `HubSpotUpload__MaxDeliveryCount` | the queue's `maxDeliveryCount`, so the API dead-letters on the delivery the broker would |

**The meeting invitation queue**, `sbq-meeting-invitations`, sits in the same namespace
([the invitation](../docs/api/modules/meetings.md#the-invitation)). The API puts each booked meeting's
customer on it, and a `ServiceBusProcessor` in the API adds them to the consultant's Outlook event. It is
exported as `meetingInvitationQueueProperties`, and a preview gets its own, `sbq-meeting-invitations-pr<N>`,
which `preview-cleanup.yml` deletes. It needs no role of its own.

| Queue property | Value | Why |
| --- | --- | --- |
| `requiresSession` | `false` (the default) | Invitations need no order |
| `requiresDuplicateDetection` | `true`, 10 minutes | The message id is the booking's id, so a retried send whose first attempt landed is dropped |
| `maxDeliveryCount` | 6 | The processor backs off inside each delivery, as the upload's does, and dead-letters on the last. Exported as `meetingInvitationMaxDeliveryCount`, which `api.bicep` passes to the API |
| `defaultMessageTimeToLive` | 1 day | An invitation after the meeting is of no use; an expired one is dead-lettered |
| `enablePartitioning` | `false` | As for the upload queue |

| Setting | Value |
| --- | --- |
| `Meetings__Invitations__ServiceBusNamespace` | the namespace, as for the upload |
| `Meetings__Invitations__QueueName` | `sbq-meeting-invitations`, or `sbq-meeting-invitations-pr<N>` for a preview |
| `Meetings__Invitations__MaxDeliveryCount` | the queue's `maxDeliveryCount`, so the API dead-letters on the delivery the broker would |

The API reads them only where Graph is configured too, so prod, with no consultant group yet, keeps its null sender.

**The dead-letter alerts**, `alert-<env>-platform-hubspot-dead-letters` and
`alert-<env>-platform-invitation-dead-letters`, one per queue, fire when `DeadletteredMessages` for
the queue is above 0 ([the alerts](#the-alerts)). Each catches what the
API cannot report itself, a message the broker dead-letters after a crash or an expiry, since the API reports its own dead letters to Sentry as well. Each is stateful: it fires once and resolves after
three checks with the dead-letter queue empty, so a second dead letter that arrives while the first is still
there does not fire it again. The queue empties when a developer receives a handled message, or when the API's purge
deletes it after 30 days.

**The meeting invitation queue comes from `main.bicep`**, while `api.bicep`, which every release
deploys, sets `Meetings__Invitations__QueueName` on its own. A release that changes `main.bicep`
or a module deploys `main.bicep` before the API, so a new queue exists before the API names it. Without the
queue every booked meeting's send fails and raises the issue "A meeting invitation may not have been
queued", and no customer is invited.

## The alerts

Every Azure alert below emails the environment's action group
([who gets the email](#who-gets-the-email)) and is stateful: it emails once when it fires and does not
fire again while it stays fired. It resolves without an email: an alert processing rule removes the
action group from every resolved alert in the environment's resource group, so the channel hears
only that something broke, and the portal still shows the alert as resolved. A metric alert resolves after
three checks back on the right side of its threshold; a log search alert checked every five minutes
resolves after three checks that find nothing. Each alert's severity, window and check frequency,
and its threshold where it has one, sit in one block in a tuning file:
`modules/api-alert-tuning.bicep` for the API's CPU and memory alerts, which `api.bicep` deploys, and
`modules/infrastructure-alert-tuning.bicep` for every alert `main.bicep` deploys. Every environment
takes the same values. Tune only there: an alert's next deploy, the API's release or
`deploy-infrastructure.yml`, puts back whatever was changed on it in the portal.

A change takes effect when the template in the Deployed by column is next deployed. `api.bicep` goes out
with every release: a merge into `staging` whose CI passes releases staging, prod and then dev, unless
only docs changed since prod's release ([a docs-only merge](../docs/build-infra.md#continuous-deployment)). `main.bicep` goes out through `deploy-infrastructure.yml`, which each of those releases
runs first when `main.bicep` or a file it reads has changed, so a change to `infrastructure-alert-tuning.bicep`, or to
`modules/single-resource-metric-alerts.bicep` for the database and queue alerts, goes out with it.

### Which environments alert

An environment's alerts are enabled exactly when its entry in
`alertChannelEmailAddresses` (`modules/alert-recipients.bicep`) is not blank, through
`alertsEnabled` in the same file. Prod's entry is the Platform Alerts channel. Staging's is the
muted Platform Alerts Tests channel. Staging alerts all the time because that entry is set.
Dev's is blank, so dev's alerts are
deployed but disabled. Dev, staging and prod get every alert deployed, except that prod's
General Purpose database server has no CPU credits and so no credits alert.

To switch an environment's alerts off, blank its entry and delete the address variable it used,
which the linter otherwise fails as unused, then release it: the change is under `bicep/`, so the
release deploys the alerts `main.bicep` owns and then the API's CPU and memory alerts. Every
deployment here is incremental, which leaves in place a resource the template no longer declares,
so a disabled alert is how an environment stops alerting. Setting the entry again and releasing
switches them back on.

**The API's CPU and memory alerts were renamed**, from `-api-cpu` and `-api-memory` to `-api-cpu-high`
and `-api-memory-high`. For the same reason the old rules stay, alerting as they did beside the
new ones, so delete them by hand in each environment after its first API release with the new
names:

```sh
az monitor metrics alert delete --resource-group rg-<env>-platform --name alert-<env>-platform-api-cpu
az monitor metrics alert delete --resource-group rg-<env>-platform --name alert-<env>-platform-api-memory
```

A preview gets no alerts: `main.bicep` is deployed per environment, never per preview, the replica failure
alerts match the environment's own app names only, and `api.bicep` leaves its alerts out of a
preview because `preview-cleanup.yml` deletes the app by name and would leave them behind.
`api.bicep` looks the action group up by name, so `deploy-infrastructure.yml` must have run in an
environment before its first release.

### What each alert watches

| Alert | Deployed by | Signal | Fires when |
| --- | --- | --- | --- |
| `alert-<env>-platform-hubspot-dead-letters`, `alert-<env>-platform-invitation-dead-letters` | `main.bicep` | `DeadletteredMessages` for the queue | a message reaches the queue's dead-letter queue ([above](#the-hubspot-upload-queue)) |
| `alert-<env>-platform-hubspot-not-draining`, `alert-<env>-platform-invitation-not-draining` | `main.bicep` | `ActiveMessages` for the queue, its lowest in the window | the queue never emptied during the window, so its processor has probably stopped |
| `alert-<env>-platform-api-cpu-high`, `alert-<env>-platform-api-memory-high` | `api.bicep` | `CpuPercentage`, `MemoryPercentage`, averaged | the API used more than the threshold's share of its container's limit |
| `alert-<env>-platform-api-replica-failures`, `-web-replica-failures`, `-mail-replica-failures` | `main.bicep` | a log search over the app's `ContainerAppSystemLogs` rows, counting each replica's restarts and adding them up for the app | within the window, the app's containers restarted more than once other than by a deploy or a scale-in |
| `alert-<env>-platform-postgres-down` | `main.bicep` | `is_db_alive`, its highest in the window | the server reported itself alive in no minute of the window |
| `alert-<env>-platform-postgres-storage-high` | `main.bicep` | `storage_percent`, averaged | the server used more than the threshold's share of its storage |
| `alert-<env>-platform-postgres-cpu-high` | `main.bicep` | `cpu_percent`, averaged | the server's CPU stayed above the threshold |
| `alert-<env>-platform-postgres-cpu-credits-low` | `main.bicep`, on a Burstable server only | `cpu_credits_remaining`, averaged | the server's CPU credits fell below the threshold |

What each one needs a reader to know, and what to do when it fires:

- **Dead letters.** Read the dead letter's reason and description in the portal's Service Bus
  Explorer, fix the cause, then re-send it, as for
  [an invitation](../docs/api/modules/meetings.md#retrying-a-dead-lettered-invitation-by-hand), or
  enter the write in HubSpot by hand.
- **A queue not draining.** The queue's processor in the API has probably stopped, so check it first.
  Each fires when its queue never emptied during the window. Neither queue dead-letters an expired
  message while nothing receives it ([the invitation](../docs/api/modules/meetings.md#the-invitation)),
  so a not-draining alert is the only Azure signal of it, once something is queued. A message the processor
  is retrying stays on its queue for about 31 minutes, since the invitation retries with the
  upload's wait ([the upload](../docs/api/shared/hubspot-upload.md#receiving)), so the window has to
  stay longer than that or a retry fires it. Heavy, steady traffic that never lets a queue empty
  would fire it too, as would a Graph outage while bookings keep arriving. An empty queue reports
  `ActiveMessages` as 0 every minute rather than no data, so the lowest count is a real 0.
  When it fires, check that the processor runs: look for the Sentry issue "HubSpot
  upload processor failed" or "Meeting invitation processor failed" and read `ApiLogs`
  ([below](#reading-the-logs)).
- **The API's CPU and memory.** The API runs one replica, so load shows up as slowness rather than
  as more replicas. The metrics are a share of the container's limit, so the threshold keeps its
  meaning when the API's size changes. Microsoft marks both metrics Preview. When it fires, find the
  load in `ApiLogs`, or give the container more CPU or memory.
- **Replica failures.** The API and the Entra mail router run one replica, so a restart is downtime.
  A single restart that heals itself leaves nothing to act on, so each replica failure alert fires
  only when the app's containers restarted at least twice within its one-hour window. Rows arrive
  late (below), so in practice the two restarts must be no more than about 40 to 50 minutes apart.
  It searches the environment's Log Analytics workspace, which the Container Apps environment's
  diagnostic setting fills, and counts the app's exits: its `ContainerAppSystemLogs` rows with
  `Reason` `ContainerTerminated`, `Error` or `Evicted` whose `Log` does not name `ManuallyStopped`,
  the reason a deploy or a scale-in stops a container with. Microsoft's
  [Container Apps support blog](https://azureossd.github.io/2024/01/19/Container-Apps-Backoff-restarts-and-container-exits)
  names `Error` and `Evicted` as reasons an exit can be logged under.

  A liveness kill logs its own exit, a `ContainerTerminated` row with reason `ProbeFailure`, so the
  exits count crashes and kills alike, once each. In 31 days of dev, staging and prod history every
  kill logged one. Failed probes are not counted: only `livenessProbeFailureThreshold` of them in a
  row restart the container, and the logs do not say whether failures were in a row.
  The alert adds up its replicas' restarts, so a restart on each of two replicas fires it as two on
  one would.
  `ContainerAppSystemLogs` logs a row each time Kubernetes counts the event again, with the event's
  cumulative `Count`, which carries over from before the window. The highest `Count`, a sum of
  `Count` or a count of rows would overcount, so the query counts each event's rise in `Count`
  inside the window, and a row logged again with the same `Count` counts once.
  The liveness and readiness probes wait `probeTimeoutSeconds` from `modules/probes.bicep`, 5
  seconds, for an answer rather than the default 1. With 1,
  a single liveness probe timed out on some healthy replica almost daily, and three in a row once
  restarted one. A replica that fails readiness leaves rotation, and with one replica nothing is
  left to serve, so a slow answer beats none.

  A restart that never comes back fires nothing. If a container is killed once and then cannot
  start again, for example because pulling its image fails, no second restart is logged, and the
  alert stays quiet while the app is down. That gap is accepted for now.

  The query reads an empty table in place of `ContainerAppSystemLogs` until the first system log
  creates the real one, so the rule validates on a new environment's first deploy, which has not
  been measured. A mistyped column name still fails the deploy, but a mistyped table name does not:
  with `isfuzzy=true` an unknown table is only a warning, so the rule deploys and never fires.
  The search spans an hour and runs every 5 minutes. Rows have been measured up to 21 minutes late,
  with a median of about 5 and p99 about 15, and a check sees only the rows that have arrived, so two
  restarts fire it only when the second one's row lands while the first is still inside the hour.
  A crash loop is one alert, which resolves about 75 minutes after the restarts stop, once three
  checks have found at most one, and the next restarts after that alert again. The `RestartCount`
  metric cannot do that: it is each replica's running total, so an alert on it would stay fired
  until the replica was replaced. When it fires, its value is the app's restart count and nothing
  more, so query the app's `ContainerAppSystemLogs` rows around that time to see which replicas
  restarted and why. Then read the app's console logs: `ApiLogs` for the API, and `ContainerAppConsoleLogs` filtered by `ContainerAppName` for the
  web app and the mail router.
- **Postgres down.** `is_db_alive` is 1 while the server answers, sampled several times a minute.
  Each resource provider decides whether a minute without data is stored as 0 or as NULL, and an
  alert reads what was stored
  ([NULL and zero values](https://learn.microsoft.com/azure/azure-monitor/metrics/metrics-aggregation-explained#null-and-zero-values)).
  This metric stores 0: during a staging outage it read 0 with no samples while `cpu_percent` read
  NULL, so a stopped or unreachable server fires it too. A new environment's first deploy may send
  one alert that resolves itself, since the minutes before the server existed can read 0. The window
  is long enough that one missed sample or a restart of a minute or two does not fire it. When it
  fires, first check the server's Resource health and Service Health's planned maintenance: the
  server runs without high availability, Azure picks its maintenance window, and a restart longer
  than the window fires the alert. If its status is Stopped, start it. If none of that explains it,
  read the PostgreSQL logs in the environment's Log Analytics workspace.
- **Postgres storage.** `autoGrow` is Disabled in `modules/postgres.bicep`, so the disk grows only
  when `storageSizeGB` is raised. When it fires, raise the environment's storage size in `main.bicep`
  and run `deploy-infrastructure.yml`. Storage can only grow, never shrink.
- **Postgres CPU and CPU credits.** A Burstable server, dev's and staging's `Standard_B1ms`, banks CPU
  credits while it runs below its baseline and spends them above it. Without credits it is held to
  the baseline, 20% of one vCPU on B1ms, which Microsoft says can make the server slow or
  unreachable. When either fires, find the load in the environment's Log Analytics workspace, which
  the server's diagnostic setting fills with the PostgreSQL logs (the `allLogs` category group), or
  move the server to a bigger SKU in `main.bicep`. Moving it to a SKU outside Burstable leaves
  `alert-<env>-platform-postgres-cpu-credits-low` behind, because deploys are incremental and keep
  resources the template no longer declares, so delete it by hand.

The metric names, aggregations and dimensions are from Microsoft's supported metrics lists for
[Container Apps](https://learn.microsoft.com/azure/azure-monitor/reference/supported-metrics/microsoft-app-containerapps-metrics),
[Service Bus](https://learn.microsoft.com/azure/azure-monitor/reference/supported-metrics/microsoft-servicebus-namespaces-metrics)
and
[Postgres flexible servers](https://learn.microsoft.com/azure/azure-monitor/reference/supported-metrics/microsoft-dbforpostgresql-flexibleservers-metrics),
and the replica failure search's columns from the
[`ContainerAppSystemLogs` table reference](https://learn.microsoft.com/azure/azure-monitor/reference/tables/containerappsystemlogs).

### Who gets the email

Every alert notifies the environment's action group, `ag-<env>-platform`, when it fires, and
`apr-<env>-platform-mute-resolved` keeps it silent when it resolves (both in
`modules/alert-action-group.bicep`). The action group's one receiver emails a channel of the Finobo -
Platform team in Teams, with the common alert schema. Prod emails Platform Alerts. Staging emails
Platform Alerts Tests, a muted channel, so staging's alerts post there without notifying anyone.
Dev's action group has no receiver, and dev's alerts are deployed disabled ([above](#the-alerts)).
The addresses are in `alertChannelEmailAddresses` in `modules/alert-recipients.bicep`.
Azure sends from `azure-noreply@microsoft.com`, `azureemail-noreply@microsoft.com` and
`alerts-noreply@mail.windowsazure.com`, so the channel's email settings must accept mail from
`microsoft.com` and `mail.windowsazure.com`.

**Order of the first deploy:** `platform.bicep` for the roles, then `deploy-infrastructure.yml` for
each environment, which creates the action group and the alerts `main.bicep` owns. A subscription
that has never used Service Bus needs `Microsoft.ServiceBus` registered first (below). Prod's
replica failure alerts go live with that run, before its first releases, so a crash loop while prod
is brought up, such as an app started before its secrets are set, emails the real Platform Alerts
channel.

**Verify each channel's address within 30 minutes** of the first `deploy-infrastructure.yml` run
that adds it: staging's run for Platform Alerts Tests, prod's for Platform Alerts. The verification
email arrives in that channel while the run saves the action group, so watch the channel during the
run. Until the address is verified it gets no alert and no test notification. Open the verification
email in the channel, follow its link and enter the code there. If the code has expired, open the
environment's action group, `ag-<env>-platform`, in the portal and select Resend. An address is
verified once per tenant, so a later run needs no new code. A template cannot verify an address.

## Custom hostnames

`modules/custom-hostnames.bicep` holds each app's custom hostname per environment. A blank one
leaves the app on its generated host, `<app name>.<default domain>`. A preview never gets one.

| App | dev | staging | prod |
| --- | --- | --- | --- |
| web | generated | `app.beta.finobo.dk` | `app.finobo.dk` |
| API | generated | `api.beta.finobo.dk` | `api.finobo.dk` |
| Entra mail router | generated | `mail-router.beta.finobo.dk` | `mail-router.finobo.dk` |

The generated host keeps answering beside a custom one. Two apps depend on which one is used:

- **The web app** sets `WEB_APP_URL` to `https://<custom hostname>` when it has one. That is its
  public origin, the one its redirects and absolute links use.
- **The Entra mail router** has its host stored twice in Entra, in the registration's App ID URI
  and in the extension's target URL, so `entra-mail-router.bicep` derives both, and its `healthUrl`
  output, from one `host`. Staging cannot use its generated host, whose App ID URI would be 123
  characters against Entra's limit of 120. A custom hostname also outlives the environment: a
  recreated one gets a new default domain, and mail would stop until Entra was told.

Each custom hostname is served with a free managed certificate, `cert-<env>-platform-<web|api|mail>`,
in the Container Apps environment. Container Apps issues one only for a hostname an app already
carries, which is why [Learn's steps](https://learn.microsoft.com/en-us/azure/container-apps/custom-domains-managed-certificates)
add the hostname before they bind a certificate to it. So the first bind deploys the app twice
within one deployment: with the hostname `Disabled` while the certificate is issued, then
`SniEnabled` with it. `modules/managed-certificates.bicep` holds that logic and the certificate
resource, and the three apps share it. A redeploy must not repeat the first pass, which would take
TLS off a live hostname. Each app's deploy workflow therefore reads the hostnames the resource
group's apps already serve with a certificate, with
[`.github/scripts/read-certificate-bound-hostnames.sh`](../.github/scripts/read-certificate-bound-hostnames.sh),
and passes them as `certificateBoundHostnames`. A hostname on that list is deployed bound, in one
pass.

```mermaid
flowchart TD
    READ["deploy-app (api or web) or deploy-entra-mail-router<br/>reads the hostnames already bound"] --> HOST{"custom hostname<br/>for the app and environment?"}
    HOST -- "no, as on dev or a preview" --> PLAIN["one pass, no custom domain"]
    HOST -- "yes, already bound" --> BOUND["one pass, hostname SniEnabled"]
    HOST -- "yes, not bound yet" --> UNBOUND["pass 1: hostname Disabled,<br/>certificate issued"]
    UNBOUND --> BIND["pass 2: hostname SniEnabled"]
```

A first bind waits for the certificate, which `az` warns can take up to 20 minutes, so the three
deploy jobs allow 45 minutes. **A deploy by hand passes the same list**, read with the script's
`az containerapp list` query. The parameter has no default for that reason: an empty list on
staging would unbind a live hostname for the first pass.

**DigiCert has to reach the app** to issue the certificate and to renew it. The VPN allowlist
would refuse it, so `ingressIpAddressRanges` adds `digicertValidationIpAddresses` to any app with a
custom hostname: the staging web app and API and the prod API (D191). Prod's web app is public and
needs no rule for DigiCert (D197). Dev stays VPN-only, and the router
has no allowlist anywhere. DigiCert adds addresses without notice, and nothing warns before a
certificate expires (D188). A failed renewal shows on staging or prod. The fix is to add the new
address to the list and re-run the release.

Each hostname needs a DNS-only CNAME to the app's generated host and an `asuid` TXT record, set by
hand on Cloudflare before the release that first carries it, or that release fails when it adds
the hostname. Staging's three and prod's three are in place. The
records, and the CAA rule they depend on, are in
[the tenant setup](../docs/setup/entra-tenant-setup.md#91-find-the-routers-host).

## One identity per app

Each app runs as a user-assigned identity of its own (D196). The web app and the Entra mail router
are the apps the internet reaches, so code running in either gets that app's access and none of the
API's. `platform.bicep` creates the identities and makes every role assignment. It makes no grant
outside Azure: the migrations job makes the API's Postgres login, and an administrator grants
`id-dev-platform-redirects` its rights in Entra:

| Identity | Runs | Holds |
| --- | --- | --- |
| `id-<env>-platform-api` | the API, a preview's included | AcrPull on the registry. Key Vault Secrets User on the environment's resource group, because the API's vault provider loads every secret. Service Bus Data Sender and Data Receiver on the resource group. The API's Postgres login |
| `id-<env>-platform-web` | the web app, a preview's included, and staging's [smoke job](#the-smoke-job) | AcrPull on the registry. Key Vault Secrets User on `TrustedProxy--Secret` and `OnboardingProof--Secret`, each scoped to the secret |
| `id-<env>-platform-mail` | the Entra mail router | AcrPull on the registry. Key Vault Secrets User on `Resend--ApiKey`, scoped to the secret |
| `id-dev-platform-redirects` | [`preview-callbacks.yml`](../.github/workflows/preview-callbacks.yml) only, in the GitHub environment `dev-redirects`, which admits `staging` alone | No Azure role. Owner of dev's staff registration `platform-staff-access-dev`, and Microsoft Graph's `Application.ReadWrite.OwnedBy`, both granted by an administrator ([preview callbacks](../docs/setup/entra-tenant-setup.md#preview-callbacks-on-devs-staff-registration)) |

The web app and the router have no vault provider: Container Apps fetches each secret with the app's
identity and hands it over as an environment variable. Their secret names are `appSecretNames` in
`modules/key-vault.bicep`, which the grants in `modules/environment-role-assignments.bicep` and the
apps' secret references both read. A grant names its secret rather than resolving it with
`existing`, because ARM reads an `existing` resource during the deployment and `platform.bicep` runs
before `main.bicep` creates the vault.

### Replacing an identity

Azure cannot rename a managed identity, so a new name is a new identity with a new principal. It
starts with no role assignment and no Postgres login, and the templates describe only the new one.
The API's identity was `id-<env>-platform-runtime`, which the web app and the router shared until
they got identities of their own; the steps that replaced it are the steps for any identity:

1. **Run `platform.bicep` from the branch that carries the new name**, before that branch is
   released or merged. It creates the identity and every role assignment it holds. A merge into
   `staging` is itself the release, so after the merge is too late. A new role assignment
   can take up to 10 minutes to apply.

   Run it with all environments, prod included: `platform.bicep` indexes prod's identity
   (`indexOf(environments, 'prod')`), so limiting `environments` fails the run as a whole. Azure
   accepts a grant scoped to one secret before the secret exists: it created prod's while its vault
   held none of the three.
2. **Release.** The merge into `staging` runs `release-staging`, which releases staging, then prod, then dev
   (a merge that changes only docs releases nothing, so this one must change a file outside them).
   In each, the migrations job runs before the API deploys, and its `--grant-principal` names the API's identity, so the job
   registers the new Postgres login and the API's revision finds it. An API revision whose login is
   missing fails `ConnectedRoleStartupCheck`, which connects before the host serves, so it never
   becomes ready. Only the attached identities belong to the app, so by then the old identity is
   detached. `AZURE_CLIENT_ID` is a container environment variable and belongs to the revision, so
   the previous revision keeps the old client id, which names an identity that is no longer attached:
   it is expected to serve on tokens it already holds, and a restarted replica gets none. Fix a failed release and
   release again promptly.

   With step 1 skipped, the migrations job is expected to fail registering a login for an identity
   Entra does not have. The API deploy needs that job, so it is skipped and the old revision is
   expected to keep serving. The web app and the router depend on the API deploy, so they are
   skipped too. Were they deployed anyway, the router's deployment would fail resolving its identity
   by name (`entra-mail-router.bicep` uses `reference()`), and the web app's when the Container App
   attaches an identity that does not exist.
3. **Merge `staging` into every pull request that carries the `preview` label and push, or remove
   the label.** A preview of a branch without this change deploys against the old identity, and
   fails in `api.bicep` or `web.bicep` on the `existing` reference to it once that identity is
   deleted.
4. **Delete what the old identity leaves behind**, once every app and preview runs as the new one
   and no branch that still carries the old name will be previewed. ARM's
   incremental mode deletes nothing, so a person does it, for every environment `platform.bicep`
   created the identity in, including one whose infrastructure is not deployed.

The role assignments go before the identity, because afterwards they have no principal to be found
by:

```bash
environment=dev
oldIdentityName="id-${environment}-platform-runtime"
oldIdentityId=$(az identity show --name "$oldIdentityName" --resource-group rg-shared-platform --query id --output tsv)
oldPrincipalId=$(az identity show --name "$oldIdentityName" --resource-group rg-shared-platform --query principalId --output tsv)

# `:?` stops a command whose variable is empty, where `list` would otherwise return every assignment.
# What the identity holds: AcrPull, Key Vault Secrets User and the Service Bus roles.
az role assignment list --assignee "${oldPrincipalId:?}" --all --output table
az role assignment list --assignee "${oldPrincipalId:?}" --all --query "[].id" --output tsv |
  while read -r roleAssignmentId; do az role assignment delete --ids "$roleAssignmentId"; done

# What others hold on it: the deploy identity's Managed Identity Operator.
az role assignment list --scope "${oldIdentityId:?}" --query "[].id" --output tsv |
  while read -r roleAssignmentId; do az role assignment delete --ids "$roleAssignmentId"; done

az identity delete --name "${oldIdentityName:?}" --resource-group rg-shared-platform
```

Then its Postgres login, where the environment has a server: on `psql-<env>-platform-finobo`, signed
in to the `postgres` database as a member of the human access group:

```sql
drop role "id-<env>-platform-runtime";
```

Whether the group may drop it is not established: the migrations job created the login, signed in as
the migrator identity, and Postgres lets a role be dropped only by one holding `ADMIN` on it. The
login owns nothing and holds only its memberships, which go with it. Preview databases share dev's
server and its roles, so dropping it on dev covers them.

## The Graph identity and its calendar rights

`id-<env>-platform-graph` is the identity the API calls Microsoft Graph with, to book meetings in the
customer consultants' Outlook calendars. It is an identity of its own, so a script can
grant its rights without touching the one the API reads its vault, database and queues with. A
preview runs on dev's identity and dev's group.

A script grants its rights, [`scripts/Grant-MeetingCalendarRights.ps1`](scripts/Grant-MeetingCalendarRights.ps1):
the Exchange half exists only in PowerShell, and one script that an administrator runs keeps both
halves together. It grants two kinds:

- **Graph app roles** `GroupMember.ReadBasic.All`, `User.ReadBasic.All` and `ProfilePhoto.Read.All`,
  to read the consultant group and each member's name, address and photo.
- **`Application Calendars.ReadWrite` in Exchange** (RBAC for Applications), on the management scope
  of the environment's consultant group, which holds the group's direct members:
  `scope-platform-developers` for dev and staging, which share a group, and
  `scope-platform-customer-consultants` for prod. Exchange refuses a second scope with the same
  filter, so a scope belongs to its group: whichever of dev and staging runs second reuses the scope
  the first made and adds only its own role assignment. Never a `Calendars.*` permission in
  Entra, because Exchange adds the two together and the Entra one would open every mailbox. The
  script stops if the identity holds one.

In this order:

1. A person with Owner deploys `platform.bicep` ([running it](#running-it)). One run creates the
   identity for all three environments.
2. For each environment, a Global Administrator runs the script in `pwsh` (PowerShell 7) with the
   `Microsoft.Graph.Authentication`, `Microsoft.Graph.Applications` and `ExchangeOnlineManagement`
   modules installed. It signs in to Graph and then to Exchange. The script holds each environment's
   group, so a run cannot be pointed at the wrong one: dev and staging share the development group,
   a dynamic Microsoft 365 group, `b8ce379b-e231-4195-bde1-ff275caa2c2f`, and prod uses
   `d8dfe8fc-e2d1-47f5-b998-d173e7babcc5`, whose run comes with PLAT-794.

```powershell
./scripts/Grant-MeetingCalendarRights.ps1 -Environment dev `
  -BookableMailbox <a member of the group> -OutsideMailbox <a mailbox outside it>
```

On Windows, the `RemoteSigned` execution policy blocks a `.ps1` downloaded from GitHub's web page.
Run it from a clone, or `Unblock-File` it first.

The script finishes every check except the final test before its first write. It grants only what
is missing, so it can be rerun, and never removes a right. The group must be a Microsoft 365 group,
a mail-enabled security group or a distribution list, the only kinds Exchange's `MemberOfGroup`
filter resolves, and the script stops when Exchange cannot resolve the id as one. An existing scope
whose filter is anything but that one group stops it too: repointing would take access away, and a
wider filter would open other mailboxes. Every environment on that group shares the scope, so find
out why its filter differs before changing it by hand with `Set-ManagementScope`.

**Reading the result.** The script ends with `Test-ServicePrincipalAuthorization` for the two
mailboxes and prints every row for each. The member needs `InScope` `True` on the row for
`Application Calendars.ReadWrite` on the group's scope. The other mailbox must have no row
with `InScope` `True`, whatever its role or scope. The script throws otherwise.

The test reads past Exchange's cache, but the API does not. Exchange caches an app's rights for 30
minutes to 2 hours, so the API's free-times read can fail with 403, which it answers as a 502, for up to 2
hours after the first run. Set the environment's group id only once that wait is over, or its slots answer
502 until it is. A Graph app role reaches a running API only when its managed-identity token is renewed,
after about 24 hours, so the script runs before the environment's group id is set in `api.bicep`, which is
what gives the API the identity.

**On the API.** Only for an environment whose `consultantGroupIds` entry is set, `api.bicep` attaches the
identity to the API's container app as a second user-assigned identity, resolved with `existing`, and sets
`Meetings__Graph__ManagedIdentityClientId` to its client id and `Meetings__Graph__ConsultantGroupId` to the
group. In dev, its previews and staging it also sets `Meetings__Graph__ActivateConsultants` to `true`, so the
daily consultant sync fills an empty `active_from` with the day it runs; prod never gets it, and a person sets each
consultant's `active_from` there ([the consultant table](../docs/api/modules/meetings.md#the-consultant-table)). `platform.bicep` and the script
have to have run before that group id is set. `AZURE_CLIENT_ID` stays
the API identity, so Key Vault and Service Bus are reached as before. With an empty group id, as an
environment's stays until the script has run for it and Exchange's cache (up to 2 hours) has passed, the API
is deployed without the identity and its meetings stay on its stub. Nothing gives the stub's consultants rows there,
so it offers no time and refuses every booking `409 conflict` ([meetings](../docs/api/modules/meetings.md#the-stub)).

## Running it

```bash
pnpm lint        # from the repo root — covers these templates along with everything else
./lint.sh        # the same check on its own, for a faster inner loop
az deployment sub   what-if --location westeurope --template-file platform.bicep --parameters params/platform.bicepparam
az deployment group what-if --resource-group rg-dev-platform --template-file main.bicep --parameters params/dev.bicepparam
az deployment group what-if --resource-group rg-dev-platform --template-file api.bicep  --parameters environmentName=dev containerImageTag=<sha> containerImageDigest=sha256:<64 hex> certificateBoundHostnames='[]'
az deployment group what-if --resource-group rg-dev-platform --template-file migrate.bicep --parameters environmentName=dev containerImageTag=<sha> containerImageDigest=sha256:<64 hex>
az deployment group what-if --resource-group rg-dev-platform --template-file api.bicep  --parameters environmentName=dev containerImageTag=pr-<N>-<sha> containerImageDigest=sha256:<64 hex> pullRequestNumber=<N> certificateBoundHostnames='[]'
az deployment group what-if --resource-group rg-dev-platform --template-file web.bicep  --parameters environmentName=dev containerImageTag=<sha> containerImageDigest=sha256:<64 hex> certificateBoundHostnames='[]'
az deployment group what-if --resource-group rg-dev-platform --template-file entra-mail-router.bicep --parameters environmentName=dev containerImageTag=<sha> containerImageDigest=sha256:<64 hex> certificateBoundHostnames='[]'
```

**`platform.bicep` runs before `main.bicep` can deploy a database.** `main.bicep` resolves the
migrator identity by name in the shared resource group and reads its principal id to register the
Entra administrator, so an environment whose identity does not exist yet fails there. Re-running
`platform.bicep` creates whatever is missing, such as an identity added since the last run and the
role assignments that go with it, and changes nothing that already matches the templates. The web
app's and the router's grants each name one secret. Azure accepted them while prod's vault existed
but held none of the three secrets; whether such an early grant takes effect once the secret is
created is not established, and a case where the vault itself does not exist yet (a brand-new
environment) has not been observed. A second run cannot repair a grant: the role assignment's name
is a deterministic guid, so for a grant that already exists the run is a no-op PUT. The first
release's web app or mail router revision is the check. If it cannot fetch its secret, delete that
role assignment and run `platform.bicep` again.

`api.bicep` takes both halves of the image reference and they do different jobs: the digest is what
the revision runs, because a tag can be moved after a release resolved it, and the tag is a resource
tag so the portal can answer which commit a revision came from. `az acr repository show --name
crplatformfinobo --image finobo/api:<sha> --query digest` is where the digest comes from — the
release pipeline reads it the same way.

`platform.bicep` is the only one that has to be run from a shell: it makes every role assignment,
which needs Owner rights no pipeline should hold. The other two have workflows —
[`deploy-infrastructure.yml`](../.github/workflows/deploy-infrastructure.yml) for `main.bicep`, run by
each release that changes `main.bicep`, `modules/`, `params/` or `bicepconfig.json`, and by hand with an environment dropdown and a
what-if-first mode, dispatched from `staging` for prod and
staging ([GitHub environments](../docs/build-infra.md#github-environments)), and
[`deploy-app.yml`](../.github/workflows/deploy-app.yml) for `api.bicep` and `web.bicep`, called only
by a release or a preview.

**Once per subscription, before the first deployment.** A subscription that has never used these
services rejects the very first action with `MissingSubscriptionRegistration`, and no local check
can see it — registration is subscription state, not template content:

```bash
for ns in Microsoft.App Microsoft.ContainerRegistry Microsoft.OperationalInsights \
          Microsoft.Insights Microsoft.KeyVault Microsoft.Network Microsoft.ManagedIdentity \
          Microsoft.DBforPostgreSQL Microsoft.ServiceBus Microsoft.AlertsManagement; do
  az provider register --namespace "$ns" --wait
done
```

**Rebuilding a destroyed environment.** Key Vault soft-delete is on in all three environments, so a
deleted vault keeps its name for 90 days and the rebuild fails on a name that appears to be free.
dev and staging have purge protection off, so the name can be released; prod cannot, by design:

```bash
az keyvault purge --name kv-dev-plat-finobo --location westeurope
```

Run `platform.bicep` again once the rebuilt vault and its secrets exist. The web app's and the
router's grants were scoped to secrets in the destroyed vault, and that they carry over to the new
one is not established; without them those apps cannot fetch their secrets and never start. The run
recreates a grant only if it is missing: an existing role assignment has a deterministic name, so
for it the run is a no-op. If an app cannot fetch its secret after the first release, delete its
role assignment and run `platform.bicep` again.

`pnpm lint` is the command to know: this is a workspace package whose lint task runs `lint.sh`, so a
broken template fails the same required check as a broken TypeScript file. `what-if` reports what
*would* change without changing it — reach for it before any `create`, the same command with the verb
swapped. Only the lint commands work signed out, and all four parameter files, `platform`
included, are compiled by it.

## Reading the logs

Each environment's Log Analytics workspace carries an `ApiLogs` function, deployed by
`log-analytics.bicep` with the rest of `main.bicep`. It parses the API's JSON console lines into
columns: `TimeGenerated`, `Level`, `Category`, `Message` (the raw line when it is not JSON),
`RequestId`, `TraceId`, `Exception`, `RevisionName`, `ReplicaName` and `Raw` (the parsed entry).
It does not filter by level; the caller does. In the workspace's Logs blade:

```kusto
ApiLogs | where TimeGenerated > ago(1h) | where Level in ("Warning", "Error", "Critical")
ApiLogs | where RequestId == "0HNOVA7HHABUC:00000001" | order by TimeGenerated asc
ApiLogs | where TraceId == "d8674488b82c5e1e61c3e4a2420e18c4" | order by TimeGenerated asc
ApiLogs | where isnotempty(Exception) | project TimeGenerated, Message, Exception
```

The raw table is `ContainerAppConsoleLogs` (message in `Log`, app in `ContainerAppName`, the
migrations job in `JobName`), as in [the migrations job](#the-migrations-job).

## Not in here

- **The container image** — built and pushed by
  [`publish-image.yml`](../.github/workflows/publish-image.yml) from
  [`apps/api/Dockerfile`](../apps/api/Dockerfile). `api.bicep` only names a tag.
- **Secret values** — the vault is declared here, its contents are set by hand. Never in a template.
  The nine are listed below.

### Non-secret app config is in `api.bicep`, not here and not in an appsettings file

Decision D115. **No `appsettings.{Environment}.json` reaches a container**: `.dockerignore`
excludes the Development one on purpose — it carries the local database password — and the
Staging and Production ones do not exist. Without a home of their own, non-secrets drift into the
vault, the only other source a container reads.

They are environment variables set by [`api.bicep`](api.bicep), which already owns the image
tag and the replica floor — the other properties of the running app rather than of its
infrastructure. `InMobile__Sender`, `Raadtilbolig__CognitoClientId` and
`Raadtilbolig__CognitoTokenUrl` are the same everywhere, and so is
`TrustedProxy__KnownNetworks__0`, `127.0.0.1/32`, the loopback hop the ingress reaches the API
over, which lets a direct caller be keyed on its own address
([client IP](../docs/api/shared/client-ip.md)). The Sentry release is not set here: each image
carries its own `SENTRY_RELEASE`, so prod, running staging's image, reports the commit it was built from
([Sentry](../docs/api/shared/telemetry/sentry/setup.md#worth-knowing)). `HubSpot__PortalId` comes from a typed map in
`api.bicep`, as does `HubSpot__CalculatorEventName` once the portal has the event
definition: dev, its previews and staging name the sandbox portal `149544227`, and prod names
`144844872`. Prod's calculator event name is still unset, so the API skips that event. A key
with no `HubSpot__PortalId` makes the portal guard refuse every call, by design. The upload queue's
three settings, `HubSpotUpload__ServiceBusNamespace`, `HubSpotUpload__QueueName` and
`HubSpotUpload__MaxDeliveryCount`, are under
[the HubSpot upload queue](#the-hubspot-upload-queue). The refinancing calculator's market is
a typed map of its own, `refinancingMarkets`, keyed by environment: it sets
`Calculators__Refinancing__BenchmarkRatePercent` (4 in every environment) and
`__UseRaadtilboligRates`. The configured
rate is the fallback whenever live rates are on and fail
([the provider](../docs/api/reference/raadtilbolig.md)). The customer tenant adds five more
from a typed map in [`modules/entra-customers.bicep`](modules/entra-customers.bicep), which
`entra-mail-router.bicep` imports too so the two apps cannot name different tenants —
`Entra__Customers__Instance`, `__TenantId`, `__ClientId`, `__Domain` and `__NativeClientId`.
Dev, staging and prod each name their own tenant. A blank value reads as absent in the startup
check, and a revision refuses to start rather than serving an API whose every login is a 500.

**The connection string is set here too, for every environment** (D182):

```
Host=psql-<env>-platform-finobo.postgres.database.azure.com;Database=platform;Username=id-<env>-platform-api;SSL Mode=VerifyFull
```

`api.bicep` derives it as `ConnectionStrings__Platform` from the server name, the database and the
API identity, and a preview's names `platform_pr<N>`. It carries no password, because the API
signs in with the API identity's Entra token, so nothing in it is secret. It lives here rather
than in the vault because a preview needs a database name of its own, which one secret in dev's
vault cannot give it.

**One home per key.** A key set in `api.bicep` *and* in the vault resolves to the **vault's** value,
because `AddPlatformConfiguration` appends the Key Vault provider after the environment-variable
provider the host already had. So a stale vault copy makes an edit here appear to do nothing —
remove from the vault when adding here. The connection string is the exception: the API's vault
provider skips `ConnectionStrings--Platform` (`PlatformKeyVaultSecretManager`), so once the release
that carries `ConnectionStrings__Platform` has shipped, a copy left in the vault changes nothing and
deleting it is cleanup. Delete it after that release, not before: the revision running until then
takes its connection string from the vault, and its next restart would find none and fail its
startup probe. A preview built from a branch older than the skip still reads dev's copy, and with it
dev's own database, until that copy is gone.

### The secrets, and what each one fills

Set by hand, once per environment:

```bash
az keyvault secret set --vault-name kv-staging-plat-finobo --name TrustedProxy--Secret --value '…'
```

The name is the contract. The app's Key Vault configuration provider maps a secret named
`Section--Key` onto the configuration key `Section:Key`, so a secret named for what it holds
rather than for the key it fills binds nothing: the revision deploys, answers its probe, and then
fails at the first request that needs it.

| Secret | Configuration key | Bound to |
| --- | --- | --- |
| `TrustedProxy--Secret` | `TrustedProxy:Secret` | `TrustedProxyOptions.Secret` |
| `OnboardingProof--Secret` | `OnboardingProof:Secret` | `OnboardingProofOptions.Secret` |
| `InMobile--ApiKey` | `InMobile:ApiKey` | `InMobileOptions.ApiKey` |
| `Resend--ApiKey` | `Resend:ApiKey` | `ResendOptions.ApiKey` — the mail provider behind the email-change code and the Entra mail router's one-time codes. The router has no vault provider: Container Apps hands it the secret as `Resend__ApiKey`, fetched with the router's own identity. The sender addresses beside it, one `Resend__Senders__<Kind>` per kind of mail, are per-environment non-secrets from `mailSenders` in `modules/shared-app-settings.bicep`, which `api.bicep` and `entra-mail-router.bicep` both set |
| `Raadtilbolig--CognitoClientSecret` | `Raadtilbolig:CognitoClientSecret` | `RaadtilboligOptions.CognitoClientSecret` |
| `Analytics--ProjectToken` | `Analytics:ProjectToken` | `AnalyticsOptions.ProjectToken` — the public token of the one PostHog project every environment shares ([`docs/posthog.md`](../docs/posthog.md)), so the same value in every vault |
| `HubSpot--AccessToken` | `HubSpot:AccessToken` | `HubSpotOptions.AccessToken` — the API's own service key, separate from any MCP key. Dev's and staging's are for the sandbox portal `api.bicep` names in `HubSpot__PortalId`; prod's is for portal `144844872`. Its scopes: `crm.objects.contacts.read`, `crm.objects.contacts.write`, `crm.objects.owners.read`, `analytics.behavioral_events.send` and `oauth`. The owners scope lets the daily consultant sync look up each consultant's owner id. The bank list reads the contact property `beregner_voksen_1_nuvaerende_bank` with `GET crm/properties/2026-03/contacts/...`, which runs on `crm.objects.contacts.read`. `oauth` is for account-info: the API refuses every HubSpot call until it confirms the key belongs to `HubSpot:PortalId`. The key and that confirmation are read once per process, so a rotated key takes effect on the next revision or restart |
| `Meetings--EmailKeySecret` | `Meetings:EmailKeySecret` | `MeetingsOptions.EmailKeySecret` — the key each booking attempt's email is hashed with in `platform.meeting_booking`, so the table never holds the address. A random value of at least 32 characters per environment; rotating it orphans the rows already logged, whose hashes no longer match, so the guard no longer sees the person's `booked` or `unknown` rows and lets them book an overlapping meeting until those rows expire (30 days, or the meeting's day if later) |
| `Sentry--Dsn` | `Sentry:Dsn` | `SentryAspNetCoreOptions.Dsn` |
| `Entra--Customers--GraphCertificate` | `Entra:Customers:GraphCertificate` | `EntraOptions.GraphCertificate` — a **certificate**, not a secret: Key Vault publishes its PFX as a secret of the same name, so the provider hands the API base64 PKCS#12 and the private key is never exported by hand (D148) |

These are required, and a revision missing any of them fails its startup probe while the previous
one keeps serving: `TrustedProxy--Secret`, `OnboardingProof--Secret`, `Meetings--EmailKeySecret` and
`Entra--Customers--GraphCertificate` — the last of those because
it is the credential every Graph call authenticates with, so without it a customer cannot
sign out all devices, change a password or an email address, finish a reset, or have the account a
failed registration left behind deleted. The others —
`InMobile--ApiKey`, `Resend--ApiKey`, `Raadtilbolig--CognitoClientSecret`,
`Analytics--ProjectToken`, `HubSpot--AccessToken` and `Sentry--Dsn` — let the revision start and fail
only the requests that need them: without the Resend key the email change answers 502 rather than
sending nothing quietly, and without the HubSpot key every HubSpot call fails as not configured and
nothing is sent. The
Entra mail router is the exception: without the key, its revision does not start.
The required secrets are the vault's half of
`VaultBackedConfigurationStartupCheck.RequiredKeys`, which also covers
`ConnectionStrings:Platform` and the five `Entra__Customers__*` keys `api.bicep` sets. The check
reads the merged configuration, so it does not care which source a key came from.

**Every environment has its own values** (D181). `OnboardingProof--Secret`, `TrustedProxy--Secret`
and `Meetings--EmailKeySecret` are generated for each environment and never copied from one vault into
another, and prod gets its own when its vault is filled. A preview's API runs pull request code with dev's
API identity, which reads every secret in dev's vault, so a value shared with staging or prod
would be open to any pull request. A preview shares dev's values: it is part of dev, not a fourth
environment.

`VaultSecretNameTests` is what keeps this table honest — it builds each name from the section
constant and the property it binds, so a renamed option turns that test red rather than turning
a deployed revision into one that answers its probe and then cannot serve.

**Never seed a placeholder value.** A vault secret is either real or absent (D111): the startup
check catches a value that is absent, blank, too short or not `https:`, but it has no way to
tell a present, well-formed value from a wrong one.

## Which pipeline runs what

Infrastructure and releases are separate pipelines because they are separate acts, and neither can
do the other's job — that is enforced by which template declares which resource, not by convention.

| Workflow | Trigger | Template | Touches |
| --- | --- | --- | --- |
| by hand, in a shell | a person with Owner | `platform.bicep` | resource groups, the registry, identities, every role assignment |
| by hand, in `pwsh` | a Global Administrator | [`scripts/Grant-MeetingCalendarRights.ps1`](scripts/Grant-MeetingCalendarRights.ps1) | the Graph identity's Graph app roles, its Exchange service principal, its group's scope and its role assignment on it |
| by hand, in a shell | a Global Administrator ([who else may](../docs/setup/entra-tenant-setup.md#preview-callbacks-on-devs-staff-registration)) | none: `az` | `id-dev-platform-redirects` as an owner of dev's staff registration, and its Graph app role |
| [`preview-callbacks.yml`](../.github/workflows/preview-callbacks.yml) | the `preview` label added or removed, or a pull request with it closed or reopened; dispatch from `staging` | none: `az rest` to Graph, as `id-dev-platform-redirects` | the redirect URIs of dev's staff registration: dev's admin app, the local one and every open pull request with the label |
| [`infra-what-if.yml`](../.github/workflows/infra-what-if.yml) | a pull request that touches `bicep/` | `main.bicep`, what-if only | nothing: it shows what `main.bicep` would change in dev, staging and prod in the run summary, as the read-only `id-shared-platform-whatif` |
| [`deploy-infrastructure.yml`](../.github/workflows/deploy-infrastructure.yml) | first in every release, deploying only when `main.bicep`, `modules/`, `params/` or `bicepconfig.json` differ from the commit `main.bicep` last deployed; dispatch, environment dropdown; prod and staging from `staging` | `main.bicep` | log workspace, VNet, vault, Container Apps environment, Postgres, Service Bus, alert action group and the rule that mutes resolved alerts, the database, queue and replica failure alerts |
| [`release-staging.yml`](../.github/workflows/release-staging.yml) | every merge into `staging` whose CI passes and that changes more than docs since prod's release | `main.bicep` when the merge changed it or a file it reads, then `migrate.bicep`, then `api.bicep`, then `web.bicep` and `entra-mail-router.bicep`, then `smoke.bicep` in staging | builds all four images from staging's tip, then the migrations job, the API container app with its CPU and memory alerts, and the web and Entra mail router container apps. Nothing deploys until all four images exist, and web never goes live before its API. Then staging's [smoke job](#the-smoke-job) runs, and the same four digests go to `prod` in the same order once the smoke job passes, if the commit is still staging's tip, and then to `dev`. A failed smoke job or prod release, or a skipped prod, leaves dev unchanged |
| [`rollback.yml`](../.github/workflows/rollback.yml) | dispatch, environment and an earlier release's sha; prod and staging from `staging` | `api.bicep`, then `web.bicep` and `entra-mail-router.bicep` | puts that environment's three apps back on the earlier release's images. Builds nothing and does not migrate, so it works only if the migrations since that release are compatible with it ([rolling back](../docs/build-infra.md#rolling-back)) |
| [`preview-deploy.yml`](../.github/workflows/preview-deploy.yml) | every push to a pull request with the `preview` label, and adding the label | `migrate.bicep`, `api.bicep` and `web.bicep`, each with `pullRequestNumber`, only those the pull request needs | what the pull request changes against `staging`: a web app on dev's API, or an API with upload and invitation queues of their own, a web app on it when web changed, and a database and migrations job when the schema changed. In `dev`, beside dev's own |
| [`preview-cleanup.yml`](../.github/workflows/preview-cleanup.yml) | the pull request closes with the `preview` label, or loses the label; dispatch | none: `az` deletes by name | the same six |

So each environment's **infrastructure** changes only when someone runs it, and each environment's
**running API** corresponds to `staging`'s tip: staging once it is released, prod and then dev once its
smoke job passes, except while a rollback holds. A preview is
named after its pull request and never replaces dev's own apps.

