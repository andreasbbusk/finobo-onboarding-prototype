using System.Text.Json;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.Infrastructure.HubSpot;

namespace FinoboPlatform.HubSpotUpload.HubSpot;

/// <summary>Writes one queued contact to HubSpot: a booked meeting's owner first, then search by email, create or update, and log the meeting on it.</summary>
internal sealed class ContactWriteHandler(HubSpotTransport transport, HubSpotCallBudget budget, ConsultantOwnerLookup ownerLookup)
{
    /// <summary>The create path, and the root of an update's.</summary>
    internal const string ContactsPath = "crm/v3/objects/contacts";

    /// <summary>The search path.</summary>
    internal const string SearchPath = ContactsPath + "/search";

    /// <summary>Creates a meeting, or updates the one that holds the same unique id.</summary>
    internal const string MeetingUpsertPath = "crm/v3/objects/meetings/batch/upsert";

    /// <summary>Associates a meeting with a contact; also the template its trace shows.</summary>
    internal const string AssociatePath = "crm/v4/objects/meetings/{meetingId}/associations/default/contacts/{contactId}";

    /// <summary>The stage a new contact starts in, shown as Ny in the portal.</summary>
    internal const string NewLifecycleStage = "subscriber";

    /// <summary>What became of <paramref name="write"/>, a meeting written only with its consultant as owner; only the caller's cancellation throws.</summary>
    internal async Task<UploadOutcome> HandleAsync(ContactWrite write, CancellationToken cancellationToken)
    {
        if (write.Meeting is not { } meeting)
        {
            return await WriteAsync(write, cancellationToken);
        }

        // Before any write, since a meeting or conversion point without the owner starts the portal's workflows without one.
        var (ownerId, failure) = await ownerLookup.OwnerIdAsync(meeting, cancellationToken);

        return failure ?? await WriteAsync(WithOwner(write, meeting, ownerId!), cancellationToken);
    }

    /// <summary><paramref name="write"/> with <paramref name="ownerId"/> on its meeting and on its contact.</summary>
    // On the contact through first touch, so an update leaves a contact's own owner.
    private static ContactWrite WithOwner(ContactWrite write, MeetingWrite meeting, string ownerId) =>
        write with { Properties = WithOwnerId(write.Properties, ownerId), Meeting = meeting with { Properties = WithOwnerId(meeting.Properties, ownerId) } };

    /// <summary>A copy of <paramref name="properties"/> that also sets <c>hubspot_owner_id</c>.</summary>
    private static Dictionary<string, string> WithOwnerId(IReadOnlyDictionary<string, string> properties, string ownerId) =>
        new(properties, StringComparer.Ordinal) { [FirstTouchProperties.OwnerId] = ownerId };

    /// <summary>Searches, creates or updates the contact, and logs its meeting before the update.</summary>
    private async Task<UploadOutcome> WriteAsync(ContactWrite write, CancellationToken cancellationToken)
    {
        // Moves on with each call, so a failure is reported against the call it happened on.
        var request = Search(write.Email);

        try
        {
            await budget.SearchAsync(cancellationToken);
            var page = await transport.SendAsync<Page<FoundContact>>(request, cancellationToken);
            var contact = page.Results is [var match, ..] ? match : null;
            var contactId = contact?.Id ?? (await CallAsync<HubSpotRecord>(request = Create(write), cancellationToken)).Id;

            // Before the update, since its booking time starts the portal's self-booking workflows.
            if (write.Meeting is { } meeting && await WriteMeetingAsync(meeting, contactId, cancellationToken) is { } meetingFailure)
            {
                return meetingFailure;
            }

            if (contact is not null)
            {
                await CallAsync(request = Update(contact, write), cancellationToken);
            }

            return UploadOutcome.Delivered(request.Operation);
        }
        catch (HubSpotException failure)
        {
            return UploadOutcome.Failed(request.Operation, failure);
        }
    }

    /// <summary>Upserts the meeting and associates it with the contact.</summary>
    /// <returns>What ends the write where the meeting was not written; <see langword="null"/> where it was.</returns>
    private async Task<UploadOutcome?> WriteMeetingAsync(MeetingWrite meeting, string contactId, CancellationToken cancellationToken)
    {
        // Moves on with each call, so a failure is reported against the call it happened on.
        var request = Upsert(meeting);

        try
        {
            var upsertAnswer = await CallAsync<Page<HubSpotRecord>>(request, cancellationToken);
            if (upsertAnswer.Results is not [var upsertedMeeting, ..])
            {
                return Refused(request, upsertAnswer);
            }

            var associationAnswer = await CallAsync<Page<JsonElement>>(request = Associate(upsertedMeeting.Id, contactId), cancellationToken);

            return associationAnswer.Results is [_, ..] ? null : Refused(request, associationAnswer);
        }
        catch (HubSpotException failure)
        {
            return UploadOutcome.Failed(request.Operation, failure);
        }
    }

