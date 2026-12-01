using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.ServiceBus;

public sealed class ServiceBusHubSpotUploadTests
{
    private const string Email = "anna@example.dk";

    // Shorter than the timeout, so a timeout that runs on the real clock fails here rather than passing late.
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(2);

    private static readonly string SessionId =
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Email)));

    [Fact]
    public async Task Each_lead_is_one_message_in_its_contacts_session_under_its_own_id()
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var issues = new RecordingIssueReporter();
        var upload = Upload(sender, issues, new RecordingLogger<ServiceBusHubSpotUpload>());

        await upload.SubmitLeadAsync(Lead(" Anna@Example.DK"));
        await upload.SubmitLeadAsync(Lead(Email));

        Assert.Equal(2, sender.Sent.Select(message => message.MessageId).Distinct(StringComparer.Ordinal).Count());
        Assert.All(sender.Sent, message => Assert.Equal(SessionId, message.SessionId));
        Assert.All(sender.Sent, message => Assert.True(Guid.TryParse(message.MessageId, out _)));
        var body = JsonNode.Parse(sender.Sent[0].Body.ToString())!;
        Assert.Equal(Email, (string?)body["email"]);
        Assert.Equal("Anna", (string?)body["properties"]!["firstname"]);
        Assert.Empty(issues.Captured);
    }

    [Fact]
    public async Task A_verified_number_is_one_message_in_its_contacts_session()
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var upload = Upload(sender, new RecordingIssueReporter(), new RecordingLogger<ServiceBusHubSpotUpload>());

        await upload.RecordVerifiedPhoneAsync(" Anna@Example.DK", "+4512345678");

        var message = Assert.Single(sender.Sent);
        Assert.Equal(SessionId, message.SessionId);
        Assert.Equal("+45 12 34 56 78", (string?)JsonNode.Parse(message.Body.ToString())!["properties"]!["phone"]);
    }

    [Fact]
    public async Task An_economic_check_answer_is_one_message_in_its_contacts_session()
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var upload = Upload(sender, new RecordingIssueReporter(), new RecordingLogger<ServiceBusHubSpotUpload>());

        await upload.RecordEconomicCheckAsync(" Anna@Example.DK", accepted: true);

        var message = Assert.Single(sender.Sent);
        Assert.Equal(SessionId, message.SessionId);
        Assert.Equal("Ja", (string?)JsonNode.Parse(message.Body.ToString())!["properties"]!["resultat__ja_nej_til_okonomitjek_2"]);
    }

    [Fact]
    public async Task A_calculation_is_one_message_in_its_contacts_session()
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var upload = Upload(sender, new RecordingIssueReporter(), new RecordingLogger<ServiceBusHubSpotUpload>());

        await upload.RecordCalculationAsync(Calculation(" Anna@Example.DK"));

        var message = Assert.Single(sender.Sent);
        Assert.Equal(SessionId, message.SessionId);
        Assert.Equal("Njalsgade 21", (string?)JsonNode.Parse(message.Body.ToString())!["properties"]!["address"]);
    }

    [Theory]
    [InlineData(MeetingBookingOutcome.Booked, "AAMkAGI1AAAt9AHjAAA=", "1793908800125")]
    [InlineData(MeetingBookingOutcome.AlreadyBooked, null, null)]
    public async Task A_self_booking_is_one_message_in_its_contacts_session_carrying_a_meeting_and_the_queue_time_only_when_it_booked_one(
        MeetingBookingOutcome outcome,
        string? calendarEventId,
        string? bookedAt)
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 5, 20, 0, 0, 125, TimeSpan.Zero));
        var upload = Upload(sender, new RecordingIssueReporter(), new RecordingLogger<ServiceBusHubSpotUpload>(), clock);
        var startsAt = DateTimeOffset.UnixEpoch;

        await upload.RecordSelfBookingAsync(
            " Anna@Example.DK",
            new MeetingBooking(outcome, new MeetingSlot(startsAt, startsAt.AddMinutes(30)), Consultant: null, calendarEventId),
            Guid.NewGuid());

        var message = Assert.Single(sender.Sent);
        var body = JsonNode.Parse(message.Body.ToString())!;
        Assert.Equal(SessionId, message.SessionId);
        Assert.Equal("Diamant: Selvbook", (string?)body["properties"]!["konverteringspunkt__c"]);
        Assert.Equal(calendarEventId, (string?)body["meeting"]?["calendarEventId"]);
        Assert.Equal(bookedAt, (string?)body["properties"]![ContactPropertyNames.SelfBookedAt]);
    }

    [Fact]
    public async Task A_send_that_never_answers_even_its_cancellation_is_given_up_at_its_timeout_and_reported_by_message_id()
    {
        // The SDK ignores the token while it opens its connection, so a hanging send ignores it too.
        var sender = new ScriptedServiceBusSender(_ => new TaskCompletionSource().Task);
        var issues = new RecordingIssueReporter();
        var logger = new RecordingLogger<ServiceBusHubSpotUpload>();
        var clock = new ManualClock(DateTimeOffset.UnixEpoch);
        var upload = Upload(sender, issues, logger, clock);

        var submitting = upload.SubmitLeadAsync(Lead(Email));
        clock.Advance(Timeouts.HubSpotUploadSend - TimeSpan.FromTicks(1));
        Assert.False(submitting.IsCompleted);
        Assert.Empty(issues.Captured);
        Assert.Empty(logger.Entries);

        clock.Advance(TimeSpan.FromTicks(1));
        await submitting.WaitAsync(Guard, TestContext.Current.CancellationToken);

        var messageId = Assert.Single(sender.Sent).MessageId;
        var issue = Assert.Single(issues.Captured);
        Assert.True(issue.IsError);
        Assert.Equal(
            new Dictionary<string, object?> { ["reason"] = nameof(TaskCanceledException), ["messageId"] = messageId },
            issue.Context);
        var line = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains(messageId, line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SessionId, line.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_send_reports_the_service_bus_reason_and_not_its_message(bool verifiedPhone)
    {
        var refused = new ServiceBusException($"Send for {Email} refused", ServiceBusFailureReason.ServiceBusy);
        var issues = new RecordingIssueReporter();
        var logger = new RecordingLogger<ServiceBusHubSpotUpload>();
        var upload = Upload(ScriptedServiceBusSender.Failing(refused), issues, logger);

        await (verifiedPhone ? upload.RecordVerifiedPhoneAsync(Email, "+4512345678") : upload.SubmitLeadAsync(Lead(Email)));

        Assert.Equal(nameof(ServiceBusFailureReason.ServiceBusy), Assert.Single(issues.Captured).Context!["reason"]);
        var line = Assert.Single(logger.Entries);
        Assert.Contains(nameof(ServiceBusFailureReason.ServiceBusy), line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Email, line.Message, StringComparison.Ordinal);
        Assert.Null(line.Exception);
    }

    private static ServiceBusHubSpotUpload Upload(
        ScriptedServiceBusSender sender,
        RecordingIssueReporter issues,
        RecordingLogger<ServiceBusHubSpotUpload> logger,
        TimeProvider? clock = null) =>
        new(sender, issues, clock ?? TimeProvider.System, logger);

    private static CalculationSubmission Calculation(string email) => new()
    {
        Email = email,
        Property = new EnrichedProperty
        {
            Address = "Njalsgade 21",
            ZipCode = 2300,
            City = "København S",
            PropertyType = null,
            SquareMeters = null,
            EstimatedValue = null,
            BbrNumber = null,
            RegisteredLoans = [],
        },
        PropertyValue = 3_500_000m,
        Loans = [],
        Figures = SpecExampleFigures.One,
        Goals = [],
        Adults = 1,
        Children = 0,
        Economy = HouseholdEconomy.None,
    };

    private static LeadSubmission Lead(string email) => new()
    {
        Contact = new LeadContact { FirstName = "Anna", LastName = "Jensen", Email = email },
    };
}
