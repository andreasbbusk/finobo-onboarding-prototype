using System.Diagnostics;
using System.Globalization;
using System.Net;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.HubSpot;

public sealed class ConsultantSyncTests
{
    private const string OwnerId = "34017316";

    /// <summary>HubSpot's lookup answer for a mail no owner has.</summary>
    private const string NoOwnerAnswer = """{"results":[]}""";

    /// <summary>HubSpot's lookup answer, in its measured shape.</summary>
    private const string OwnerAnswer =
        $$"""{"results":[{"id":"{{OwnerId}}","email":"louise@finobo.dk","type":"PERSON","firstName":"Louise","lastName":"","userId":1,"createdAt":"2026-10-14T08:00:00Z","updatedAt":"2026-10-14T08:00:00Z","archived":false}]}""";

    private const string Photo = "data:image/jpeg;base64,cGhvdG8=";

    private const string NewPhoto = "data:image/png;base64,bmV3";

    /// <summary>Half past midnight on 7 November in Copenhagen, still the 6th in UTC.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 23, 30, 0, TimeSpan.Zero);

    private static readonly DateOnly CopenhagenToday = new(2026, 11, 7);

    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Mixed case, as Graph gives it, which HubSpot is asked by unchanged.</summary>
    private static readonly MeetingConsultant Louise =
        new(Guid.Parse("0b1c2d3e-0000-4000-8000-000000000001"), "Louise", "Louise@Finobo.dk", LastName: "Berg");

    private static readonly MeetingConsultant Dennis = new(Guid.Parse("0b1c2d3e-0000-4000-8000-000000000002"), "Dennis", "dennis@finobo.dk");

    private static readonly MeetingConsultant Mette = new(Guid.Parse("0b1c2d3e-0000-4000-8000-000000000003"), "Mette", "mette@finobo.dk");

    private readonly ScriptedFinoboConsultantRepository _consultants = new();

    private readonly RecordingIssueReporter _issues = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_member_is_saved_with_todays_copenhagen_date_as_their_start_only_where_activation_is_on(bool activate)
    {
        await using var host = Host(HubSpot(), new GroupMembers([Louise, Dennis]), activate);

        await host.ConsultantSync.SyncAsync(Cancellation);

        DateOnly? activeFrom = activate ? CopenhagenToday : null;
        Assert.Equal([(Louise, activeFrom), (Dennis, activeFrom)], _consultants.SavedMembers);
    }

