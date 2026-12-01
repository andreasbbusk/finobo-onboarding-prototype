using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.ServiceBus;

public sealed class ServiceBusSettlementTests
{
    private const string Email = "anna@example.dk";

    private const string ContactId = "101";

    private const string NoContact = """{"total":0,"results":[]}""";

    private const string Category = "VALIDATION_ERROR";

    private static readonly string FoundContact =
        $$$"""{"total":1,"results":[{"id":"{{{ContactId}}}","properties":{"email":"{{{Email}}}"}}]}""";

    private const string LandingPage = "https://finobo.dk/?utm_source=google";

    // Holds a gclid and a blank landing page, plus campaign fields an update still overwrites.
    private static readonly string AttributedContact = $$$"""
        {"total":1,"results":[{"id":"{{{ContactId}}}","properties":{
          "{{{FirstTouchProperties.Gclid}}}":"gclid-0","{{{FirstTouchProperties.LandingPage}}}":"",
          "utm_source__c":"facebook","konverteringspunkt__c":"Diamant: Selvbook"}}]}
        """;

    private static readonly ServiceBusMessage Attributed = ContactWriteMessage.From(
        new ContactWrite(Email, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [FirstTouchProperties.Gclid] = "gclid-1",
            [FirstTouchProperties.LandingPage] = LandingPage,
            ["utm_source__c"] = "google",
            ["konverteringspunkt__c"] = "Platform_Onboarding",
        }));

    // HubSpot's error message can echo the address, which no log line may carry.
    private static readonly string Refusal =
        $$"""{"status":"error","message":"Email {{Email}} is invalid","category":"{{Category}}"}""";

    // Bounds a settlement that should finish, so one held up fails instead of hanging.
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static readonly ServiceBusMessage Queued = Message(Email);

    private readonly RecordingLogger<ServiceBusSettlement> _logger = new();

    private readonly RecordingIssueReporter _issues = new();

    private readonly ManualClock _clock = new(DateTimeOffset.UnixEpoch);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unknown_email_is_searched_then_created_as_a_subscriber_and_completed()
    {
        using var host = Host(HubSpot(NoContact));

        var args = await SettleAsync(host, Queued);

        Assert.Equal("complete", args.Settlement);
        Assert.Collection(
            host.Calls,
            AssertSearch,
            create =>
            {
                Assert.Equal((HttpMethod.Post, "/crm/v3/objects/contacts"), (create.Method, create.Uri.AbsolutePath));
                var properties = Properties(create);
                Assert.Equal(Email, (string?)properties["email"]);
                Assert.Equal("subscriber", (string?)properties["lifecyclestage"]);
                Assert.Equal("Anna", (string?)properties["firstname"]);
            });
        AssertNoContactLogged();
    }

    [Fact]
    public async Task A_found_contact_is_updated_by_id_without_a_lifecycle_stage_and_completed()
    {
        using var host = Host(HubSpot(FoundContact));

        var args = await SettleAsync(host, Queued);

        Assert.Equal("complete", args.Settlement);
        Assert.Collection(
            host.Calls,
            AssertSearch,
            update =>
            {
                Assert.Equal(
                    (HttpMethod.Patch, $"/crm/v3/objects/contacts/{ContactId}"),
                    (update.Method, update.Uri.AbsolutePath));
                var properties = Properties(update);
                Assert.Equal("Anna", (string?)properties["firstname"]);
                Assert.False(properties.ContainsKey("lifecyclestage"));
            });
        AssertNoContactLogged();
    }

    [Fact]
    public async Task An_update_leaves_out_first_touch_the_contact_holds_and_overwrites_the_campaign()
    {
        using var host = Host(HubSpot(AttributedContact));

        var args = await SettleAsync(host, Attributed);

        Assert.Equal("complete", args.Settlement);
        Assert.Collection(
            host.Calls,
            AssertSearch,
            update =>
            {
                var properties = Properties(update);
                Assert.False(properties.ContainsKey("gclid"));
                Assert.Equal(LandingPage, (string?)properties["landing_page"]);
                Assert.Equal("google", (string?)properties["utm_source__c"]);
                Assert.Equal("Platform_Onboarding", (string?)properties["konverteringspunkt__c"]);
            });
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.Conflict, 2, 2)]
    [InlineData(HttpStatusCode.TooManyRequests, HttpStatusCode.OK, HubSpotTestHost.MaxDeliveryCount - 1, 16)]
    public async Task A_transient_failure_waits_out_its_backoff_under_the_lock_then_abandons(
        HttpStatusCode search,
        HttpStatusCode write,
        int deliveryCount,
        int backoffMinutes)
    {
        using var host = Host(HubSpot(NoContact, search, write));
        var args = RecordingSessionMessageArgs.For(Queued, Cancellation, deliveryCount);

        var settling = host.Settlement.SettleAsync(args);
        await BackingOffAsync(settling);

        Assert.Equal([TimeSpan.FromMinutes(backoffMinutes)], _clock.Armed);
        _clock.Advance(TimeSpan.FromMinutes(backoffMinutes));
        await settling.WaitAsync(Guard, Cancellation);
        Assert.Equal("abandon", args.Settlement);
        var line = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal((int)(search == HttpStatusCode.OK ? write : search), line.Fields["Status"]);
        Assert.Equal(Category, line.Fields["Category"]);
        Assert.Empty(_issues.Captured);
        AssertNoContactLogged();
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, HubSpotTestHost.MaxDeliveryCount, Redelivery.RetriesExhaustedReason, "operation=contacts.create status=409 category=VALIDATION_ERROR")]
    [InlineData(HttpStatusCode.BadRequest, 1, Redelivery.RejectedReason, "operation=contacts.create status=400 category=VALIDATION_ERROR")]
    public async Task A_write_given_up_is_dead_lettered_with_one_issue_that_names_no_contact(
        HttpStatusCode write,
        int deliveryCount,
        string reason,
        string description)
    {
        using var host = Host(HubSpot(NoContact, write: write));

        var args = await SettleAsync(host, Queued, deliveryCount);

        Assert.Equal(("dead-letter", reason, description), (args.Settlement, args.DeadLetterReason, args.DeadLetterDescription));
        var issue = Assert.Single(_issues.Captured);
        Assert.Equal((true, ServiceBusSettlement.GaveUpIssue), (issue.IsError, issue.Message));
        Assert.Equal(
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = reason,
                ["operation"] = "contacts.create",
                ["status"] = (int)write,
                ["category"] = Category,
                ["messageId"] = Queued.MessageId,
                ["deliveryCount"] = deliveryCount,
            },
            issue.Context);
        AssertNoContactLogged();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"properties":{"firstname":"Anna"}}""")]
    [InlineData("""{"email":null,"properties":{}}""")]
    public async Task An_unreadable_body_dead_letters_without_calling_hubspot(string body)
    {
        using var host = Host(HubSpot(NoContact));

        var args = await SettleAsync(
            host,
            new ServiceBusMessage(body) { MessageId = Queued.MessageId, SessionId = Queued.SessionId });

        Assert.Equal(("dead-letter", Redelivery.RejectedReason), (args.Settlement, args.DeadLetterReason));
        Assert.Equal(ServiceBusSettlement.GaveUpIssue, Assert.Single(_issues.Captured).Message);
        Assert.Empty(host.Handler.Requests);
    }

    [Theory]
    [InlineData("lock lost")]
    [InlineData("stop")]
    public async Task An_interruption_mid_backoff_leaves_the_message_unsettled_and_raises_nothing(string interruption)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        using var host = Host(HubSpot(NoContact, write: HttpStatusCode.Conflict));
        var args = RecordingSessionMessageArgs.For(Queued, stop.Token, deliveryCount: 2);

        var settling = host.Settlement.SettleAsync(args);
        await BackingOffAsync(settling);
        await (interruption == "stop" ? stop.CancelAsync() : args.LoseSessionLockAsync());
        await settling.WaitAsync(Guard, Cancellation);

        Assert.Null(args.Settlement);
        Assert.Single(_logger.Entries, line => line.Level == LogLevel.Information);
        Assert.Empty(_issues.Captured);
        AssertNoContactLogged();
    }

    [Fact]
    public async Task A_dead_letter_that_fails_raises_no_issue()
    {
        using var host = Host(HubSpot(NoContact, write: HttpStatusCode.BadRequest));
        var args = RecordingSessionMessageArgs.For(Queued, Cancellation);
        args.SettlementFailure = new ServiceBusException("lost", ServiceBusFailureReason.SessionLockLost);

        await Assert.ThrowsAsync<ServiceBusException>(() => host.Settlement.SettleAsync(args));
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_cancellation_the_lock_did_not_cause_still_surfaces()
    {
        using var host = Host(HubSpot(FoundContact));
        var args = RecordingSessionMessageArgs.For(Queued, Cancellation);
        args.SettlementFailure = new TaskCanceledException();

        await Assert.ThrowsAsync<TaskCanceledException>(() => host.Settlement.SettleAsync(args));
    }

    [Fact]
    public async Task A_contact_backing_off_does_not_hold_up_another_contacts_write()
    {
        const string Stuck = "stuck@example.dk";
        using var host = Host(HubSpotTestHost.ConfirmingThen((request, _) => Task.FromResult(
            IsSearch(request) ? RecordingHttpHandler.Response(HttpStatusCode.OK, NoContact)
            : request.Body!.Contains(Stuck, StringComparison.Ordinal) ? RecordingHttpHandler.Response(HttpStatusCode.Conflict, Refusal)
            : RecordingHttpHandler.Response(HttpStatusCode.OK, "{}"))));
        var stuck = RecordingSessionMessageArgs.For(Message(Stuck), Cancellation);
        var other = RecordingSessionMessageArgs.For(Queued, Cancellation);

        var backingOff = host.Settlement.SettleAsync(stuck);
        await BackingOffAsync(backingOff);
        await host.Settlement.SettleAsync(other).WaitAsync(Guard, Cancellation);

        Assert.Equal("complete", other.Settlement);
        Assert.Null(stuck.Settlement);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await backingOff.WaitAsync(Guard, Cancellation);
        Assert.Equal("abandon", stuck.Settlement);
    }

    // Search answers with the given page or refusal; create and update answer with the write status.
    private static RecordingHttpHandler HubSpot(
        string page,
        HttpStatusCode search = HttpStatusCode.OK,
        HttpStatusCode write = HttpStatusCode.OK) =>
        HubSpotTestHost.ConfirmingThen((request, _) => Task.FromResult(
            IsSearch(request)
                ? RecordingHttpHandler.Response(search, search == HttpStatusCode.OK ? page : Refusal)
                : RecordingHttpHandler.Response(write, write == HttpStatusCode.OK ? "{}" : Refusal)));

    private static bool IsSearch(RecordedRequest request) =>
        request.Uri.AbsolutePath.EndsWith(ContactWriteHandler.SearchPath, StringComparison.Ordinal);

    private static ServiceBusMessage Message(string email) => ContactWriteMessage.From(
        new ContactWrite(email, new Dictionary<string, string>(StringComparer.Ordinal) { ["firstname"] = "Anna" }));

    private static async Task<RecordingSessionMessageArgs> SettleAsync(
        HubSpotTestHost host,
        ServiceBusMessage queued,
        int deliveryCount = 1)
    {
        var args = RecordingSessionMessageArgs.For(queued, Cancellation, deliveryCount);
        await host.Settlement.SettleAsync(args).WaitAsync(Guard, Cancellation);

        return args;
    }

    private HubSpotTestHost Host(RecordingHttpHandler handler) => HubSpotTestHost.Uploading(handler, _logger, _clock, _issues);

    // The settlement runs on its own until it logs the retry and arms its backoff; only then may the clock be wound.
    private async Task BackingOffAsync(Task settling)
    {
        var waited = Stopwatch.StartNew();

        while (!settling.IsCompleted && (_logger.Entries.Count == 0 || _clock.Armed.Count == 0) && waited.Elapsed < Guard)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), Cancellation);
        }

        Assert.False(settling.IsCompleted);
        Assert.NotEmpty(_clock.Armed);
    }

    private static void AssertSearch(RecordedRequest search)
    {
        Assert.Equal((HttpMethod.Post, "/crm/v3/objects/contacts/search"), (search.Method, search.Uri.AbsolutePath));
        var body = JsonNode.Parse(search.Body!)!;
        var filter = body["filterGroups"]![0]!["filters"]![0]!;
        Assert.Equal("email", (string?)filter["propertyName"]);
        Assert.Equal("EQ", (string?)filter["operator"]);
        Assert.Equal(Email, (string?)filter["value"]);
        Assert.Equal(1, (int?)body["limit"]);
        Assert.Equal(
            ["ga", "ga_session", "fbp", "fbc", "gcl_au", "ttp", "li_fat_id", "np_partnership_attr", "gclid", "gclid__c", "fbclid", "ttclid", "landing_page", "hubspot_owner_id"],
            body["properties"]!.AsArray().Select(name => (string?)name));
    }

    private static JsonObject Properties(RecordedRequest write) => JsonNode.Parse(write.Body!)!["properties"]!.AsObject();

    private void AssertNoContactLogged()
    {
        Assert.NotEmpty(_logger.Entries);
        Assert.All(_logger.Entries, line =>
        {
            Assert.Contains(Queued.MessageId, line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Email, line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Queued.SessionId, line.Message, StringComparison.Ordinal);
            Assert.Null(line.Exception);
        });
    }
}
