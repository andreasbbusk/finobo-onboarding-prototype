using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.HubSpot;

public sealed class ContactWriteHandlerTests
{
    private const string Email = "anna@example.dk";

    private const string EventId = "AAMkAGI1AAAt9AHjAAA=";

    private const string FoundContactId = "101";

    private const string CreatedContactId = "906277183692";

    private const string MeetingId = "535240169686";

    /// <summary>The consultant's owner id, as the table holds it.</summary>
    private const string OwnerId = "34017316";

    private const string EmptySearchAnswer = """{"total":0,"results":[]}""";

    private static readonly string SearchAnswer = $$$"""{"total":1,"results":[{"id":"{{{FoundContactId}}}","properties":{}}]}""";

    private static readonly string UpsertAnswer =
        $$"""{"completedAt":"2026-11-05T20:14:03.412Z","status":"COMPLETE","startedAt":"2026-11-05T20:14:03.301Z","results":[{"id":"{{MeetingId}}","properties":{},"new":true}]}""";

    private static readonly string AssociationAnswer =
        $$$"""{"completedAt":"2026-11-05T20:14:03.655Z","status":"COMPLETE","startedAt":"2026-11-05T20:14:03.580Z","results":[{"from":{"id":"{{{MeetingId}}}"},"to":{"id":"{{{FoundContactId}}}"},"associationSpec":{"associationCategory":"HUBSPOT_DEFINED","associationTypeId":200}},{"from":{"id":"{{{FoundContactId}}}"},"to":{"id":"{{{MeetingId}}}"},"associationSpec":{"associationCategory":"HUBSPOT_DEFINED","associationTypeId":199}}]}""";

    private static readonly DateTimeOffset StartsAt = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The test clock's instant.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);

    /// <summary>When the booking's write was queued; not the test clock's instant, so a time taken while processing would show.</summary>
    private static readonly DateTimeOffset QueuedAt = new(2026, 11, 5, 8, 30, 0, 500, TimeSpan.Zero);

    /// <summary>The booked consultant's Entra object id.</summary>
    private static readonly Guid ConsultantId = Guid.Parse("0b1c2d3e-0000-4000-8000-000000000002");

    /// <summary>A Graph booking's write, with its meeting and consultant.</summary>
    private static readonly ContactWrite Write = BookingWith(ConsultantId);

    private static readonly ServiceBusMessage BookingMessage = ContactWriteMessage.From(Write);

    private readonly RecordingLogger<ServiceBusSettlement> _logger = new();

    /// <summary>The issues the upload raises.</summary>
    private readonly RecordingIssueReporter _issues = new();

    /// <summary>The consultant table, empty unless a test stores a row.</summary>
    private readonly ScriptedFinoboConsultantRepository _consultants = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_found_contact_gets_the_meeting_upserted_and_associated_before_its_update()
    {
        StoreOwner();
        using var host = Host(HubSpot(SearchAnswer));

        var args = await SettleAsync(host);

        Assert.Equal("complete", args.Settlement);
        Assert.Collection(
            host.Calls,
            search => Assert.EndsWith(ContactWriteHandler.SearchPath, search.Uri.AbsolutePath, StringComparison.Ordinal),
            AssertUpsert,
            association => AssertAssociation(association, FoundContactId),
            update =>
            {
                Assert.Equal((HttpMethod.Patch, $"/{ContactWriteHandler.ContactsPath}/{FoundContactId}"), (update.Method, update.Uri.AbsolutePath));
                Assert.Equal($"https://api.hubapi.com/{ContactWriteHandler.ContactsPath}/{{id}}", update.SpanUrl);
                Assert.Equal(WithOwnerId(Write.Properties), Strings(Properties(update)));
            });
    }

    [Fact]
    public async Task A_redelivered_booking_sends_the_queued_booking_time_again_on_the_contact_update_and_adds_no_call()
    {
        StoreOwner();
        using var host = Host(HubSpot(SearchAnswer));

        await SettleAsync(host);
        await SettleAsync(host, BookingMessage, deliveryCount: 2);

        Assert.Equal(["search", "upsert", "associate", "update", "search", "upsert", "associate", "update"], host.Calls.Select(Name));
        Assert.All(
            host.Calls.Where(call => Name(call) == "update"),
            update => Assert.Equal("1793867400500", (string?)Properties(update)[ContactPropertyNames.SelfBookedAt]));
    }

