using DbUp.Engine.Output;
using Npgsql;

namespace FinoboPlatform.Migrator;

/// <summary>
/// Logs what the hardening phase is about to repair. Done here because a <c>raise notice</c>
/// in a DbUp script never reaches the log: DbUp exposes no seam to Npgsql's notice event.
/// </summary>
internal static class HardeningDrift
{
    /// <summary>Tables with some but not all three hardening properties; none at all is a new table, not drift.</summary>
    private const string Sql =
        """
        with hardened as (
          select c.relname,
                 c.relrowsecurity as enabled,
                 c.relforcerowsecurity as forced,
                 exists (
                   select from pg_catalog.pg_policy as p
                    where p.polrelid = c.oid
                      and p.polname = c.relname || ': backend full access') as policed
            from pg_catalog.pg_class as c
            join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
           where n.nspname = 'platform'
             and c.relkind in ('r', 'p')
             and pg_catalog.pg_get_userbyid(c.relowner) = 'finobo_owner'
        )
        select relname,
               array_to_string(array_remove(array[
                 case when not enabled then 'row level security' end,
                 case when not forced then 'forced row level security' end,
                 case when not policed then 'the backend policy' end], null), ', ')
          from hardened
         where (enabled or forced or policed)
           and not (enabled and forced and policed)
         order by relname
        """;

    /// <summary>Logs one line per table the hardening will put back, and none where nothing has moved.</summary>
    internal static async Task ReportAsync(
        NpgsqlDataSource dataSource,
        IUpgradeLog log,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(Sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            log.LogWarning(
                // Positional: DbUp passes the format to string.Format, which throws on named holes.
                "platform.{0} has lost {1}; the hardening phase is putting it back.",
                reader.GetString(0),
                reader.GetString(1));
        }
    }
}
