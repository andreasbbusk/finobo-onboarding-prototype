using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// Per subject policy, a subject reaches its own row and none of another subject's — 22
/// policies, 44 cases, carried by 22 xunit cases that each assert both halves in one scope against two
/// subjects seeded for that case alone. The pairing is the design: "A sees zero of B's rows"
/// passes equally when the seeding failed silently, when the scope was refused, or when the
/// fixture handed over an id nobody owns. The write policies are exercised by writing, since an
/// <c>insert</c> policy is a <c>with check</c> rule on a statement no <c>select</c> issues. The
/// 19 backend policies grant all rows rather than a subject's own, so they are counted here
/// and exercised by <see cref="BackendPolicyTests"/>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PolicyIsolationTests(PlatformDatabaseFixture database)
{
    /// <summary>
    /// The subject policies plus one backend policy per table. Asserted, because a
    /// drifting count is how a policy escapes this matrix.
    /// </summary>
    private const int PolicyCount = 44;

    private const string DeclaredPoliciesSql =
        """
        select policyname::text as "Value"
          from pg_catalog.pg_policies
         where schemaname = 'platform'
        """;

    public static TheoryData<string> SelectPolicyNames => new(PolicyMatrix.SelectPolicies.Keys);

    public static TheoryData<string> UpdatePolicyNames => new(PolicyMatrix.UpdatePolicies.Keys);

    public static TheoryData<string> InsertPolicyNames => new(PolicyMatrix.InsertPolicies.Keys);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(SelectPolicyNames))]
    public async Task A_select_policy_shows_a_subject_its_own_row_and_not_anothers(string policy)
    {
        var (subject, other) = await TwoSubjectsAsync();
        var rule = PolicyMatrix.SelectPolicies[policy];

        var seeded = await database.QueryAsServiceRole(
            services => BothSubjectsAsync(services, rule.VisibleRowsOf, subject, other));

        Assert.Equal(new PerSubject<int> { Own = 1, Other = 1 }, seeded);

        var visible = await database.QueryAsAuthenticated(
            subject.AuthUserId,
            services => BothSubjectsAsync(services, rule.VisibleRowsOf, subject, other),
            Cancellation);

        Assert.Equal(
            new PerSubject<int> { Own = 1, Other = 0 },
            visible);
    }

    [Theory]
    [MemberData(nameof(UpdatePolicyNames))]
    public async Task An_update_policy_writes_a_subjects_own_row_and_leaves_anothers_alone(string policy)
    {
        var (subject, other) = await TwoSubjectsAsync();
        var rule = PolicyMatrix.UpdatePolicies[policy];
        var marker = $"marker-{Guid.NewGuid():N}";

        var changed = await database.QueryAsAuthenticated(
            subject.AuthUserId,
            async services => new PerSubject<int>
            {
                Own = await rule.WriteMarker(services.Context(), subject, marker, Cancellation),
                Other = await rule.WriteMarker(services.Context(), other, marker, Cancellation),
            },
            Cancellation);

        Assert.Equal(new PerSubject<int> { Own = 1, Other = 0 }, changed);

        // Read back outside the policy, so "it landed" is the database's answer
        // rather than the same filter agreeing with itself. Both reads are
        // SingleAsync, so a row that vanished fails here instead of passing.
        var stored = await database.QueryAsServiceRole(async services => new PerSubject<string?>
        {
            Own = await rule.ReadMarker(services.Context(), subject, Cancellation),
            Other = await rule.ReadMarker(services.Context(), other, Cancellation),
        });

        Assert.Equal(marker, stored.Own);
        Assert.NotEqual(marker, stored.Other);
    }

    [Theory]
    [MemberData(nameof(InsertPolicyNames))]
    public async Task An_insert_policy_admits_a_subjects_own_target_and_refuses_anothers(string policy)
    {
        var (subject, other) = await TwoSubjectsAsync();
        var rule = PolicyMatrix.InsertPolicies[policy];

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(() => database.RunAsAuthenticated(
            subject.AuthUserId,
            services => rule.InsertRow(services.Context(), other, Cancellation),
            Cancellation));

        AssertRefusedByThePolicy(refusal);

        // The same statement against its own parent row, so the refusal above
        // cannot have been the grant, the scope or the shape of the insert.
        await database.RunAsAuthenticated(
            subject.AuthUserId,
            services => rule.InsertRow(services.Context(), subject, Cancellation),
            Cancellation);

        var written = await database.QueryAsServiceRole(
            services => BothSubjectsAsync(services, rule.InsertedRowsOf, subject, other));

        Assert.Equal(new PerSubject<int> { Own = 1, Other = 0 }, written);
    }

    [Fact]
    public async Task A_signed_in_child_does_not_see_household_members()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var childId = Guid.NewGuid();

        await database.ModifyAsServiceRole(
            async context =>
            {
                await context.People
                    .Where(row => row.Id == subject.PersonId)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.AuthUserId, (Guid?)null),
                        Cancellation);

                context.People.Add(new Person
                {
                    Id = childId,
                    HouseholdId = subject.HouseholdId,
                    IsChild = true,
                    AuthUserId = subject.AuthUserId,
                });
            },
            Cancellation);

        var visible = await database.QueryAsAuthenticated(
            subject.AuthUserId,
            async services =>
            {
                var db = services.Context();

                return (
                    Self: await db.People.CountAsync(row => row.Id == childId, Cancellation),
                    Member: await db.People.CountAsync(
                        row => row.Id == subject.HouseholdMemberPersonId, Cancellation),
                    Household: await db.Households.CountAsync(
                        row => row.Id == subject.HouseholdId, Cancellation));
            },
            Cancellation);

        Assert.Equal(1, visible.Self);
        Assert.Equal(0, visible.Member);
        Assert.Equal(0, visible.Household);
    }

    [Fact]
    public async Task The_matrix_covers_every_policy_the_schema_declares()
    {
        var declared = await database.QueryAsServiceRole(async services => await services.Context()
            .Database
            .SqlQueryRaw<string>(DeclaredPoliciesSql)
            .ToListAsync(Cancellation));

        Assert.Equal(PolicyCount, declared.Count);
        Assert.Equal(PolicyMatrix.CoveredPolicyNames, declared.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A revoked grant and an unscoped statement both answer <c>42501</c> too — only a policy
    /// phrases it this way.
    /// </summary>
    private static void AssertRefusedByThePolicy(DbUpdateException refusal)
    {
        var postgres = Assert.IsType<PostgresException>(refusal.InnerException);

        Assert.Equal("42501", postgres.SqlState);
        Assert.Contains("row-level security policy", postgres.MessageText, StringComparison.Ordinal);
    }

    private static async Task<PerSubject<int>> BothSubjectsAsync(
        IServiceProvider services,
        CountSubjectRows countRows,
        PlatformSubject subject,
        PlatformSubject other) =>
        new()
        {
            Own = await countRows(services.Context(), subject, Cancellation),
            Other = await countRows(services.Context(), other, Cancellation),
        };

    /// <summary>
    /// Seeded per case rather than shared across the class, because six of the twenty cases
    /// write and a shared subject would carry one case's insert into the next case's count.
    /// </summary>
    private async Task<(PlatformSubject Subject, PlatformSubject Other)> TwoSubjectsAsync()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);

        return (subjects[0], subjects[1]);
    }

    /// <summary>
    /// One answer per subject, so an assertion states the whole expectation at once. Named
    /// members rather than positional, because both are the same type and a transposition would
    /// compile; and public on a private type, because a record only prints its <em>public</em>
    /// members and a failed comparison otherwise reads "Expected: PerSubject { } Actual:
    /// PerSubject { }". Measured, by breaking one.
    /// </summary>
    private sealed record PerSubject<T>
    {
        public required T Own { get; init; }

        public required T Other { get; init; }
    }
}