    [Fact]
    public async Task An_unknown_contact_is_created_first_and_the_meeting_associated_with_it_without_an_update()
    {
        StoreOwner();
        using var host = Host(HubSpot(EmptySearchAnswer));

        var args = await SettleAsync(host);

        Assert.Equal("complete", args.Settlement);
        Assert.Collection(
            host.Calls,
            search => Assert.EndsWith(ContactWriteHandler.SearchPath, search.Uri.AbsolutePath, StringComparison.Ordinal),
            create =>
            {
                Assert.Equal((HttpMethod.Post, "/" + ContactWriteHandler.ContactsPath), (create.Method, create.Uri.AbsolutePath));
                Assert.Equal(Write.Properties[ContactPropertyNames.ConversionPoint], (string?)Properties(create)[ContactPropertyNames.ConversionPoint]);
            },
            AssertUpsert,
            association => AssertAssociation(association, CreatedContactId));
    }

    [Fact]
    public async Task A_failed_association_ends_the_delivery_before_the_update_and_the_next_upserts_the_same_meeting()
    {
        StoreOwner();
        var associations = 0;
        using var host = HubSpotTestHost.With(HubSpot(
            SearchAnswer,
            associate: () => ++associations == 1 ? RecordingHttpHandler.Response(HttpStatusCode.ServiceUnavailable, "{}") : Ok(AssociationAnswer)));
        using var budget = new HubSpotCallBudget();
        var ownerLookup = new ConsultantOwnerLookup(_consultants, _issues, NullLogger<ConsultantOwnerLookup>.Instance);
        var handler = new ContactWriteHandler(host.Transport, budget, ownerLookup);
        var redeliveredWrite = ContactWriteMessage.Read(BookingMessage.Body)!;

        var firstOutcome = await handler.HandleAsync(redeliveredWrite, Cancellation);
        var secondOutcome = await handler.HandleAsync(redeliveredWrite, Cancellation);

        Assert.Equal((UploadOutcome.Verdict.Transient, "meetings.associate", 503), (firstOutcome.Ruling, firstOutcome.Operation, firstOutcome.Status));
        Assert.Equal(UploadOutcome.Verdict.Delivered, secondOutcome.Ruling);
        Assert.Equal(["search", "upsert", "associate", "search", "upsert", "associate", "update"], host.Calls.Select(Name));
        Assert.Single(host.Calls.Where(IsUpsert).Select(upsert => upsert.Body).Distinct());
    }

    // The last row's category echoes the input, which no dead letter may carry.
    [Theory]
    [InlineData("meetings.upsert", 2, "VALIDATION_ERROR", "VALIDATION_ERROR")]
    [InlineData("meetings.associate", 3, "VALIDATION_ERROR", "VALIDATION_ERROR")]
    [InlineData("meetings.upsert", 2, Email, "")]
    public async Task A_meeting_call_answered_without_a_result_is_rejected_with_its_category_before_the_update(
        string refusedOperation,
        int calls,
        string errorCategory,
        string deadLetterCategory)
    {
        StoreOwner();
        HttpResponseMessage Refusal() => RecordingHttpHandler.Response(
            HttpStatusCode.MultiStatus,
            $$"""{"status":"COMPLETE","results":[],"numErrors":1,"errors":[{"status":"error","category":"{{errorCategory}}"}]}""");
        using var host = Host(refusedOperation == "meetings.upsert"
            ? HubSpot(SearchAnswer, upsert: Refusal)
            : HubSpot(SearchAnswer, associate: Refusal));

        var args = await SettleAsync(host);

        Assert.Equal(("dead-letter", Redelivery.RejectedReason), (args.Settlement, args.DeadLetterReason));
        Assert.Equal($"operation={refusedOperation} status= category={deadLetterCategory}", args.DeadLetterDescription);
        Assert.Equal(calls, host.Calls.Count);
    }

