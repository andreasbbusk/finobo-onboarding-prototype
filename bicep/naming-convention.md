# Naming convention

What to call a new Azure resource in this directory. Every name is derived in
[`modules/naming.bicep`](modules/naming.bicep) — nothing is typed into a parameter file, so adding a
resource means adding a line there rather than agreeing a string.

```
<abbreviation>-<environment>-<workload>[-<qualifier>]
```

`<workload>` is `platform`. `<environment>` is `dev`, `staging` or `prod` — constrained as a union
type, so a fourth environment is a compile error rather than a new resource. The environment sits
immediately after the abbreviation so that it is always in the same place, which is the whole point
of the ordering. `<qualifier>` is only for resources that need telling apart from a sibling of the
same type, and it goes **last** — putting it earlier would displace the environment.

Abbreviations are the Azure CAF resource-abbreviation list.

## Per resource type

Lengths are the **longest** of the three environments, which is always `staging`; a preview's
are at the highest pull request number it takes, 99999. Limits and
character sets are transcribed from
[Azure resource naming rules](https://learn.microsoft.com/azure/azure-resource-manager/management/resource-name-rules).

| Resource | Abbr. | Example (staging) | Len | Limit | Spare | Legal characters |
| --- | --- | --- | --- | --- | --- | --- |
| Resource group | `rg` | `rg-staging-platform` | 19 | 1-90 | 71 | letters, digits, `_-.()`; not ending in `.` |
| Resource group (shared) | `rg` | `rg-shared-platform` | 18 | 1-90 | 72 | as above |
| Virtual network | `vnet` | `vnet-staging-platform` | 21 | 2-64 | 43 | alphanumerics, `_`, `.`, `-` |
| Subnet | `snet` | `snet-container-apps` | 19 | 1-80 | 61 | alphanumerics, `_`, `.`, `-` |
| Log Analytics workspace | `log` | `log-staging-platform` | 20 | 4-63 | 43 | alphanumerics and `-`; start and end alphanumeric |
| Key Vault | `kv` | `kv-staging-plat-finobo` | 22 | **3-24** | **2** | alphanumerics and `-`; start with a letter; end alphanumeric; no `--` |
| Container Apps environment | `cae` | `cae-staging-platform` | 20 | *undocumented* | ? | pattern `^[-\w\._\(\)]+$`, from the ARM contract |
| Container app | `ca` | `ca-staging-platform-api` | 23 | 2-32 | 9 | lowercase letters, digits, `-`; start with a letter; end alphanumeric |
| Container apps job | `caj` | `caj-staging-platform-migrate` | 28 | 2-32 | **4** | lowercase letters, digits, `-`; start with a letter; end alphanumeric |
| Container app (Entra mail router) | `ca` | `ca-staging-platform-mail` | 24 | 2-32 | 8 | as for a container app; kept short so the Application ID URI stays under 120 characters |
| Managed certificate | `cert` | `cert-staging-platform-mail` | 26 | *undocumented* | ? | the contract gives no pattern; unique within the Container Apps environment; the qualifier names the app (`web`, `api`, `mail`) |
| Container app (preview) | `ca` | `ca-dev-platform-pr366-api` | 27 | 2-32 | 5 | as for a container app; the longest is at pull request 99999 |
| Container apps job (preview) | `caj` | `caj-dev-platform-pr366-migrate` | 32 | 2-32 | **0** | as for a job; the longest is at pull request 99999 |
| Private endpoint | `pep` | `pep-staging-platform-kv` | 23 | 2-64 | 41 | alphanumerics, `_`, `.`, `-` |
| PostgreSQL flexible server | `psql` | `psql-staging-platform-finobo` | 28 | 3-63 | 35 | lowercase letters, digits, `-`; start with a letter; end alphanumeric; **globally unique** |
| Service Bus namespace | `sbns` | `sbns-staging-platform-finobo` | 28 | 6-50 | 22 | alphanumerics and `-`; start with a letter; end with a letter or digit; **globally unique** |
| Service Bus queue | `sbq` | `sbq-hubspot-upload` | 18 | 1-260 | 242 | alphanumerics, `.`, `-`, `_`, `/`; start and end alphanumeric |
| Service Bus queue (preview) | `sbq` | `sbq-hubspot-upload-pr366` | 26 | 1-260 | 234 | as for a queue; the longest is at pull request 99999 |
| Action group | `ag` | `ag-staging-platform` | 19 | 1-260 | 241 | anything but `:<>+/&%\?\|` and control characters; not ending in a space or `.` |
| Alert processing rule | `apr` | `apr-staging-platform-mute-resolved` | 34 | 1-260 | 226 | anything but `<>*%{}&:\?+/#\|` and control characters; not ending in a space or `.` |
| Metric alert rule | `alert` | `alert-staging-platform-postgres-cpu-credits-low` | 47 | 1-260 | 213 | anything but `*#&+:<>?@%{}\/\|` and control characters; not ending in a space or `.` |
| Log search alert rule | `alert` | `alert-staging-platform-mail-replica-failures` | 44 | 1-260 | 216 | anything but `#<>%&:\?/{}*`, from the ARM contract's pattern |
| Managed identity | `id` | `id-staging-platform-migrator` | 28 | 3-128 | 100 | alphanumerics, `-`, `_`; start with a letter or digit |
| Container registry | `cr` | `crplatformfinobo` | 16 | **5-50** | 34 | **alphanumerics only** |

**Key Vault is the tightest of the environment names: 22 of 24, two characters spare.** That is the
number to check first when adding anything, and the **Container Apps job is second at 28 of 32**.
Those are the two limits in this directory that the convention has had to bend around or watch; a
preview's job sits exactly at 32, which is where the pull request number's ceiling comes from.
Container Apps environments have no documented length limit — neither the naming-rules page nor the ARM contract
states one; the contract gives a character pattern only.

`caj` is **not** on the CAF abbreviation list, which has `ca` for Container Apps and no entry for
jobs. It is this repository's extension, chosen so a job cannot be mistaken for the app beside it in
a resource list. A job and a container app are different ARM types, so `ca-dev-platform-migrate`
would not have collided — it would only have read as an app.

`cert` is **not** on the CAF abbreviation list, which has no entry for a Container Apps managed
certificate. It is this repository's extension, for the apps' custom hostnames.

`alert` is **not** on the CAF abbreviation list either, which names action groups (`ag`) and alert
processing rules (`apr`) but not a metric or log search alert rule. It is this repository's
extension. The qualifier says what to act on: what the alert watches and, for a threshold alert,
which way it was crossed (`-high`, `-low`), otherwise the condition itself (`-dead-letters`,
`-not-draining`, `-replica-failures`).

An action group also has a short name, shown in its notifications and capped at 12 characters.
It is not a resource name. `naming.bicep` builds it as the vault does, `plat-<environment>`, so
staging's `plat-staging` is exactly 12.

Four kinds of name do not follow the pattern for reasons that are not Azure limits. **Subnets** are
named for what they carry, not for an environment: a subnet name is unique only inside its VNet and
there is one VNet per environment, so the environment segment would be repeating what the parent
already says. The **Service Bus queue** is named the same way, its parent being the environment's
one namespace. The **private DNS zones** (`privatelink.vaultcore.azure.net`,
`privatelink.postgres.database.azure.com`) are not in the table at all: they are fixed names Azure
requires verbatim, not names this convention chooses. The **database inside the server** is called `platform` — the workload alone, with no
abbreviation and no environment, because the server it lives in already carries both and it is not
an Azure resource. A preview's database is `platform_pr<N>`, 16 characters at most against Postgres's
63, with an underscore so the SQL that names it needs no quoting.

## Four places the pattern bends

The first two are Azure's constraints and not preferences — the service rejects the compliant name.
The third is the topology's: the resource genuinely has no environment. The fourth is a qualifier
that has to fit a 32-character limit.

**The registry takes no hyphens and no environment.** `crplatformfinobo`. The registry namespace
accepts alphanumerics only, so the separators cannot be there. It carries no environment because
there is one registry shared by all three — promotion means staging and prod run the identical
image, and three registries would make "the same tag" mean three different artifacts.

**The vaults abbreviate the workload.** `kv-staging-plat-finobo`, not `kv-staging-platform-finobo`.
Key Vault's limit is 24 characters against 64-128 for everything else. Unabbreviated the name is
19 + `len(environment)`: 22 for dev and 23 for prod, but **26 for staging — two over**. Truncating
the workload to four characters gives 15 + `len(environment)`: 18, 22 and 19. The workload is
abbreviated rather than the environment because the environment names are the part of the convention
that has to stay scannable, and because it keeps all three vaults the same shape instead of making
staging the exception. `naming.bicep` uses `take(workload, 4)`, so the name stays derived from the
workload rather than being a second literal.

**`shared` stands in the environment slot.** `rg-shared-platform`, for the resource group holding the
registry and the managed identities (deploy, api, web, mail, migrator and graph for each environment).
Nothing in Azure forces this one: the resource group would
accept `rg-platform` at 11 characters. It is that the contents are shared across all three
environments, so no environment name is true, and `shared` keeps the three-segment shape rather than
leaving one name in the directory with two segments.

**A pull request preview writes `pr<N>` as one qualifier, with no hyphen inside it.**
`previewResourceNames` in `naming.bicep` names what a preview adds to dev:
`ca-dev-platform-pr366-api`, `ca-dev-platform-pr366-web`, `caj-dev-platform-pr366-migrate`, the
queue `sbq-hubspot-upload-pr366` in dev's namespace and the database `platform_pr366`. `dev` stays
in the environment slot, because previews live only in dev and use its environment, vault and
server, and the qualifier goes last as it does everywhere else.
`pr-366` would read better, but the job name would then be 33 characters at a five-digit number, so
the hyphen is dropped and the number is capped at 99999 (`PullRequestNumber` in `naming.bicep`).

## All four globally unique names carry the company

Key Vault, Container Registry, PostgreSQL flexible server and Service Bus namespace names are unique
across **all of Azure**, not within a resource group, so `platform` alone is not a name anyone else
would have left untaken. All four therefore end with `finobo`. Every other name here is scoped to a
resource group, a VNet or a namespace and needs no such token.

The server is the one where that was not a precaution. A flexible server's name is its DNS label
under `postgres.database.azure.com`, and `psql-dev-platform` is **already taken**
(`checkNameAvailability` answers `AlreadyExists`), while `psql-staging-platform` and
`psql-prod-platform` happened to be free. Two of three names being available is the shape of a
coincidence, not of a convention, which is why the token is on all three.

## No region in any name

Names carry no region code. The only place a region is named is the `location` parameter, which
`main.bicep` takes from `resourceGroup().location`.

The consequence, stated so it is not rediscovered: **a second region would collide with the first.**
`rg-dev-platform` in West Europe and `rg-dev-platform` in, say, North Europe are the same name in the
same subscription, and the four globally unique names would collide outright. That is accepted while
the platform is single-region — West Europe, for the EU data-residency requirement — and going
multi-region means putting a region segment back into `naming.bicep`, which is one function and a
rename of every resource.

## Not governed by this document

- **Container image repository paths** — `containerImageRepository` in `api.bicep`, `web.bicep`,
  `migrate.bicep` and `entra-mail-router.bicep` is a path *inside* the registry (`finobo/api`,
  `finobo/web`, `finobo/migrator`, `finobo/entra-mail-router`), not an Azure resource name. Nothing above constrains it, and it is
  deliberately left as it is: every release pushes and pulls these paths, so renaming one moves
  where the images live for no gain.
- **GitHub repository and environment names** — owned by GitHub, and the federated credential
  subject depends on the environment names matching exactly.
- **Kubernetes-style DNS labels inside a container app** — revision and ingress hostnames are
  derived by Azure from the container app's name rather than chosen here.
