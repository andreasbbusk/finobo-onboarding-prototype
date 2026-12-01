using Npgsql;

namespace FinoboPlatform.Migrator;

/// <summary>
/// Gives a login the application's memberships: no inherited privileges, and the two roles an RLS
/// scope enters. Runs in the maintenance database, the only one where Azure can register a login.
/// </summary>
internal static class RuntimePrincipal
{
    // Through a setting: inside a DO block's dollar-quoted body a parameter is just the text "@principal".
    private const string Sql =
        """
        select set_config('finobo.runtime_principal', @principal, false);

        do $$
        declare
          principal text := current_setting('finobo.runtime_principal');
        begin
          if to_regprocedure('pgaadauth_create_principal(text, boolean, boolean)') is null then
            -- azure_pg_admin is cluster-wide, so its presence means Azure and a wrong database.
            if exists (select from pg_catalog.pg_roles where rolname = 'azure_pg_admin') then
              raise exception 'pgaadauth_create_principal is missing from database "%"; on Azure it exists only in "postgres"',
                current_database();
            end if;

            if not exists (select from pg_catalog.pg_roles where rolname = principal) then
              execute format('create role %I login', principal);
            end if;
          else
            -- A role the server never registered is refused at pg_hba, however it is granted.
            -- Aliased by position: the server's column is rolname, its documentation says rolename.
            if exists (select from pg_catalog.pg_roles where rolname = principal)
               and not exists (select from pgaadauth_list_principals(false) as listed(role_name)
                                where listed.role_name = principal) then
              execute format('drop role %I', principal);
            end if;

            if not exists (select from pg_catalog.pg_roles where rolname = principal) then
              perform pgaadauth_create_principal(principal, false, false);
            end if;
          end if;

          execute format('alter role %I with login noinherit', principal);
          execute format('revoke authenticated from %I', principal);
          execute format('revoke service_role from %I', principal);

          execute format('grant authenticated to %I with inherit false, set true', principal);
          execute format('grant service_role to %I with inherit false, set true', principal);
        end
        $$;
        """;

    /// <summary>Registers <paramref name="principal"/> where needed and grants it the application role's memberships.</summary>
    /// <param name="maintenanceDataSource">The server's <c>postgres</c> database.</param>
    internal static async Task GrantAsync(
        NpgsqlDataSource maintenanceDataSource,
        string principal,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(maintenanceDataSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(principal);

        await using var command = maintenanceDataSource.CreateCommand(Sql);
        command.Parameters.AddWithValue("principal", principal);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