    // Taken just before each call, so the budget paces the calls actually sent.
    private async Task<TResponse> CallAsync<TResponse>(HubSpotRequest request, CancellationToken cancellationToken)
    {
        await budget.CallAsync(cancellationToken);

        return await transport.SendAsync<TResponse>(request, cancellationToken);
    }

    private async Task CallAsync(HubSpotRequest request, CancellationToken cancellationToken)
    {
        await budget.CallAsync(cancellationToken);
        await transport.SendAsync(request, cancellationToken);
    }

    // A batch can answer 2xx with an input's error in place of its result, which a redelivery of the same input meets again.
    private static UploadOutcome Refused<TResult>(HubSpotRequest request, Page<TResult> answer) =>
        new(
            UploadOutcome.Verdict.Rejected,
            request.Operation,
            Category: HubSpotErrorCategory.Shaped(answer.Errors is [var error, ..] ? error.Category : null));

    // Search is eventually consistent, so a contact created moments ago can still be missing.
    private static HubSpotRequest Search(string email) =>
        new("contacts.search", HttpMethod.Post, SearchPath)
        {
            Body = new
            {
                filterGroups = new[]
                {
                    new { filters = new[] { new { propertyName = ContactPropertyNames.Email, @operator = "EQ", value = email } } },
                },
                properties = FirstTouchProperties.Names,
                limit = 1,
            },
            IsReadOnly = true,
        };

    private static HubSpotRequest Create(ContactWrite write) =>
        new("contacts.create", HttpMethod.Post, ContactsPath)
        {
            Body = new
            {
                properties = new Dictionary<string, string>(write.Properties, StringComparer.Ordinal)
                {
                    [ContactPropertyNames.Email] = write.Email,
                    [ContactPropertyNames.LifecycleStage] = NewLifecycleStage,
                },
            },
        };

    private static HubSpotRequest Update(FoundContact found, ContactWrite write) =>
        new("contacts.update", HttpMethod.Patch, $"{ContactsPath}/{Uri.EscapeDataString(found.Id)}")
        {
            PathTemplate = $"{ContactsPath}/{{id}}",
            Body = new { properties = write.Properties.Where(property => !found.HoldsFirstTouch(property.Key)).ToDictionary() },
        };

    // On the event id rather than a plain create, which refuses a redelivery with a 400 for the unique id it already holds.
    private static HubSpotRequest Upsert(MeetingWrite meeting) =>
        new("meetings.upsert", HttpMethod.Post, MeetingUpsertPath)
        {
            Body = new
            {
                inputs = new[]
                {
                    new { idProperty = MeetingPropertyNames.UniqueId, id = meeting.CalendarEventId, properties = meeting.Properties },
                },
            },
        };

    // HubSpot's own meeting-to-contact type, set apart from the upsert, which drops associations; a repeat changes nothing.
    private static HubSpotRequest Associate(string meetingId, string contactId) =>
        new(
            "meetings.associate",
            HttpMethod.Put,
            AssociatePath
                .Replace("{meetingId}", Uri.EscapeDataString(meetingId), StringComparison.Ordinal)
                .Replace("{contactId}", Uri.EscapeDataString(contactId), StringComparison.Ordinal))
        {
            PathTemplate = AssociatePath,
        };

    /// <summary>The results a search or a batch answers with, and a batch's errors for the inputs it refused.</summary>
    private sealed record Page<TResult>(IReadOnlyList<TResult>? Results, IReadOnlyList<BatchError>? Errors);

    /// <summary>An input a batch refused; only its category is read, since its message can echo the input.</summary>
    private sealed record BatchError(string? Category);

    /// <summary>A record HubSpot created or upserted.</summary>
    /// <param name="Id">HubSpot's record id, used for the next call and never stored.</param>
    private sealed record HubSpotRecord(string Id);

    /// <summary>A contact the search found.</summary>
    /// <param name="Id">HubSpot's record id, used for the update and never stored.</param>
    private sealed record FoundContact(string Id, IReadOnlyDictionary<string, string?>? Properties)
    {
        /// <summary>Whether <paramref name="name"/> is first touch the contact already holds, which an update keeps.</summary>
        internal bool HoldsFirstTouch(string name) =>
            FirstTouchProperties.Names.Contains(name) && !string.IsNullOrWhiteSpace(Properties?.GetValueOrDefault(name));
    }
}
