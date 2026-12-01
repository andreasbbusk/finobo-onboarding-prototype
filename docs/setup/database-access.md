# Database access for developers

How to open a session on the dev, staging or prod database from your own machine, and why it
works the way it does.

**Dev and staging take two locks, and you have to pass both.** The server's firewall admits only
the developers' VPN addresses (`developerIpAddresses`, imported as `postgresAllowedIpAddresses`).
Signing in is Entra only, as the `Platform Developers` group, which `bicep/modules/postgres.bicep`
registers as an Entra administrator of those servers (D93). There is no database password
anywhere, so there is nothing to look up: you must be a member of that group, and your Entra
access token is the password.

**Prod takes a third lock (D198).** The firewall is the same VPN address. The Entra administrator
is a different group, `Platform Prod Database`, and `Platform Developers` is only an *eligible*
member of it. Eligible is not a member. Before the token is accepted you activate that
membership in Privileged Identity Management, for yourself, for at most eight hours, with a
written reason. When the time ends, Entra removes the membership. Nobody holds it permanently,
so a developer on the VPN is not a prod administrator the rest of the day.

**Every developer session is an administrator session.** Microsoft documents an Entra
administrator as holding the same privileges as the server's original administrator. That
holds on every environment's data, so be careful there.

## Activating access to prod

Do this before [Connecting](#connecting) when the database is prod. A token from before the
activation is not a substitute, so fetch the token after Entra shows the membership as active.

1. Connect to the company VPN.
2. Open [Privileged Identity Management, My roles, Groups](https://entra.microsoft.com/#view/Microsoft_Azure_PIMCommon/ActivationMenuBlade/~/aadgroup).
3. Under Eligible assignments, activate **Member** on `Platform Prod Database`.
4. Give a reason. The activation lasts at most eight hours, and you can end it sooner from the same page.

Signing in as `Platform Developers` on prod fails even while the activation is on: that group is
not the server's administrator. An activation adds only the person who requested it, not the
whole of `Platform Developers`.

A session that is already open stays open when the activation ends. Close it when you are done.
A token fetched during the activation may still sign in until it expires, up to 60 minutes after
the activation ends, so fetch a new token for each connection and never reuse an old one. After
that, the next connection is refused until you activate again.

## Connecting

1. Connect to the company VPN.
2. `az login --tenant 8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14`
3. Fetch an access token. It lives anywhere between 5 and 60 minutes, so fetch a new one for
   each connection:
   `az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv`
4. Connect with any Postgres client: psql, DBeaver, pgAdmin or an editor extension.

| Setting  | Value |
| -------- | ----- |
| Host     | `psql-<env>-platform-finobo.postgres.database.azure.com`, `<env>` being `dev`, `staging` or `prod` |
| Port     | `5432` |
| Database | `platform` |
| User     | `Platform Developers` on dev and staging. `Platform Prod Database` on prod. The group's name, with its spaces |
| Password | the token from step 3 |
| SSL      | required |

```bash
PGPASSWORD="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)" \
  psql "host=psql-dev-platform-finobo.postgres.database.azure.com port=5432 dbname=platform user='Platform Developers' sslmode=require"
```

**In the editor, the devcontainer's Microsoft PostgreSQL extension replaces steps 2 and 3**: it
signs in with Entra and fetches the token itself. Run **PGSQL: Add Microsoft Entra Account**
once, then save a connection to the host above with Authentication Type **Entra Auth**, tenant
Finobo Group ApS (`8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14`), Entra Username `Platform Developers`
on dev and staging, or `Platform Prod Database` on prod (the group, not yourself), database
`platform`, SSL mode **Require** and Scope **User**. On prod, activate the PIM membership before
the extension connects. Microsoft's
[Connections and identity](https://learn.microsoft.com/en-us/azure/postgresql/development/vs-code-extension/connections)
walks through the dialog. Set two things on it:

- **`pgsql.maxConnections` to 2.** The extension's default of 10 per profile and database is
  over the group's whole budget on its own.
- **Copilot access mode to Read Only**, because every session is an administrator's.

## Worth knowing

- **Keep sessions few, and close them.** The pool arithmetic in
  [the data layer](../api/reference/data-layer.md#where-the-pool-ceiling-comes-from)
  leaves human sessions three connections on `Standard_B1ms`, which both dev and staging run.
  Past the ceiling Postgres refuses the API's own connections. Prod runs a larger size, so that
  ceiling is not its number; close the session anyway.
- **`no pg_hba.conf entry for host` is the firewall refusing you**: the connection did not
  come from an address in `developerIpAddresses`. The VPN may be egressing from more than one
  address, so it fails only some of the time, or from an address that is not in the list yet. A
  firewall change can take up to five minutes to apply after a deployment.
- **What the group can read is unmeasured.** Every `platform` table forces row-level security,
  and nobody has yet tested what `Platform Developers` sees through it. Until someone does, do
  not read an empty result as an empty table.
- **The API never connects this way.** It and the migrations job reach the server through its
  private endpoint, as their own managed identities
  ([`bicep/README.md`](../../bicep/README.md#the-database)).
