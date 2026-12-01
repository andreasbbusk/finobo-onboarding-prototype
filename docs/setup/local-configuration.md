# Local configuration for apps/api

What a fresh clone needs filled in before the backend runs locally, and what each gap looks
like if you skip it.

`src/FinoboPlatform.Api/appsettings.Development.json` is **gitignored** and holds everything a
local run needs. Copy it from the tracked `appsettings.Development.example.json`, which has the
same keys with the per-developer ones left empty, and fill in the values below. The product needs
all of them to work end to end. Without the first or the third, the host does not start. Without
any of the others, it starts, and the gap surfaces per request:

| Value | Where it comes from | Left empty |
| ----- | ------------------- | ---------- |
| the `finobo_app` password in `ConnectionStrings:Platform` | you pick it, export it as `FINOBO_APP_PASSWORD`, and let `pnpm dev:infra` set it. [The role's bootstrap](../../apps/api/tools/FinoboPlatform.Migrator/Sql/Bootstrap/0001_platform_roles.sql) deliberately creates the role without one, so no credential is ever versioned | the host fails to start, misleadingly: an empty password selects the access-token login path, and `AccessTokenStartupCheck` fails naming `AZURE_CLIENT_ID` rather than reporting the missing password. A **wrong** password fails differently: `ConnectedRoleStartupCheck` cannot log in as `finobo_app` |
| `TrustedProxy:Secret` | the web's `TRUSTED_PROXY_SECRET` — `dev-trusted-proxy-secret` as `apps/web/.env.example` ships it, which is also what the web falls back to when the variable is unset. In Development it doubles as the onboarding proof secret; see the trap below | the OTP chain fails, and rate limiting keys on the web server's address |
| `Entra:Customers:GraphCertificate` | the dev tenant's Graph credential, as base64 PKCS#12: `az keyvault secret show --vault-name kv-dev-plat-finobo --name Entra--Customers--GraphCertificate --query value -o tsv`. The five non-secrets beside it are the dev tenant's and are already filled in | the host fails to start: in Development, `PlatformIdentityStartup` refuses an `Entra:Customers` section with an empty certificate and names the key and the command above. Without that check every auth endpoint would answer 500, because the Graph credential is built inside the `IIdentityAdministration` singleton they all share. Only presence is checked: a value that is not base64 PKCS#12 still starts, and fails on the first auth request |
| `Raadtilbolig:CognitoClientSecret` | the address provider's secret: `az keyvault secret show --vault-name kv-dev-plat-finobo --name Raadtilbolig--CognitoClientSecret --query value -o tsv`. `CognitoClientId` beside it is the value `bicep/api.bicep` sets everywhere and is already filled in | `/address/search` answers 502, so onboarding stops at its first step |
| `Meetings:EmailKeySecret` | already filled in with a dev-only value: it only keys the hash each booking attempt stores in place of the email | `POST /meetings/book` answers 500 |

`HubSpot:AccessToken` is optional and stays empty: without it the API sends nothing to HubSpot and
logs each call it would have made. The portal beside it is the sandbox's, as dev's. A key there is
the API's own sandbox service key, and the API refuses every HubSpot call until HubSpot confirms the
key belongs to `HubSpot:PortalId`. The key is read once at startup, so
a changed one needs a restart. Without a key, `GET /onboarding/banks` answers 503 until
`platform.bank` holds a list, because the list comes from HubSpot.
**The calculator needs no local setting.** `Calculators:Refinancing` in the tracked
`appsettings.json` carries the whole market: the benchmark rate (4 %), the 80 % lending limit, the
zone uplifts and `UseRaadtilboligRates`, which is `false`, so a local run prices from the configured
rate and never calls Raadtilbolig for it. A missing market setting fails the host at start.
To try live rates, set `Calculators:Refinancing:UseRaadtilboligRates` to `true` in
`appsettings.Development.json`, with the Cognito secret above filled in. If the provider fails,
the configured rate applies and one `Warning` says why ([the provider](../api/reference/raadtilbolig.md)).

**The vault has a firewall.** `kv-dev-plat-finobo` admits the public data plane only from the
addresses in `keyVaultAllowedIpAddresses` in
[`bicep/params/dev.bicepparam`](../../bicep/params/dev.bicepparam), which is the developers' VPN
address list (`developerIpAddresses`). Run the two `az keyvault secret show` commands on the VPN,
after `az login`. Off the VPN they fail with `Forbidden` (`ForbiddenByFirewall`), not with a
missing-secret error.

**The onboarding proof secret has to be the same on both sides, and each side falls back
differently.** In Development the web signs with `ONBOARDING_PROOF_SECRET`, falling back to
`TRUSTED_PROXY_SECRET` and then to `dev-trusted-proxy-secret`
([`apps/web/src/lib/env.ts`](../../apps/web/src/lib/env.ts)). The API verifies with
`OnboardingProof:Secret`, falling back to `TrustedProxy:Secret`
(`PlatformIdentityStartup.ProofSecret`). Leave both proof secrets empty, as the two example
files ship them, and set `TrustedProxy:Secret` to the web's trusted-proxy secret, so both sides
resolve to one value. If you set `OnboardingProof:Secret` alone, the web still signs with its
trusted-proxy secret. The OTP then succeeds, the proof fails verification, and the browser is
bounced back to `/onboarding` while the API logs only 200s.

**The local database is one Postgres container plus the schema runner.**
[`.devcontainer/docker-compose.yml`](../../.devcontainer/docker-compose.yml) declares it on 8422
with a named volume, behind a compose profile, so only `pnpm dev:infra` and the devcontainer's
`post-start.sh` raise it. [`scripts/local-database.sh`](../../scripts/local-database.sh) then
connects as the image's superuser `postgres`, applies the schema with the runner, seeds the
development service token and the stub's two consultants, sets `finobo_app`'s password from
`FINOBO_APP_PASSWORD`, and rewrites [`docs/database-erd.md`](../database-erd.md) from that
database. **Export that variable, or the script stops and says so.** `pnpm dev:reset` removes the volume, so the
role loses its password every time, and any value the script could fall back to would be a
committed credential.

**A second local database beside the first** (on a shared machine, or while 8422 is taken) takes
three variables. The compose file and `local-database.sh` both read them:

| Variable | Default | Moves |
| -------- | ------- | ----- |
| `FINOBO_DB_PORT` | `8422` | the loopback port the container publishes and the script's migrator connects to |
| `FINOBO_DB_CONTAINER` | `finobo-postgres` | the container name, which the script `docker exec`s into |
| `COMPOSE_PROJECT_NAME` | `devcontainer` | Compose's own variable. Without it the second copy is the same project's `postgres` service, so `up` **replaces** the first container and reuses its data volume |

Export all three for `pnpm dev:infra`, `pnpm dev:infra:down` and `pnpm dev:reset` alike, and
change `Port=` in `ConnectionStrings:Platform` to match. The devcontainer forwards only the
default port.

**There is no database console and no mail catcher.** Reach the database with
`docker exec -it finobo-postgres psql --username postgres`. Read a mailed code off the log rather
than an inbox. With `Resend:ApiKey` left empty, as the example file ships it,
[`AddPlatformEmail`](../../apps/api/src/FinoboPlatform.Email/PlatformEmailStartup.cs)
registers the logging stand-in in Development. It writes the subject and body, and deliberately
no recipient, instead of sending.

**Local development reads no Key Vault, by decision** (René). The Azure environments pass the
vault address as `KeyVault__Uri`, and `PlatformConfigurationStartup` registers the provider
only where that key is set. On a developer machine the key is absent, so no provider is
registered and no network call is made. **Do not set it locally.** A build with `KeyVault__Uri`
set fails with a `TimeoutException` unless the vault is reachable and `az login` is current
([why](../api/reference/toolchain.md#the-build-starts-the-host)).

**The vault startup check sits behind a different gate from the provider.** The provider is
registered where a vault address is set **and** the environment is not `Test`. The check is
registered wherever the address is set, `Test` included, so that suppressing the network in the
suite does not suppress the assertion. It asserts that the required values are present
(including the five `Entra:Customers` non-secrets `api.bicep` sets), that the proof secret is
long enough, and that provider URLs are `https`. It runs in `Host.StartAsync`, so a misconfigured
revision fails its startup probe and the previous one keeps serving.

`Properties/launchSettings.json` is tracked, so nothing local belongs in it. Besides
`applicationUrl` (`http://localhost:4001`, the only place that port is configured), it carries
`ASPNETCORE_ENVIRONMENT`, the one value that cannot move into `appsettings.Development.json`,
because host configuration reads it to decide which `appsettings.{Environment}.json` loads. A
key set in both resolves from the launch profile, never from the JSON
([why](../api/reference/toolchain.md#configuration-sources-and-test-hosts)).

**Pin every new test host to `PlatformEnvironments.Test`.** An unpinned
`WebApplicationFactory<Program>` reads `appsettings.Development.json`, and then passes or fails
on whether the developer's database is up. Do not export a connection string as a shell
variable instead: it reaches the build-time host, and `dotnet build` then fails whenever that
database is down.
