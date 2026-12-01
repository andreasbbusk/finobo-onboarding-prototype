using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// Several requests as several different users, in flight at the same time through one
/// connection pool, each seeing only its own rows — a different claim from sequential
/// isolation, because any identity kept somewhere shared (a static, an ambient
/// <c>AsyncLocal</c>, a session-level <c>SET</c>) shows up here and nowhere else. That the
/// scopes really were concurrent is asserted rather than assumed, through a rendezvous and
/// through <c>pg_backend_pid()</c>: N tasks that in fact ran one after another would look
/// identical.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class ConcurrentScopeIsolationTests(PlatformDatabaseFixture database)
{
    /// <summary>The whole pool: one more participant would wait on it instead of measuring isolation.</summary>
    private const int ConcurrentUsers = PlatformConnection.MaximumPoolSize;

    private const string BackendProcessIdSql = """select pg_backend_pid() as "Value" """;

    /// <summary>
    /// Bounds the rendezvous so a participant whose scope threw before arriving
    /// fails the run instead of hanging the others until the suite is killed.
    /// </summary>
    private static readonly TimeSpan ArrivalTimeout = TimeSpan.FromSeconds(30);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_user_scopes_each_see_only_their_own_rows()
    {
        Assert.True(
            ConcurrentUsers > 1,
            $"{ConcurrentUsers} concurrent users cannot show a scope leaking into another.");

        var cancellationToken = Cancellation;
        var subjects = await database.NewSubjectsAsync(ConcurrentUsers, cancellationToken);
        var rendezvous = new ScopeRendezvous(ConcurrentUsers);

        var views = await Task.WhenAll(subjects.Select(
            subject => VisibleRowsAsync(subject, rendezvous, cancellationToken)));

        Assert.Equal(ConcurrentUsers, views.Select(view => view.BackendProcessId).Distinct().Count());

        foreach (var (subject, view) in subjects.Zip(views))
        {
            AssertSeesOnlyItsOwn(subject, view);
        }
    }

    private static void AssertSeesOnlyItsOwn(PlatformSubject subject, VisibleRows view)
    {
        Assert.Equal(
            new[] { subject.PersonId, subject.HouseholdMemberPersonId }.Order(),
            view.PersonIds.Order());
        Assert.Equal([subject.PropertyId], view.PropertyIds);
        Assert.Equal(subject.LoanIds.Order(), view.LoanIds.Order());
        Assert.Equal([subject.GoalId], view.GoalIds);
    }

    /// <summary>
    /// Opens one user's scope, waits until every other participant has opened
    /// its own, and only then reads — so the reads provably overlap.
    /// </summary>
    private async Task<VisibleRows> VisibleRowsAsync(
        PlatformSubject subject,
        ScopeRendezvous rendezvous,
        CancellationToken cancellationToken)
    {
        await using var services = database.Scope();
        await using var scope = await services.ServiceProvider
            .Scopes()
            .ForUserAsync(subject.AuthUserId, cancellationToken);

        await rendezvous.ArriveAsync(cancellationToken);

        var view = await ReadVisibleRowsAsync(scope.Db, cancellationToken);
        await scope.CompleteAsync(cancellationToken);

        return view;
    }

    /// <summary>
    /// Person is the exception: <c>person: select household</c> also shows the other
    /// adult in the subject's household. Every other table here is one row per subject,
    /// so "only its own" is an equality against a single id rather than a count.
    /// </summary>
    private static async Task<VisibleRows> ReadVisibleRowsAsync(
        PlatformDbContext context,
        CancellationToken cancellationToken) =>
        new()
        {
            BackendProcessId = await context.Database
                .SqlQueryRaw<int>(BackendProcessIdSql)
                .SingleAsync(cancellationToken),
            PersonIds = await context.People.Select(row => row.Id).ToListAsync(cancellationToken),
            PropertyIds = await context.Properties.Select(row => row.Id).ToListAsync(cancellationToken),
            LoanIds = await context.Loans.Select(row => row.Id).ToListAsync(cancellationToken),
            GoalIds = await context.Goals.Select(row => row.Id).ToListAsync(cancellationToken),
        };

    /// <summary>What one participant could see while all of them held a scope.</summary>
    private sealed record VisibleRows
    {
        internal required int BackendProcessId { get; init; }

        internal required IReadOnlyList<Guid> PersonIds { get; init; }

        internal required IReadOnlyList<Guid> PropertyIds { get; init; }

        internal required IReadOnlyList<Guid> LoanIds { get; init; }

        internal required IReadOnlyList<Guid> GoalIds { get; init; }
    }

    /// <summary>
    /// Releases every participant only once all of them have arrived, which turns "N tasks were
    /// started" into "N scopes were open at once".
    /// </summary>
    private sealed class ScopeRendezvous(int participants)
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        internal Task ArriveAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrived) == participants)
            {
                _all.TrySetResult();
            }

            return _all.Task.WaitAsync(ArrivalTimeout, cancellationToken);
        }
    }
}
