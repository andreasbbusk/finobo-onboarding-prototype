using System.Linq.Expressions;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Households;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>The registration kinds of <c>platform.auth_flow</c>, each call in its own backend scope.</summary>
internal sealed partial class SignUpFlowRepository(
    PlatformScopeFactory scopes,
    ILogger<SignUpFlowRepository> logger) : ISignUpFlowRepository
{
    /// <summary>The <c>kind</c> values the check constraint on the table gives this store.</summary>
    private static readonly Dictionary<SignUpFlowKind, string> Columns = new()
    {
        [SignUpFlowKind.SignUp] = "sign_up",
        [SignUpFlowKind.InviteSignUp] = "invite_sign_up",
        [SignUpFlowKind.OnboardingSignUp] = "onboarding_sign_up",
    };

    private static readonly Dictionary<string, SignUpFlowKind> Kinds =
        Columns.ToDictionary(column => column.Value, column => column.Key, StringComparer.Ordinal);

    /// <summary>A flow whose person still holds the address its code was mailed to.</summary>
    // A resent invite re-addresses the same person row, and the first invitee's flow must not link to it.
    // ToLower translates in SQL; StringComparison does not.
#pragma warning disable CA1304, CA1311, CA1862
    private static readonly Expression<Func<AuthFlow, bool>> StillAddressed =
        flow => flow.Person.Email != null && flow.Person.Email.ToLower() == flow.Subject.ToLower();
#pragma warning restore CA1304, CA1311, CA1862

    /// <inheritdoc/>
    public Task<bool> StartAsync(PendingSignUp flow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);

        return InScopeAsync(database => ReplaceFlowAsync(database, flow, cancellationToken), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> StartWithLastNameAsync(PendingSignUp signUp, string lastName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signUp);

        return InScopeAsync(
            async database =>
            {
                // The person row is locked so the stored name matches the one live flow.
                await HouseholdLocks.LockPersonAsync(database, signUp.PersonId, cancellationToken);

                if (!await ReplaceFlowAsync(database, signUp, cancellationToken))
                {
                    return false;
                }

                await database.People
                    .Where(person => person.Id == signUp.PersonId && person.AuthUserId == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(person => person.LastName, lastName), cancellationToken);

                return true;
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<PendingSignUp?> FindAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        var accepted = kinds.Select(kind => Columns[kind]).ToList();

        return InScopeAsync(database => ReadAsync(database, flowId, accepted, cancellationToken), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<PendingSignUp?> ChargeAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        var accepted = kinds.Select(kind => Columns[kind]).ToList();

        return InScopeAsync(
            async database =>
            {
                var charged = await database.AuthFlows
                    .Where(flow => flow.Id == flowId && accepted.Contains(flow.Kind))
                    .Where(StillAddressed)
                    .ChargeAsync(now, maxAttempts, cancellationToken);

                return charged == 0 ? null : await ReadAsync(database, flowId, accepted, cancellationToken);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task CarryForwardAsync(
        Guid flowId,
        string continuationToken,
        CancellationToken cancellationToken) =>
        await InScopeAsync(
                database => database.AuthFlows
                    .Where(flow => flow.Id == flowId)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(flow => flow.ContinuationToken, continuationToken),
                        cancellationToken),
                cancellationToken);

    /// <inheritdoc/>
    public async Task RefundAsync(Guid flowId, CancellationToken cancellationToken) =>
        await InScopeAsync(
                database => database.AuthFlows.RefundAsync(flowId, cancellationToken),
                cancellationToken);

    /// <inheritdoc/>
    public async Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken) =>
        await InScopeAsync(
                database => database.AuthFlows
                    .Where(flow => flow.Id == flowId)
                    .ExecuteDeleteAsync(cancellationToken),
                cancellationToken);

    /// <summary>Replaces the person's open flow of that kind with <paramref name="signUp"/>.</summary>
    /// <returns><see langword="false"/> where no such person row exists.</returns>
    private static async Task<bool> ReplaceFlowAsync(
        PlatformDbContext database,
        PendingSignUp signUp,
        CancellationToken cancellationToken)
    {
        if (!await database.People.AnyAsync(person => person.Id == signUp.PersonId, cancellationToken))
        {
            return false;
        }

        await database.DeleteExpiredAsync(cancellationToken);

        // A restart makes the previous mail's code unredeemable rather than leaving two live.
        var kind = Columns[signUp.Kind];

        await database.AuthFlows
            .Where(row => row.PersonId == signUp.PersonId && row.Kind == kind)
            .ExecuteDeleteAsync(cancellationToken);

        database.AuthFlows.Add(Row(signUp));
        await database.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>The flow carrying <paramref name="flowId"/> under one of the <paramref name="accepted"/> kind columns.</summary>
    private static async Task<PendingSignUp?> ReadAsync(
        PlatformDbContext database,
        Guid flowId,
        List<string> accepted,
        CancellationToken cancellationToken)
    {
        var row = await database.AuthFlows
            .AsNoTracking()
            .Where(flow => flow.Id == flowId && accepted.Contains(flow.Kind))
            .Where(StillAddressed)
            .Select(flow => new
            {
                flow.Id,
                flow.Kind,
                flow.PersonId,
                flow.Subject,
                flow.ContinuationToken,
                flow.Attempts,
                flow.ExpiresAt,
                flow.Person.FirstName,
                flow.Person.LastName,
            })
            .SingleOrDefaultAsync(cancellationToken);

        // Nullable only for the email change; the check constraint fills it for these kinds.
        return row is { ContinuationToken: { Length: > 0 } token }
            ? new PendingSignUp(
                row.Id,
                Kinds[row.Kind],
                row.PersonId,
                row.Subject,
                token,
                row.Attempts,
                Utc(row.ExpiresAt),
                NameOf(row.FirstName, row.LastName))
            : null;
    }

    // The domain's id, not the column default: the caller gets it back before the row is re-read.
    private static AuthFlow Row(PendingSignUp flow) =>
        new()
        {
            Id = flow.Id,
            Kind = Columns[flow.Kind],
            PersonId = flow.PersonId,
            Subject = flow.Address,
            ContinuationToken = flow.ContinuationToken,
            Attempts = flow.Attempts,
            ExpiresAt = flow.ExpiresAt.UtcDateTime,
        };

    /// <summary>The person's name, where their row holds both halves of it.</summary>
    private static AccountName? NameOf(string? firstName, string? lastName) =>
        string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName)
            ? null
            : new AccountName(firstName, lastName);

    /// <summary>
    /// The store's <c>timestamptz</c> as the instant <c>Core</c> speaks in — a change of type,
    /// not of value, since Npgsql reads one back as a UTC <c>DateTime</c>.
    /// </summary>
    private static DateTimeOffset Utc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>One flow write as the backend, behind the shared database-failure fence.</summary>
    private Task<T> InScopeAsync<T>(
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            work,
            LogFlowFailed,
            AuthModuleMessages.SignUpStoreFailed,
            cancellationToken);

    // ErrorCode, not Code: the Sentry scrubber drops a `code` key as an OTP code.
    [LoggerMessage(
        EventId = 48,
        Level = LogLevel.Error,
        Message = "A registration flow write was refused {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogFlowFailed(string? errorCode, string dbMessage, string? hint);
}