    // Each takes a search, which counts as a call, and three calls: sixteen calls is one past the second's budget.
    [Fact]
    public async Task Four_booked_meetings_in_one_second_wait_for_the_call_budget()
    {
        StoreOwner();
        var stopwatch = Stopwatch.StartNew();
        using var host = Host(HubSpot(SearchAnswer));

        for (var booking = 0; booking < 4; booking++)
        {
            await SettleAsync(host);
        }

        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(750), $"Four booked meetings took {stopwatch.Elapsed}.");
    }

    // The sync fills the id once a day, so a redelivery within the write's retries would find none either.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_consultant_without_an_owner_id_in_the_table_dead_letters_the_write_unwritten_with_an_issue(bool hasRow)
    {
        if (hasRow)
        {
            _consultants.OwnerIds[ConsultantId] = null;
        }

        using var host = Host(HubSpot(SearchAnswer));

        var args = await SettleAsync(host);

        Assert.Equal(("dead-letter", Redelivery.RejectedReason), (args.Settlement, args.DeadLetterReason));
        Assert.Equal("operation=consultants.owner status= category=", args.DeadLetterDescription);
        Assert.Empty(host.Calls);
        Assert.Equal([ConsultantOwnerLookup.NotAnOwnerIssue, ServiceBusSettlement.GaveUpIssue], _issues.Captured.Select(issue => issue.Message));
        Assert.Equal(new Dictionary<string, object?> { ["consultantId"] = ConsultantId }, _issues.Captured[0].Context);
        Assert.All(_issues.Captured, issue => Assert.True(issue.IsError, issue.Message));
    }

    // Graph books only a member, so this is a message queued without one.
    [Fact]
    public async Task A_meeting_without_its_consultants_id_is_dead_lettered_unwritten_with_an_issue_of_its_own()
    {
        using var host = Host(HubSpot(SearchAnswer));
        var write = Write with { Meeting = Write.Meeting! with { ConsultantId = null } };

        var args = await SettleAsync(host, ContactWriteMessage.From(write));

        Assert.Equal(("dead-letter", Redelivery.RejectedReason), (args.Settlement, args.DeadLetterReason));
        Assert.Empty(host.Calls);
        Assert.Equal(
            (true, ConsultantOwnerLookup.MissingConsultantIssue, (object?)null),
            (_issues.Captured[0].IsError, _issues.Captured[0].Message, _issues.Captured[0].Context!["consultantId"]));
    }

    // Settled on the last delivery, so the transient failure dead-letters as retries exhausted rather than backing off.
    [Fact]
    public async Task A_table_that_cannot_be_read_writes_nothing_and_raises_an_issue_without_identifiers()
    {
        _consultants.Failure = new InternalErrorException("The consultant could not be read");
        using var host = Host(HubSpot(SearchAnswer));

        var args = await SettleAsync(host, BookingMessage, HubSpotTestHost.MaxDeliveryCount);

        Assert.Equal(("dead-letter", Redelivery.RetriesExhaustedReason), (args.Settlement, args.DeadLetterReason));
        Assert.Equal("operation=consultants.read status= category=", args.DeadLetterDescription);
        Assert.Empty(host.Calls);
        Assert.Equal([ConsultantOwnerLookup.LookupFailedIssue, ServiceBusSettlement.GaveUpIssue], _issues.Captured.Select(issue => issue.Message));
        Assert.Equal(new Dictionary<string, object?> { ["exceptionType"] = nameof(InternalErrorException) }, _issues.Captured[0].Context);
    }

    // A log line reaches Sentry as a breadcrumb the scrubber never sees.
    [Fact]
    public async Task The_owner_lookup_logs_warnings_without_the_consultants_id()
    {
        var logger = new RecordingLogger<ConsultantOwnerLookup>();
        var ownerLookup = new ConsultantOwnerLookup(_consultants, _issues, logger);

        await ownerLookup.OwnerIdAsync(Write.Meeting!, Cancellation);
        _consultants.Failure = new InternalErrorException("The consultant could not be read");
        await ownerLookup.OwnerIdAsync(Write.Meeting!, Cancellation);

        Assert.Equal([LogLevel.Warning, LogLevel.Warning], logger.Entries.Select(entry => entry.Level));
        Assert.All(
            logger.Entries.SelectMany(entry => entry.Fields.Values.Select(value => $"{value}").Append(entry.Message)),
            text => Assert.DoesNotContain(ConsultantId.ToString(), text, StringComparison.OrdinalIgnoreCase));
    }

    // The owner joins the update that writes the conversion point, so it is there before the portal's workflow reads it.
    [Theory]
    [InlineData("{}", "update", OwnerId)]
    [InlineData($$"""{"{{FirstTouchProperties.OwnerId}}":"34516422"}""", "update", null)]
    [InlineData(null, "create", OwnerId)]
    public async Task The_meeting_always_carries_the_owner_and_the_contact_only_where_it_has_none(
        string? contactProperties,
        string contactWrite,
        string? contactOwnerId)
    {
        StoreOwner();
        using var host = Host(HubSpot(contactProperties is null
            ? EmptySearchAnswer
            : $$$"""{"total":1,"results":[{"id":"{{{FoundContactId}}}","properties":{{{contactProperties}}}}]}"""));

        await SettleAsync(host, BookingMessage);

        var contact = host.Calls.Single(call => Name(call) == contactWrite);
        Assert.Equal(OwnerId, OwnerOn(host.Calls.Single(IsUpsert)));
        Assert.Equal(contactOwnerId, OwnerOn(contact));
        Assert.Equal("Diamant: Selvbook", (string?)Properties(contact)[ContactPropertyNames.ConversionPoint]);
    }

    [Theory]
    [InlineData("upsert")]
    [InlineData("update")]
    public async Task A_write_HubSpot_refuses_with_the_owner_on_it_is_sent_once_and_dead_lettered_without_an_owner_issue(string refusedCall)
    {
        StoreOwner();
        HttpResponseMessage Refusal() => RecordingHttpHandler.Response(HttpStatusCode.BadRequest, """{"category":"VALIDATION_ERROR"}""");
        using var host = Host(refusedCall == "upsert" ? HubSpot(SearchAnswer, upsert: Refusal) : HubSpot(SearchAnswer, update: Refusal));

        var args = await SettleAsync(host);

        Assert.Equal(("dead-letter", Redelivery.RejectedReason), (args.Settlement, args.DeadLetterReason));
        Assert.Equal(OwnerId, OwnerOn(Assert.Single(host.Calls, call => Name(call) == refusedCall)));
        Assert.Equal(ServiceBusSettlement.GaveUpIssue, Assert.Single(_issues.Captured).Message);
    }

    [Theory]
    [InlineData(MeetingBookingOutcome.AlreadyBooked, EventId)]
    [InlineData(MeetingBookingOutcome.Booked, null)]
    public async Task A_booking_without_a_meeting_of_its_own_looks_up_no_owner(MeetingBookingOutcome outcome, string? eventId)
    {
        _consultants.Failure = new InternalErrorException("A read would raise an issue");
        using var host = Host(HubSpot(SearchAnswer));

        await SettleAsync(host, ContactWriteMessage.From(BookingWith(ConsultantId, outcome, eventId)));

        Assert.Equal(["search", "update"], host.Calls.Select(Name));
        Assert.Null(OwnerOn(host.Calls[1]));
        Assert.Empty(_issues.Captured);
    }

    // Search answers with the page; the create, the upsert, the association and the update as HubSpot does; anything else 400.
    private static RecordingHttpHandler HubSpot(
        string page,
        Func<HttpResponseMessage>? upsert = null,
        Func<HttpResponseMessage>? associate = null,
        Func<HttpResponseMessage>? update = null) =>
        HubSpotTestHost.ConfirmingThen((request, _) => Task.FromResult(Name(request) switch
        {
            "search" => Ok(page),
            "create" => Ok($$"""{"id":"{{CreatedContactId}}"}"""),
            "upsert" => upsert?.Invoke() ?? Ok(UpsertAnswer),
            "associate" => associate?.Invoke() ?? Ok(AssociationAnswer),
            "update" => update?.Invoke() ?? Ok($$"""{"id":"{{FoundContactId}}"}"""),
            _ => RecordingHttpHandler.Response(HttpStatusCode.BadRequest, """{"category":"VALIDATION_ERROR"}"""),
        }));

    private static string Name(RecordedRequest request) => (request.Method.Method, request.Uri.AbsolutePath) switch
    {
        ("POST", "/" + ContactWriteHandler.SearchPath) => "search",
        ("POST", "/" + ContactWriteHandler.ContactsPath) => "create",
        ("POST", "/" + ContactWriteHandler.MeetingUpsertPath) => "upsert",
        ("PUT", var path) when path.StartsWith("/crm/v4/objects/meetings/", StringComparison.Ordinal) => "associate",
        ("PATCH", _) => "update",
        _ => "unknown",
    };

    private static HttpResponseMessage Ok(string body) => RecordingHttpHandler.Response(HttpStatusCode.OK, body);

    private static bool IsUpsert(RecordedRequest request) => Name(request) == "upsert";

    private static void AssertUpsert(RecordedRequest upsert)
    {
        Assert.True(IsUpsert(upsert));
        var input = Assert.Single(JsonNode.Parse(upsert.Body!)!["inputs"]!.AsArray())!;
        Assert.Equal((MeetingPropertyNames.UniqueId, EventId), ((string?)input["idProperty"], (string?)input["id"]));
        Assert.Equal(WithOwnerId(Write.Meeting!.Properties), Strings(input["properties"]!.AsObject()));
    }

    private static void AssertAssociation(RecordedRequest association, string contactId)
    {
        Assert.Equal(
            (HttpMethod.Put, $"/crm/v4/objects/meetings/{MeetingId}/associations/default/contacts/{contactId}"),
            (association.Method, association.Uri.AbsolutePath));
        Assert.Equal($"https://api.hubapi.com/{ContactWriteHandler.AssociatePath}", association.SpanUrl);
        Assert.Null(association.Body);
    }

    private static JsonObject Properties(RecordedRequest write) => JsonNode.Parse(write.Body!)!["properties"]!.AsObject();

    private static Dictionary<string, string> Strings(JsonObject properties) =>
        properties.ToDictionary(property => property.Key, property => (string)property.Value!, StringComparer.Ordinal);

    /// <summary>Settles <see cref="BookingMessage"/> on its first delivery.</summary>
    private static Task<RecordingSessionMessageArgs> SettleAsync(HubSpotTestHost host) => SettleAsync(host, BookingMessage);

    /// <summary>A booking's write with the consultant <paramref name="consultantId"/>.</summary>
    private static ContactWrite BookingWith(Guid consultantId, MeetingBookingOutcome outcome = MeetingBookingOutcome.Booked, string? eventId = EventId) =>
        SelfBookingWrite.From(
            Email,
            new MeetingBooking(outcome, new MeetingSlot(StartsAt, StartsAt.AddMinutes(30)), new MeetingConsultant(consultantId, "Louise", "louise@finobo.dk"), eventId),
            QueuedAt);

    /// <summary>The <c>hubspot_owner_id</c> a meeting upsert or contact write sent; null where it sent none.</summary>
    private static string? OwnerOn(RecordedRequest write) =>
        (string?)(Name(write) == "upsert" ? JsonNode.Parse(write.Body!)!["inputs"]![0]!["properties"] : Properties(write))![FirstTouchProperties.OwnerId];

    /// <summary><paramref name="properties"/> with <see cref="OwnerId"/> as <c>hubspot_owner_id</c>.</summary>
    private static Dictionary<string, string> WithOwnerId(IReadOnlyDictionary<string, string> properties) =>
        new(properties, StringComparer.Ordinal) { [FirstTouchProperties.OwnerId] = OwnerId };

    /// <summary>Settles <paramref name="message"/> on its <paramref name="deliveryCount"/>th delivery and hands back what it was settled as.</summary>
    private static async Task<RecordingSessionMessageArgs> SettleAsync(HubSpotTestHost host, ServiceBusMessage message, int deliveryCount = 1)
    {
        var args = RecordingSessionMessageArgs.For(message, Cancellation, deliveryCount);
        await host.Settlement.SettleAsync(args).WaitAsync(TimeSpan.FromSeconds(10), Cancellation);

        return args;
    }

    /// <summary>Stores the consultant's row with <see cref="OwnerId"/>.</summary>
    private void StoreOwner() => _consultants.OwnerIds[ConsultantId] = OwnerId;

    /// <summary>The upload over <paramref name="handler"/>, on the test clock, issues and consultant table.</summary>
    private HubSpotTestHost Host(RecordingHttpHandler handler) =>
        HubSpotTestHost.Uploading(handler, _logger, new FixedClock(Now), _issues, _consultants);
}
