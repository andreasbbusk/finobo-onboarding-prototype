# Entra tenant setup

How to create a Microsoft Entra External ID tenant for Finobo customers, register the two
applications the API needs, give the API its Graph certificate, and point the tenant's one-time
codes at the Entra mail router. Dev, staging and prod each have
a tenant, and this is how one is made. What the API does with the tenant is
in [`docs/api/shared/entra.md`](../api/shared/entra.md).

The tenant sits beside the workforce tenant `8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14`
(`finobo.dk`), in subscription `b978c622-abd8-40ec-8e67-3300b9e5e410`, West Europe. Each step
cites the Microsoft Learn page it follows.

## 1. Before you start

| You need | Why |
| -------- | --- |
| **Tenant Creator** in the workforce directory | to create an external tenant ([create an external tenant](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-create-external-tenant-portal)) |
| **Contributor** on the subscription or the target resource group | to link the tenant to a subscription for billing ([pricing](https://learn.microsoft.com/en-us/entra/external-id/external-identities-pricing)) |
| `Microsoft.AzureActiveDirectory` registered on the subscription | the tenant is an ARM resource of that provider; a Bicep deployment registers it automatically |
| **Cloud Application Administrator** in the new tenant | for every admin consent below |

External ID bills on monthly active users. Read the free allowance on
[the pricing page](https://aka.ms/ExternalIDPricing) rather than budgeting from memory.

```bash
az login --tenant 8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14
az account set --subscription b978c622-abd8-40ec-8e67-3300b9e5e410
az provider show -n Microsoft.AzureActiveDirectory --query registrationState -o tsv
```

## 2. Create the tenant

**The name and the data location are permanent.** The ARM resource name (alphanumeric, at
most 26 characters) becomes `<name>.onmicrosoft.com` and the sign-in host
`<name>.ciamlogin.com`, and neither can be renamed. The location is one of `United States`,
`Europe`, `Asia Pacific`, `Australia`: pick **`Europe`**. Use `finobocustomersprod` for prod;
dev and staging use `finobocustomersdev` and `finobocustomersstaging`
([ciamDirectories](https://learn.microsoft.com/en-us/azure/templates/microsoft.azureactivedirectory/ciamdirectories)).

**Link it to `rg-shared-platform`**, location `westeurope`. The linked resource is the tenant's
billing anchor, not an environment resource. `rg-shared-platform` is deployed once by
`platform.bicep` and never torn down, whereas an environment's resource group may be deleted
and recreated, and Learn does not say what deleting the `ciamDirectories` resource does to the
directory.

In the portal: **Entra ID > Overview > Manage tenants > Create > External**, then Basics
(tenant name, domain name, country Denmark) and the subscription and resource group. It takes
up to 30 minutes. Read the tenant ID and primary domain back from the tenant overview.

## 3. The user flow

Switch to the new tenant. **External Identities > User flows > New user flow**, named
`SignUpSignIn`, identity provider **Email Accounts > Email with password**
([user flow](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-user-flow-sign-up-sign-in-customers)).

- **Collect Display Name, Given Name and Surname, all optional.** Native-authentication
  sign-up silently ignores any attribute the flow does not collect, and a *required* attribute
  would come back as an `attributes_required` answer the API has no handler for. The API also
  writes the three names through Graph after sign-up (D173), so the directory is right either
  way.
- **Keep everything else out of the directory.** CPR, address, income, loan and calculator
  data live behind the API. Custom attributes would live in `b2c-extensions-app`, which must
  never be deleted.
- **Branding and languages do not apply.** They style the browser-delegated pages, and native
  authentication renders its own UI in `apps/web`.

## 4. Register the API: `finobo-api-customers`

**App registrations > New registration**, single tenant, no redirect URI: a web API signs
nobody in interactively
([expose an API](https://learn.microsoft.com/en-us/entra/identity-platform/quickstart-configure-app-expose-web-apis)).

1. **Expose an API**: keep the default Application ID URI `api://<client-id>` and add the
   scope **`Finobo.ReadWrite`**, consentable by admins and users. The API derives
   `api://{ClientId}/Finobo.ReadWrite` itself, so the scope name is part of the code.
2. **Manifest**: make sure `requestedAccessTokenVersion` is `2`, as dev's and staging's are.
   A v2 token's `aud` is the bare client id, which is what the API validates.
3. Assign an **Owner**, or the API does not appear under **My APIs** in step 5.

## 5. Register the customer client: `finobo-web-customers`

This is the public client the API acts as when it calls native authentication on a customer's
behalf. **App registrations > New registration**, single tenant.

1. **Authentication > Advanced settings**: **Enable the following mobile and desktop flows**
   = Yes, and **Enable native authentication** = Yes
   ([native authentication](https://learn.microsoft.com/en-us/entra/identity-platform/concept-native-authentication)).
   No redirect URI is needed: the API never falls back to browser-delegated sign-in, and
   staging's registration has none.
2. **API permissions > Add a permission > My APIs > `finobo-api-customers`** > `Finobo.ReadWrite`,
   then **Grant admin consent**. Customers of an external tenant cannot consent for themselves.
3. **External Identities > User flows > `SignUpSignIn` > Applications > Add application**, and
   add this registration. An app belongs to exactly one flow.

Native authentication has no CORS support, so a browser cannot call it directly
([CORS](https://learn.microsoft.com/en-us/entra/identity-platform/how-to-native-authentication-cors-solution-production-environment)).
The API is that hop, so no Front Door or proxy is needed.

## 6. The API's Graph certificate

The API calls Graph in the external tenant to revoke sessions, set a password or an address,
delete an account and write a name. Its managed identity lives in the workforce tenant and
cannot hold application permissions in the external one, so the credential is a certificate,
created inside Key Vault, with only its public half uploaded to `finobo-api-customers` (D148).
The API reads the PFX, private key included, through the vault secret of the same name; see
[the secrets table](../../bicep/README.md#the-secrets-and-what-each-one-fills).

**First, the vault role.** Creating and downloading a certificate needs Key Vault Certificates
Officer, which `bicep/modules/environment-role-assignments.bicep` grants the Platform
Developers group on each environment's resource group. Until a `platform.bicep` run has
applied it, the create is refused with `ForbiddenByRbac`.

```bash
vault=kv-prod-plat-finobo   # kv-dev-plat-finobo, kv-staging-plat-finobo

# 1. Create it inside the vault: self-signed, 12 months, only the subject changed.
az keyvault certificate create --vault-name "$vault" \
  --name Entra--Customers--GraphCertificate \
  --policy "$(az keyvault certificate get-default-policy \
             | sed 's/CN=CLIGetDefaultPolicy/CN=finobo-api-customers-graph/')"

# 2. Download the public half only; the .cer carries no private key.
az keyvault certificate download --vault-name "$vault" \
  --name Entra--Customers--GraphCertificate --encoding DER \
  --file finobo-api-customers-graph.cer

# 3. Read the thumbprint and expiry for the record.
az keyvault certificate show --vault-name "$vault" \
  --name Entra--Customers--GraphCertificate \
  --query "{thumbprint:x509ThumbprintHex, expires:attributes.expires}" -o jsonc
```

Then, in the external tenant: **App registrations > `finobo-api-customers` > Certificates &
secrets > Upload certificate**, with the `.cer` from step 2. Under **API permissions > Microsoft
Graph > Application permissions**, add **`User.ReadWrite.All`** and
**`User-PasswordProfile.ReadWrite.All`** (a `passwordProfile` write needs the second; the first
covers `revokeSignInSessions`), and **Grant admin consent**.

A brand-new tenant may have no Microsoft Graph service principal, and then **Grant admin consent**
fails with "your organization does not have a subscription (or service principal) for ... Microsoft
Graph". Create it signed in to the external tenant as an account homed there
(`az login --tenant <tenant id> --allow-no-subscriptions`), then consent again:
`az ad sp create --id 00000003-0000-0000-c000-000000000000`.

**Rotation breaks Graph unless someone acts.** Key Vault renews the certificate on its own at
80 % of its lifetime, but the registration keeps the old public key until someone uploads the
new one, and every Graph call fails from the renewal onwards. Upload the renewed `.cer` by hand
from the renewal notice, or automate it with a Graph `addKey` call driven by the vault's
near-expiry event.

**Prove the certificate app-only before relying on it**, for a new tenant or after a rotation:

```bash
(
  set -e; umask 077
  workDir=$(mktemp -d); trap 'rm -rf "$workDir"' EXIT
  az keyvault secret download --vault-name "$vault" \
    --name Entra--Customers--GraphCertificate --encoding base64 --file "$workDir/cert.pfx"   # writes the decoded PFX
  openssl pkcs12 -in "$workDir/cert.pfx" -out "$workDir/cert.pem" -nodes -passin pass:
  export AZURE_CONFIG_DIR="$workDir/az"   # keeps your own az login untouched
  az login --service-principal -u <finobo-api-customers app id> --tenant <tenant id> \
    --certificate "$workDir/cert.pem" --allow-no-subscriptions -o none
  graphUrl=https://graph.microsoft.com/v1.0 throwawayUserId=<throwaway user id>
  az rest --method get --url "$graphUrl/users?\$top=1" -o none
  az rest --method post --url "$graphUrl/users/$throwawayUserId/revokeSignInSessions" -o none
  az rest --method patch --url "$graphUrl/users/$throwawayUserId" -o none \
    --body "{ \"passwordProfile\": {
    \"password\": \"$(openssl rand -base64 24)\", \"forceChangePasswordNextSignIn\": false } }"
  az rest --method delete --url "$graphUrl/users/$throwawayUserId" -o none
)
```

Create the throwaway user in the portal beforehand: a `DELETE` within a second of a Graph create
answered 404 (replication), while the same delete minutes later worked. This is the only check that
exercises the app-only permissions rather than the API's own delegated calls.

## 7. Configure the API

Put the five non-secret values in `bicep/modules/entra-customers.bicep` under the environment's
`entraCustomers` entry, which `api.bicep` and `entra-mail-router.bicep` both read: `instance` (`https://<name>.ciamlogin.com/`, trailing slash included), `tenantId`,
`clientId` (`finobo-api-customers`), `domain` (`<name>.onmicrosoft.com`) and `nativeClientId`
(`finobo-web-customers`). The certificate is already in the vault. A revision without any of
the six refuses to start.

Then mint a real token and read its `iss` and `aud` before trusting the setup. The issuer is
`https://<tenant-id>.ciamlogin.com/<tenant-id>/v2.0`, tenant GUID as host and no trailing
slash, whatever Learn writes; `Microsoft.Identity.Web` reads it from the metadata document:

```bash
curl -s "https://<name>.ciamlogin.com/<tenant-id>/v2.0/.well-known/openid-configuration" \
  | jq '{issuer, jwks_uri, token_endpoint}'
```

## 8. Test users

Sign up through the app with an inbox you can read, such as a plus address on your own mailbox.
Where the listener of [section 9](#9-the-custom-email-provider) is active, the Entra mail router
mails the code through Resend; where it is not, Microsoft mails it. `delivered@resend.dev` suits
only the email-change code, which the API sends through Resend. An admin can also create a customer
under **Entra ID > Users > New user > Create new external user**, or over Graph ([create
user](https://learn.microsoft.com/en-us/graph/api/user-post-users), example 3), with
`"passwordPolicies": "DisablePasswordExpiration"`, which a local-account identity requires. An
admin-created address counts as unverified: email verification is a property of self-service
sign-up.

## 9. The custom email provider

Without a custom email provider, the tenant mails sign-up and password-reset codes itself. With one
it posts the address and the code to an HTTPS endpoint instead, and stops mailing (D185). The
endpoint is the Entra mail router, `apps/api/src/FinoboPlatform.EntraMailRouter`, in its own
container app. How it checks and mails is in
[`email.md`](../api/shared/email.md#the-entra-mail-router). Microsoft's guide is [configure a custom
email
provider](https://learn.microsoft.com/en-us/entra/identity-platform/custom-extension-email-otp-get-started).

Three objects in the tenant make it work. An **app registration**, `finobo-entra-mail-router`, is what
Entra gets a token for when it calls the router. A **custom authentication extension** names the
router's URL and that registration. A **listener** says which sign-ins trigger the extension.

```mermaid
sequenceDiagram
    participant API as The API, native authentication
    participant Tenant as Customer tenant
    participant Router as Entra mail router
    API->>Tenant: start a sign-up or a reset, or ask for a resend
    Tenant->>Tenant: the listener matches and picks the extension
    Tenant->>Router: POST /otp-send with the address and the code, bearer token for finobo-entra-mail-router
    Router->>Router: check issuer, audience, azp and the payload's tenantId
    Router->>Router: mail the code through Resend
    Router-->>Tenant: 200 with continueWithDefaultBehavior
    Note over Tenant: Microsoft sends no mail of its own
```

**The router mails the code through Resend.** It checks the call, logs the fields that are not
secret, sends the code and answers success, or a 5xx when the send fails or the address is over
its cap. While the listener exists, every dev code comes from the router, and local runs, dev and
every preview share that tenant. There is no fallback to Microsoft's mail: if the router fails,
Entra sends no code.

The spike on dev, on 2026-10-08, showed that Entra calls the router for native authentication, which
is all the API uses: for a password reset, a sign-up and a new code during sign-up, Microsoft's own
mail stopped each time. A new code during reset was not tested (PLAT-474). The extension works when
assigned to `finobo-web-customers`, the app the API signs in through; assigned to the router's own
registration first, Entra sent its own mail. The payloads are in [the
callout](../api/reference/entra-otp-send-callout.md).

Do dev first. Sign in as the tenant's Global Administrator, as in sections 4 to 6; Microsoft asks
for at least Application Administrator and Authentication Administrator. The Graph requests below
run in [Graph Explorer](https://developer.microsoft.com/graph/graph-explorer), signed in with an
account whose home tenant is the external tenant, after consenting to
`CustomAuthenticationExtension.ReadWrite.All` and `EventListener.ReadWrite.All` under **Modify
permissions**.

### 9.1 Find the router's host

The registration's App ID URI and the extension's target URL both name the router's host, so you
need it before the first deploy. Where `customHostnames.entraMailRouter` in
`bicep/modules/custom-hostnames.bicep` sets a custom hostname, that is the host:
`mail-router.beta.finobo.dk` on staging and `mail-router.finobo.dk` on prod. Otherwise the host is
generated from the app's name and the Container Apps environment's default domain, as on dev:
`ca-dev-platform-mail.<default domain>`.

Staging needs its custom hostname: its generated host makes an App ID URI of 123 characters, and
Entra refuses 120 or more. A custom hostname also outlives the environment. A recreated
environment gets a new default domain, Entra keeps the old host in two places, and mail stops.

Both values a custom hostname needs come from the environment. The commands only read:

```bash
az containerapp env show -g rg-staging-platform -n cae-staging-platform --query \
  '{defaultDomain: properties.defaultDomain, verificationId: properties.customDomainConfiguration.customDomainVerificationId}'

# the generated host, read back from a deployed router; a custom hostname's CNAME points here:
az containerapp show -g rg-staging-platform -n ca-staging-platform-mail \
  --query properties.configuration.ingress.fqdn -o tsv
```

The DNS for `finobo.dk` is on Cloudflare and is edited by hand, outside this repository. Add these
records before the release that first carries the hostname; staging's are shown, and prod's swap
in `mail-router`, `asuid.mail-router` and prod's values:

| Type | Name | Value | Why |
| ---- | ---- | ----- | --- |
| CNAME | `mail-router.beta` | `ca-staging-platform-mail.<defaultDomain>`, **DNS only** | Points the hostname at the app. A CNAME through anything in between, Cloudflare's proxy included, blocks the certificate's issue and its renewal |
| TXT | `asuid.mail-router.beta` | `verificationId` | Proves the domain is ours, so Container Apps lets the app carry the hostname |

- **`*.finobo.dk` is a proxied wildcard**, so the hostname answers with Cloudflare addresses before
  its CNAME exists. An answer from `dig` proves nothing; look for the CNAME itself. The explicit
  record overrides the wildcard for that name, and unlike the wildcard it must be DNS only.
- **CAA**: DigiCert issues the managed certificate, so a CAA set that applies to the hostname must
  include `0 issue "digicert.com"`, or issue and renewal fail. Check each parent of the hostname,
  not only the apex: a parent that is a CNAME counts with its target's set. Neither `finobo.dk`
  nor `beta.finobo.dk` had a CAA set on 2026-10-13, so both hostnames are clear. `beta.finobo.dk`
  must not become a CNAME again (it pointed at Vercel until 2026-10-13): that puts the target's CAA
  set in the path of every `*.beta.finobo.dk` hostname, and DigiCert stops issuing and renewing.

The release then adds the hostname, has Container Apps issue a free managed certificate for it, and
binds it ([custom domains and managed
certificates](https://learn.microsoft.com/en-us/azure/container-apps/custom-domains-managed-certificates)).
Its health check calls `https://<host>/health`, so a green release has proved the records and the
certificate.

The target URL is `https://<host>/otp-send`.

### 9.2 Register `finobo-entra-mail-router`

**App registrations > New registration**, named `finobo-entra-mail-router`, single tenant, no redirect
URI. Note its **Application (client) ID**.

1. **Expose an API > Application ID URI > Add**: `api://<host>/<client-id>`, exactly, with the
   host from 9.1; on staging that is `api://mail-router.beta.finobo.dk/<client-id>`. Entra
   refuses an extension whose resource is not `api://{fully qualified domain name}/{appid}`
   (error 1003014), or whose host differs from the target URL's (1003015)
   ([troubleshooting](https://learn.microsoft.com/en-us/entra/identity-platform/custom-extension-troubleshoot)).
   Entra also refuses an Application ID URI of 120 characters or more; the deploy fails before that,
   and the release summary prints the URI to enter.
2. **Manifest**: `requestedAccessTokenVersion` is `2`. A v2 token's `aud` is the bare client id
   and its `azp` names the caller, which is what the router checks.
3. **API permissions > Add a permission > Microsoft Graph > Application permissions**: the
   permission with id `214e810f-fda8-4fd7-a475-29461495eb00`. The troubleshooting page names it
   `CustomAuthenticationExtensions.Receive.Payload`, and the guide describes it as *Receive custom
   authentication extension HTTP requests*. Then **Grant admin consent**. Without consent the call
   fails with 1003021.

Steps 1 to 3 as one Graph request, from the guide, with the registration's **object** id:

```http
PATCH https://graph.microsoft.com/v1.0/applications/<object-id>

{
  "identifierUris": ["api://<host>/<client-id>"],
  "api": { "requestedAccessTokenVersion": 2 },
  "requiredResourceAccess": [{
    "resourceAppId": "00000003-0000-0000-c000-000000000000",
    "resourceAccess": [{ "id": "214e810f-fda8-4fd7-a475-29461495eb00", "type": "Role" }]
  }]
}
```

Admin consent is still a separate click.

### 9.3 Configure and release the router

Put the client id in `bicep/entra-mail-router.bicep`, under the environment in `mailRouterClientIds`.
Bicep derives the App ID URI the router accepts from the same host, so it matches 9.2. The tenant
id and sign-in host come from `entraCustomers`. **A blank client id makes the revision refuse to
start**, so release only after this edit.

The router also refuses to start without `Resend--ApiKey` in the environment's vault. It has no
vault provider: Container Apps reads the secret with the router's own identity and hands it over as
`Resend__ApiKey`, so the secret must exist before the release. The sender addresses are not
secrets. Bicep sets them from `mailSenders` in `modules/shared-app-settings.bicep`, the same
source as the API's. The secrets table is in [`bicep/README.md`](../../bicep/README.md).

No environment needs a dispatch. `release-staging` runs once CI passes on a push to `staging` (a
[docs-only merge](../build-infra.md#continuous-deployment) releases nothing) and ships the
router from the same commit, right after the API, to staging, then to prod, then to dev. A blank client
id fails that environment's `deploy-entra-mail-router` job and marks the run failed; its API is already
deployed by then. A staging failure leaves prod on its previous release, because the same run promotes
the router staging ran to prod only after staging's smoke job passes, and dev too, because dev starts
only after prod is released. A smoke or prod failure leaves dev unchanged as well.

The run summary prints the extension's target URL. Then check:

```bash
curl -s https://<host>/health                     # {"status":"ok"}
curl -s -o /dev/null -w '%{http_code}\n' -X POST \
  -H 'Content-Type: application/json' -d '{}' https://<host>/otp-send   # 401
```

### 9.4 Create the custom authentication extension

**Entra ID > Enterprise applications > Custom authentication extensions > Create a custom
extension**:

- **Basics**: event type **EmailOtpSend**.
- **Endpoint Configuration**: Name `finobo-entra-mail-router`, Target Url `https://<host>/otp-send`, and a
  description.
- **API Authentication**: pick the existing `finobo-entra-mail-router` registration. Microsoft's guide
  shows only **Create new app registration**. If the tab offers nothing else, cancel and use the
  Graph request below: a new registration would have a client id the router does not accept.
- **Applications**: pick `finobo-web-customers`. This creates the listener (9.6). In the spike,
  an extension assigned to the router's own registration left Entra mailing the codes itself;
  assigned to `finobo-web-customers`, the router got the calls.
- **Review**: note the extension's id, then **Create**.

The same through Graph, with the timeout of 9.5 included. The guide creates it on beta; v1.0
publishes the same resource:

```http
POST https://graph.microsoft.com/beta/identity/customAuthenticationExtensions

{
  "@odata.type": "#microsoft.graph.onOtpSendCustomExtension",
  "displayName": "finobo-entra-mail-router",
  "description": "Sends one-time codes through the Entra mail router.",
  "endpointConfiguration": {
    "@odata.type": "#microsoft.graph.httpRequestEndpoint",
    "targetUrl": "https://<host>/otp-send"
  },
  "authenticationConfiguration": {
    "@odata.type": "#microsoft.graph.azureAdTokenAuthentication",
    "resourceId": "api://<host>/<client-id>"
  },
  "clientConfiguration": { "timeoutInMilliseconds": 2000, "maximumRetries": 1 }
}
```

### 9.5 Timeout and retries

Not yet done on dev.

Entra waits between 200 and 2000 ms and retries at most once
([client configuration](https://learn.microsoft.com/en-us/graph/api/resources/customextensionclientconfiguration?view=graph-rest-1.0)).
Microsoft's pages disagree on the default, 1000 ms on one and two seconds on another, so set both
explicitly. The portal has no field for them:

```http
PATCH https://graph.microsoft.com/v1.0/identity/customAuthenticationExtensions/<extension-id>

{
  "@odata.type": "#microsoft.graph.onOtpSendCustomExtension",
  "clientConfiguration": { "timeoutInMilliseconds": 2000, "maximumRetries": 1 }
}
```

The update page's property table leaves `clientConfiguration` out, although the resource carries
it, so read it back with `GET` on the same URL rather than trusting the 204.

### 9.6 The listener

List the listeners and find the `#microsoft.graph.onEmailOtpSendListener` whose handler names
the extension. Note its id:

```http
GET https://graph.microsoft.com/v1.0/identity/authenticationEventListeners
```

If you created the extension through Graph, there is none yet. Create it the way the guide does,
on beta, scoped to `finobo-web-customers`:

```http
POST https://graph.microsoft.com/beta/identity/authenticationEventListeners

{
  "@odata.type": "#microsoft.graph.onEmailOtpSendListener",
  "conditions": { "applications": {
    "includeAllApplications": false,
    "includeApplications": [{ "appId": "<finobo-web-customers client id>" }]
  } },
  "priority": 500,
  "handler": {
    "@odata.type": "#microsoft.graph.onOtpSendCustomExtensionHandler",
    "customExtension": { "id": "<extension-id>" }
  }
}
```

The condition names `finobo-web-customers`, the guide's own form. It is the scope that worked in
the spike. If the portal's Applications tab gave the listener another scope, change it to this one.

Leave the error behaviour alone. By default Entra sends no code when the router fails, and that
is the decision: there is no fallback to Microsoft's mail. Beta keeps the setting on the
listener's handler (`configuration.behaviorOnError`), v1.0 on the extension (`behaviorOnError`).

### 9.7 Validate

Not yet done on dev.

```http
POST https://graph.microsoft.com/v1.0/identity/customAuthenticationExtensions/<extension-id>/validateAuthenticationConfiguration
```

No body. Expect empty `errors` and `warnings`. The codes it can report are
`IncorrectResourceIdFormat` (the App ID URI), `DomainNameDoesNotMatch` (two hosts),
`ServicePrincipalNotFound` (the registration has no service principal) and
`PermissionNotGrantedToServicePrincipal` (no admin consent)
([validate](https://learn.microsoft.com/en-us/graph/api/customauthenticationextension-validateauthenticationconfiguration?view=graph-rest-1.0)).

### 9.8 Read the logs

Each callout writes one line, `otp send callout`, with `RequestType`, `Locale`,
`Market`, `CorrelationId`, `AuthenticationEventListenerId`, `CustomAuthenticationExtensionId` and
`ClientAppId`. It never logs the address or the code. A refused call writes the reason instead:
the token check, the caller check or the payload check. A recipient over the send cap (five codes
in 15 minutes, counting sends still in flight), or a mail Resend did not take, adds a second line
saying which.

```kusto
ContainerAppConsoleLogs
| where ContainerAppName == "ca-dev-platform-mail"
| extend entry = parse_json(Log)
| where tostring(entry.Message) startswith "otp send callout"
| project TimeGenerated, Message = tostring(entry.Message),
    RequestType = tostring(entry.State.RequestType), Locale = tostring(entry.State.Locale),
    CorrelationId = tostring(entry.State.CorrelationId), ClientAppId = tostring(entry.State.ClientAppId)
| order by TimeGenerated desc
```

What Entra sends, captured on dev: [the one-time-code callout](../api/reference/entra-otp-send-callout.md).

Entra's side is in **Entra ID > Enterprise apps > Sign-in logs**: open the entry, then the
**Authentication Events** tab, which shows the HTTP status, the error code, the duration and the
retries. A `10030xx` code there with no line from the router means Entra never got a usable
answer; the troubleshooting page lists each code.

### 9.9 Roll back

Delete the listener. The extension and the registration stay, and without a listener nothing
calls them:

```http
DELETE https://graph.microsoft.com/v1.0/identity/authenticationEventListeners/<listener-id>
```

It answers 204. Then send yourself a sign-up code and check that Microsoft's mail arrives again.

## Staff access is not set up

The API registers a `Staff` scheme only where `Entra:Staff` is configured, and no environment
configures it (D125, D133). When staff access is designed, it needs a second API registration
in the workforce tenant: an external tenant's registrations are single-tenant and cannot move
between tenants, so one registration cannot serve both.

## Deleting a tenant

A tenant can be deleted only once it holds no users except the Global Administrator doing the
delete, and no applications, `b2c-extensions-app` included
([delete an external tenant](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-delete-external-tenant-portal)).
The Azure resource is separate from the directory, so check afterwards with
`az resource list -g rg-shared-platform --resource-type Microsoft.AzureActiveDirectory/ciamDirectories -o table`.

## Preview callbacks on dev's staff registration

The admin app's staff sign-in is being built on its integration branch, and that branch's previews
already sign staff in through dev's staff registration in the workforce tenant,
`platform-staff-access-dev` (client id `13e5493d-8dec-4a9a-8c9f-af4d6685836d`). Each preview API
names its own admin app's callback as its redirect URI,
`https://ca-dev-platform-pr<N>-admin.<dev's default domain>/auth/callback`, so the registration has to
list it.

[`preview-callbacks.yml`](../../.github/workflows/preview-callbacks.yml) writes the registration's
whole list with [`sync-staff-redirect-uris.sh`](../../.github/scripts/sync-staff-redirect-uris.sh):
dev's admin app, `https://ca-dev-platform-admin.purplemoss-f382ca6c.westeurope.azurecontainerapps.io/auth/callback`,
the local `https://admin.finobo.dev/auth/callback`, and the callback of every open pull request with
the `preview` label. It runs when that label is added or removed, when a pull request carrying it
closes or reopens, and on a dispatch from `staging`. The workflow owns
the list: a URI added in the portal goes at its next run, and a permanent one goes in the script. Its
PATCH sends only `web.redirectUris`. Graph does not document how it merges a partial `web`, though
`az ad app update --web-redirect-uris` sends the same, so once the registration gets another `web`
setting, such as a logout URL, check after a run that it is still there.

Every run builds the list from GitHub's pull requests and reads nothing back from Entra, so no run
depends on an earlier one or on Entra having caught up. A run GitHub cancelled while it waited, a
re-run of an old event, and a write Entra did not show yet are all put right by the next run. The runs
share one concurrency group, so one writes at a time.

**Only `staging`'s code can change the registration.** No pull request's code runs as the identity
that may:

- `pull_request_target` runs the default branch's copy of the workflow and its scripts, and the job
  checks out nothing from the pull request. GitHub's events reference: the event "runs in the context
  of the default branch of the base repository", with `GITHUB_REF` the default branch.
- The job runs in the GitHub environment `dev-redirects`, whose only deployment branch rule is
  `staging`. GitHub matches that rule against the run's `GITHUB_REF`, which for a `pull_request` run is
  the merge ref `refs/pull/<N>/merge`, so a pull request's own workflow cannot enter the environment,
  and neither can a push to, or a dispatch from, any other branch.
- `id-dev-platform-redirects` trusts one subject,
  `repo:Finobo-Group-ApS/finobo-monorepo:environment:dev-redirects`. GitHub puts the environment in
  the subject whenever a job references one, whatever the event, which is how `preview-cleanup`'s
  `pull_request_target` jobs already sign in as dev's deploy identity.
- Dev's deploy identity, which every preview runs as, holds no right in Entra.

**Once, in this order, before the workflow reaches `staging`:**

1. A person with Owner runs `platform.bicep`, what-if first
   ([running it](../../bicep/README.md#running-it)). It creates `id-dev-platform-redirects` in
   `rg-shared-platform` with its federated credential, and no role assignment. Run from a branch that
   lacks what the admin app's integration branch already deployed with its own `platform.bicep`, such
   as the `id-<env>-platform-admin` identities and their role assignments, it removes none of it: a
   subscription deployment and its modules are incremental, so what the template does not name stays,
   and each role assignment it does name is named by a guid of its scope, principal and role, so it is
   put back as it was. The what-if shows no delete.
2. A repository administrator creates the environment `dev-redirects` from
   [`.github/environments/dev-redirects.json`](../../.github/environments/dev-redirects.json), as under
   [GitHub environments](../build-infra.md#github-environments), and gives it two variables:
   `AZURE_CLIENT_ID`, the identity's client id, and `AZURE_TENANT_ID`,
   `8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14`. Then checks its rule, because GitHub creates an environment
   a workflow names, without any rule, and that would hand the identity to every branch:

   ```bash
   az identity show --name id-dev-platform-redirects --resource-group rg-shared-platform --query clientId -o tsv
   repo_api_path=repos/Finobo-Group-ApS/finobo-monorepo
   gh api $repo_api_path/environments/dev-redirects --jq .deployment_branch_policy
   # {"custom_branch_policies":true,"protected_branches":false}
   gh api $repo_api_path/environments/dev-redirects/deployment-branch-policies --jq '[.branch_policies[].name]'
   # ["staging"]
   ```

3. Only with both answers as above, an administrator in the workforce tenant makes the identity an
   owner of `platform-staff-access-dev` and grants it Microsoft Graph's application permission
   `Application.ReadWrite.OwnedBy`, which lets it change only registrations it owns. A Global
   Administrator can do both. Otherwise the app role takes a Privileged Role Administrator, and the
   owner an Application Administrator, a Cloud Application Administrator or an owner of the
   registration. A managed identity has no **API permissions** page in the portal, so both are
   commands:

   ```bash
   redirects_principal_id=$(az identity show --name id-dev-platform-redirects --resource-group rg-shared-platform \
     --query principalId --output tsv)

   # 1. Owner of platform-staff-access-dev.
   az ad app owner add --id 13e5493d-8dec-4a9a-8c9f-af4d6685836d --owner-object-id "${redirects_principal_id:?}"

   # 2. Microsoft Graph's Application.ReadWrite.OwnedBy.
   graph_sp_id=$(az ad sp show --id 00000003-0000-0000-c000-000000000000 --query id --output tsv)
   app_role_id=$(az ad sp show --id 00000003-0000-0000-c000-000000000000 \
     --query "appRoles[?value=='Application.ReadWrite.OwnedBy'].id" --output tsv)
   az rest --method POST \
     --url "https://graph.microsoft.com/v1.0/servicePrincipals/${redirects_principal_id:?}/appRoleAssignments" \
     --body "{\"principalId\": \"$redirects_principal_id\", \"resourceId\": \"${graph_sp_id:?}\", \"appRoleId\": \"${app_role_id:?}\"}"
   ```

   Check both: `az ad app owner list --id 13e5493d-8dec-4a9a-8c9f-af4d6685836d --query "[].displayName"`
   lists `id-dev-platform-redirects`, and **Enterprise applications >** application type **Managed
   Identities > `id-dev-platform-redirects` > Permissions** shows `Application.ReadWrite.OwnedBy` with
   admin consent. Without them the job fails on Graph's answer, a 403 or a 404: which one has not been
   verified.

**Once the workflow is on `staging`**, dispatch it from there for the first fill, since no label has
changed yet: `gh workflow run preview-callbacks.yml --ref staging`.

**To try the script by hand**, signed in as yourself, an owner of the registration, from the
repository root. It replaces the whole list, so read it first:

```bash
az login --tenant 8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14
gh auth status
az ad app show --id 13e5493d-8dec-4a9a-8c9f-af4d6685836d --query web.redirectUris
GITHUB_REPOSITORY=Finobo-Group-ApS/finobo-monorepo .github/scripts/sync-staff-redirect-uris.sh
az ad app show --id 13e5493d-8dec-4a9a-8c9f-af4d6685836d --query web.redirectUris
```

The script prints one line, with the numbers of the open pull requests with the label, for example
`dev's staff registration now has the callbacks of dev's admin app, the local one and pull requests [1123,1140]`.
The second `show` lists the two permanent callbacks followed by one per number.

**Before ever deleting `dev-redirects`**, remove the identity's owner entry and its app role, or delete
the identity: GitHub would create the environment again without a rule the moment a workflow names it.

The permission also lets the identity create registrations, which it would then own; any permission
one of them asks for still needs consent. Only code on `staging`, which passes review, runs as it.

## Recorded values

| Value | Dev (`finobocustomersdev`) | Staging (`finobocustomersstaging`) | Prod (`finobocustomersprod`) |
| ----- | -------------------------- | ---------------------------------- | ---------------------------- |
| Tenant ID | `79ec13bb-1404-4534-974b-c2770957ec00` | `3e370297-673a-42a0-9656-40ba764a82f3` | `d8892115-3413-4c09-a1c5-07c648544e4b` |
| Primary domain | `finobocustomersdev.onmicrosoft.com` | `finobocustomersstaging.onmicrosoft.com` | `finobocustomersprod.onmicrosoft.com` |
| Sign-in host | `https://finobocustomersdev.ciamlogin.com/` | `https://finobocustomersstaging.ciamlogin.com/` | `https://finobocustomersprod.ciamlogin.com/` |
| Linked resource group | not recorded | `rg-shared-platform`, West Europe | `rg-shared-platform`, West Europe |
| User flow | `SignUpSignIn`, email with password; a second flow `OneTimeLogin` has no application attached | `SignUpSignIn`, email with password | `SignUpSignIn`, email with password |
| Attributes collected | Display Name, Given Name, Surname, all optional | Display Name, Given Name, Surname, all optional | Display Name, Given Name, Surname, all optional |
| `finobo-api-customers` client ID | `7f8ceb95-16e8-45b3-9328-e78980664fe6` (public-client toggle is on; turn it off) | `9c2d1d2b-5eb3-4b32-8a84-b0e9520a17ba` | `d284e53b-7fbb-4316-a608-c881d5400836` |
| Scopes | `Finobo.Read`, `Finobo.ReadWrite` | `Finobo.ReadWrite` | `Finobo.ReadWrite` |
| `finobo-web-customers` client ID | `07f4d424-3dd5-48ca-ba7b-61ef2764fa3a` | `c422ca50-b40a-4b29-9c00-f1b8723d9b4f` | `a4ecff5f-a884-46d0-bfe1-85d271f7f1f4` |
| Redirect URIs on the client | `http://localhost:3000/auth/redirect` (SPA), which no route serves | none | none |
| Graph certificate thumbprint, expiry | `9C173C592D20D72F42B5CE07C2E51394983A2AD3`, 2027-09-08 | `77549CCFBA3E40861B19525A1EC4E69535AC45EC`, 2027-09-25 | `A0EB66DFC3BF98111BCD2E6B572EF96EFA5998F7`, 2027-10-21 |
| Graph application permissions | both consented, app-only verified | both consented | both consented, app-only verified |
| `finobo-entra-mail-router` client ID | `d7635c02-4e59-44f4-9a46-cf2fd2c6d623` | `049e13d2-1816-4c47-be75-23a8add0bf71` | `8813fb5a-bf9b-427c-afae-ea84265790b1` |
| Router hostname | `ca-dev-platform-mail.purplemoss-f382ca6c.westeurope.azurecontainerapps.io` (generated) | `mail-router.beta.finobo.dk` | `mail-router.finobo.dk` |
| Customer `iss` on a real token | `https://79ec13bb-1404-4534-974b-c2770957ec00.ciamlogin.com/79ec13bb-1404-4534-974b-c2770957ec00/v2.0` | not recorded | not recorded |

## What differs in production

- **A tenant of its own**, `finobocustomersprod`: the name and location are permanent, so dev's can
  never be promoted.
- **A custom URL domain** (`login.finobo.dk`), so customers never see `ciamlogin.com`. That
  changes `Instance` to `https://login.finobo.dk/<tenant-id>` and adds a `KnownAuthorities`
  entry ([web API tutorial](https://learn.microsoft.com/en-us/entra/identity-platform/tutorial-web-api-dotnet-core-build-app)).
- **Conditional Access** for MFA, and to suppress the "Stay signed in?" prompt through a
  persistent browser session.
- **Sign-in logs are kept for seven days** in an external tenant, and export to Azure Monitor
  is in preview. The API's own failures reach Sentry in every environment, so that is where
  an identity outage shows up first.