    [Fact]
    public async Task Only_a_member_without_an_owner_id_is_looked_up_by_their_mail_and_the_owner_found_is_stored()
    {
        _consultants.OwnerIds[Dennis.Id] = "34017299";
        await using var host = Host(HubSpot(), new GroupMembers([Louise, Dennis]));

        await host.ConsultantSync.SyncAsync(Cancellation);

        var lookup = Assert.Single(host.Calls);
        Assert.Equal(("/" + ConsultantSync.OwnersPath, "?email=Louise%40Finobo.dk&limit=1"), (lookup.Uri.AbsolutePath, lookup.Uri.Query));
        Assert.Equal(new Dictionary<Guid, string?> { [Louise.Id] = OwnerId, [Dennis.Id] = "34017299" }, _consultants.OwnerIds);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_member_who_is_no_owner_keeps_no_owner_id_raises_nothing_and_is_asked_about_again_on_the_next_run()
    {
        await using var host = Host(HubSpot(_ => Ok(NoOwnerAnswer)), new GroupMembers([Louise]));

        await host.ConsultantSync.SyncAsync(Cancellation);
        await host.ConsultantSync.SyncAsync(Cancellation);

        Assert.Equal(2, host.Calls.Count);
        Assert.Null(_consultants.OwnerIds[Louise.Id]);
        Assert.Empty(_issues.Captured);
    }

    // Louise's and Mette's lookups fail between Dennis's, so a failure neither stops the run nor raises an issue each.
    [Theory]
    [InlineData("403", "Http", 403)]
    [InlineData("429", "Http", 429)]
    [InlineData("503", "Http", 503)]
    [InlineData("timeout", "Timeout", null)]
    public async Task Failed_lookups_raise_one_issue_per_run_without_identifiers_and_the_other_members_are_still_looked_up(
        string failure,
        string kind,
        int? status)
    {
        var logger = new RecordingLogger<ConsultantSync>();
        await using var host = Host(
            HubSpot(request => request.Uri.Query.Contains("dennis", StringComparison.Ordinal) ? Ok(OwnerAnswer) : Failed(failure)),
            new GroupMembers([Louise, Dennis, Mette]),
            logger: logger);

        await host.ConsultantSync.SyncAsync(Cancellation);

        Assert.Equal(new Dictionary<Guid, string?> { [Louise.Id] = null, [Dennis.Id] = OwnerId, [Mette.Id] = null }, _consultants.OwnerIds);
        var issue = Assert.Single(_issues.Captured);
        Assert.Equal((true, ConsultantSync.LookupFailedIssue), (issue.IsError, issue.Message));
        Assert.Equal(new Dictionary<string, object?> { ["exceptionType"] = nameof(HubSpotException), ["kind"] = kind, ["status"] = status }, issue.Context);
        Assert.All(
            logger.Entries.SelectMany(entry => entry.Fields.Values.Select(value => $"{value}").Append(entry.Message)),
            text => Assert.False(text.Contains("finobo.dk", StringComparison.OrdinalIgnoreCase) || text.Contains(Louise.Id.ToString(), StringComparison.Ordinal), text));
    }

    // Dennis had a photo, so a photo Graph no longer has is cleared.
    [Fact]
    public async Task Each_members_photo_is_stored_as_graph_has_it_and_none_where_graph_has_none()
    {
        _consultants.Photos[Dennis.Id] = Photo;
        await using var host = Host(HubSpot(), new GroupMembers([Louise, Dennis], photo: id => id == Louise.Id ? Photo : null));

        await host.ConsultantSync.SyncAsync(Cancellation);

        Assert.Equal(new Dictionary<Guid, string?> { [Louise.Id] = Photo, [Dennis.Id] = null }, _consultants.Photos);
        Assert.Empty(_issues.Captured);
    }

    // Louise's and Mette's photos fail between Dennis's, read from Graph or saved, so a failure neither stops the run nor
    // raises an issue each, and Louise's new photo never replaces her stored one.
    [Theory]
    [InlineData("read")]
    [InlineData("save")]
    public async Task Failed_photos_keep_the_stored_photos_raise_one_issue_per_run_and_the_other_members_photos_are_still_stored(string step)
    {
        var cause = GraphFailureException.NoImage([HttpStatusCode.Forbidden]);
        var readFailure = new BadGatewayException(GraphMeetingScheduler.PhotoReadFailed, cause);
        var saveFailure = new InternalErrorException("The consultant's photo could not be saved", new InvalidOperationException());
        var logger = new RecordingLogger<ConsultantSync>();
        _consultants.Photos[Louise.Id] = Photo;
        if (step == "save")
        {
            _consultants.PhotoSaveFailures[Louise.Id] = saveFailure;
            _consultants.PhotoSaveFailures[Mette.Id] = saveFailure;
        }

        await using var host = Host(
            HubSpot(),
            new GroupMembers([Louise, Dennis, Mette], photo: id => id == Dennis.Id ? Photo : step == "save" ? NewPhoto : throw readFailure),
            logger: logger);

        await host.ConsultantSync.SyncAsync(Cancellation);

        Assert.Equal(new Dictionary<Guid, string?> { [Louise.Id] = Photo, [Dennis.Id] = Photo }, _consultants.Photos);
        var issue = Assert.Single(_issues.Captured);
        Assert.Equal((true, ConsultantSync.PhotoFailedIssue), (issue.IsError, issue.Message));
        Assert.Equal(
            step == "read"
                ? new Dictionary<string, object?> { ["exceptionType"] = nameof(BadGatewayException), ["cause"] = cause.Message }
                : new Dictionary<string, object?> { ["exceptionType"] = nameof(InternalErrorException), ["causeType"] = nameof(InvalidOperationException) },
            issue.Context);
        Assert.All(
            logger.Entries.SelectMany(entry => entry.Fields.Values.Select(value => $"{value}").Append(entry.Message)),
            text => Assert.False(text.Contains("finobo.dk", StringComparison.OrdinalIgnoreCase) || text.Contains("base64", StringComparison.Ordinal), text));
    }

    // Graph's statuses and error code tell a missing right from an outage, and the scheduler describes them in its own words.
    [Fact]
    public async Task A_graph_failure_raises_an_issue_with_the_schedulers_description_of_it_and_saves_nothing()
    {
        var cause = GraphFailureException.NoBookableMember(3);
        await using var host = Host(HubSpot(), new GroupMembers([], new BadGatewayException("Graph failed", cause)));

        await host.ConsultantSync.SyncAsync(Cancellation);

        var issue = Assert.Single(_issues.Captured);
        Assert.Equal((true, ConsultantSync.SyncFailedIssue), (issue.IsError, issue.Message));
        Assert.Equal(new Dictionary<string, object?> { ["exceptionType"] = nameof(BadGatewayException), ["cause"] = cause.Message }, issue.Context);
        Assert.Empty(_consultants.SavedMembers);
    }

    [Fact]
    public async Task A_database_failure_raises_an_issue_with_the_types_only_and_looks_up_nothing()
    {
        _consultants.Failure = new InternalErrorException("The consultant could not be saved", new InvalidOperationException());
        await using var host = Host(HubSpot(), new GroupMembers([Louise]));

        await host.ConsultantSync.SyncAsync(Cancellation);

        var issue = Assert.Single(_issues.Captured);
        Assert.Equal(
            new Dictionary<string, object?> { ["exceptionType"] = nameof(InternalErrorException), ["causeType"] = nameof(InvalidOperationException) },
            issue.Context);
        Assert.Empty(host.Calls);
    }

    // A stop is no failure, so it raises nothing and ends the run.
    [Fact]
    public async Task A_stop_while_the_members_are_read_raises_no_issue()
    {
        using var stop = new CancellationTokenSource();
        var members = new GroupMembers([Louise], waitsForStop: true);
        await using var host = Host(HubSpot(), members);

        var run = host.ConsultantSync.SyncAsync(stop.Token);
        Assert.True(await members.Read.WaitAsync(RunTimeout, Cancellation));
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Empty(_issues.Captured);
    }

    // The limiter refills a second after it is built, here after the stopwatch starts, so the lookup that finds the
    // first second's calls spent waits at least that long.
    [Fact]
    public async Task A_lookup_waits_for_the_call_budget_the_upload_shares()
    {
        await using var host = Host(HubSpot(), new GroupMembers([Louise]));
        var stopwatch = Stopwatch.StartNew();
        for (var call = 0; call < HubSpotCallBudget.CallsPerSecond; call++)
        {
            await host.Budget.CallAsync(Cancellation);
        }

        await host.ConsultantSync.SyncAsync(Cancellation);

        Assert.Single(host.Calls);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(950), $"The lookup took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task Syncs_at_start_and_again_each_interval()
    {
        var clock = new ManualClock(Now);
        var members = new GroupMembers([Louise]);
        await using var host = Host(HubSpot(), members, clock: clock);
        var sync = host.ConsultantSync;

        await sync.StartAsync(Cancellation);
        Assert.True(await members.Read.WaitAsync(RunTimeout, Cancellation));
        Assert.Equal([ConsultantSync.Interval], clock.Armed);

        clock.Advance(ConsultantSync.Interval);
        Assert.True(await members.Read.WaitAsync(RunTimeout, Cancellation));
        await sync.StopAsync(Cancellation);
    }

    // Every lookup answers the owner unless lookup says otherwise.
    private static RecordingHttpHandler HubSpot(Func<RecordedRequest, HttpResponseMessage>? lookup = null) =>
        HubSpotTestHost.ConfirmingThen((request, _) => Task.FromResult(lookup?.Invoke(request) ?? Ok(OwnerAnswer)));

    private static HttpResponseMessage Ok(string body) => RecordingHttpHandler.Response(HttpStatusCode.OK, body);

    // A thrown cancellation is how HttpClient reports its own timeout.
    private static HttpResponseMessage Failed(string failure) =>
        failure == "timeout"
            ? throw new TaskCanceledException()
            : RecordingHttpHandler.Response((HttpStatusCode)int.Parse(failure, CultureInfo.InvariantCulture), "{}");

    private HubSpotTestHost Host(
        RecordingHttpHandler handler,
        GroupMembers members,
        bool activate = false,
        TimeProvider? clock = null,
        RecordingLogger<ConsultantSync>? logger = null) =>
        HubSpotTestHost.Syncing(handler, members, _consultants, _issues, clock ?? new FixedClock(Now), activate, logger);

    /// <summary>The consultant group as Graph lists it, or the failure reading it throws, and each member's photo; every other call is unused.</summary>
    /// <param name="waitsForStop">Whether a read waits until the run's token is cancelled.</param>
    /// <param name="photo">Each member's photo, or the failure reading it throws; none where it is not given.</param>
    private sealed class GroupMembers(
        IReadOnlyList<MeetingConsultant> members,
        Exception? failure = null,
        bool waitsForStop = false,
        Func<Guid, string?>? photo = null) : IMeetingScheduler
    {
        /// <summary>Released on each read of the members.</summary>
        internal SemaphoreSlim Read { get; } = new(0);

        public async Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken)
        {
            Read.Release();

            if (waitsForStop)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return failure is null ? members : throw failure;
        }

        public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) => Task.FromResult(photo?.Invoke(consultantId));

        public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeetingBookingAttempt> BookAsync(
            Guid attemptId,
            MeetingAttendee attendee,
            DateTimeOffset startsAt,
            Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
