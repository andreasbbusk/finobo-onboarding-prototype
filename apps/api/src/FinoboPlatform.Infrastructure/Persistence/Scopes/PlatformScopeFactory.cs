using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace FinoboPlatform.Infrastructure.Persistence.Scopes;

/// <summary>
/// Opens the RLS scope a unit of work runs in. Registered scoped, so it shares the
/// request's context and its connection. See <c>docs/api/reference/rls-scope.md</c>.
/// </summary>
public sealed class PlatformScopeFactory(PlatformDbContext db)
{
    // Constants only: SET LOCAL ROLE takes no parameter, so a role from anywhere else would be
    // concatenation into the security boundary.
    private const string AssumeAuthenticated = "set local role authenticated";

    private const string AssumeServiceRole = "set local role service_role";

    /// <summary>Claims go in through <c>set_config</c>, whose third argument means <c>SET LOCAL</c>.</summary>
    private const string SetRequestClaims = "select set_config('request.jwt.claims', @claims, true)";

    /// <summary>
    /// Everything acting as the signed-in person: <c>authenticated</c>, with the id where
    /// <c>auth.uid()</c> looks for it, so every policy and column grant applies.
    /// </summary>
    public Task<PlatformScope> ForUserAsync(Guid authUserId, CancellationToken cancellationToken) =>
        OpenAsync(
            async token =>
            {
                await ExecuteAsync(SetRequestClaims, ClaimsFor(authUserId), token);
                await ExecuteAsync(AssumeAuthenticated, token);
            },
            cancellationToken);

    /// <summary>
    /// The privileged scope: the <c>SECURITY DEFINER</c> RPCs and the cross-user tables. No
    /// claims are set, so <c>auth.uid()</c> is null and nothing may derive a person from it.
    /// </summary>
    public Task<PlatformScope> ForBackendAsync(CancellationToken cancellationToken) =>
        OpenAsync(token => ExecuteAsync(AssumeServiceRole, token), cancellationToken);

    private static NpgsqlParameter ClaimsFor(Guid authUserId) =>
        new("claims", NpgsqlDbType.Text)
        {
            Value = string.Create(
                CultureInfo.InvariantCulture,
                $$"""{"sub":"{{authUserId}}"}"""),
        };

    private async Task<PlatformScope> OpenAsync(
        Func<CancellationToken, Task> enterScope,
        CancellationToken cancellationToken)
    {
        var transaction = await db.BeginScopeTransactionAsync(cancellationToken);

        try
        {
            await enterScope(cancellationToken);
        }
        catch
        {
            // A half-entered scope runs as finobo_app and fails 42501, which reads as a broken policy, so it is
            // never handed out. Cleared before the dispose, as PlatformScope.DisposeAsync explains.
            db.ClearScopeTransaction();
            await transaction.DisposeAsync();
            throw;
        }

        return new PlatformScope(db, transaction);
    }

    // [ConstantExpected] closes the gap EF1002 and EF1003 leave, as they see only a direct
    // ExecuteSqlRawAsync call: a non-constant argument here is CA1857, an error.
    private Task<int> ExecuteAsync(
        [ConstantExpected] string sql,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(sql, cancellationToken);

    private Task<int> ExecuteAsync(
        [ConstantExpected] string sql,
        NpgsqlParameter parameter,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(sql, [parameter], cancellationToken);
}
