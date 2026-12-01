using System.Net.Mime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.HubSpotUpload.Writes;

namespace FinoboPlatform.HubSpotUpload.ServiceBus;

/// <summary>A contact write as a queued message, and back.</summary>
internal static class ContactWriteMessage
{
    // Strict, so a body without the email or the properties is unreadable rather than a write with nulls in it.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The message for <paramref name="write"/>, in its contact's session under a fresh id.</summary>
    // The id is set once, so the sender's own retries resend it and duplicate detection drops the copy.
    internal static ServiceBusMessage From(ContactWrite write) =>
        new(BinaryData.FromObjectAsJson(write, Json))
        {
            MessageId = Guid.CreateVersion7().ToString(),
            SessionId = SessionId(write.Email),
            ContentType = MediaTypeNames.Application.Json,
        };

    /// <summary>The write <paramref name="body"/> holds, or <see langword="null"/> where it holds none.</summary>
    internal static ContactWrite? Read(BinaryData body)
    {
        try
        {
            return body.ToObjectFromJson<ContactWrite>(Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // One session per contact keeps its writes in order. Guessable from a list of emails, so never logged.
    private static string SessionId(string email) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email)));
}
