using System.Net;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>The addresses every plus-address entry point is tried with, and the refusal it must answer.</summary>
internal static class PlusAddressCases
{
    /// <summary>The environment the strict rule applies in.</summary>
    internal const string Production = "Production";

    /// <summary>A non-production environment, where a plus is accepted on finobo.dk.</summary>
    internal const string Staging = "Staging";

    /// <summary>An address the policy accepts in every environment.</summary>
    internal const string PlainAddress = "kunde@finobo.dk";

    /// <summary>A plus address no environment accepts.</summary>
    internal const string ForeignPlusAddress = "kunde+test@gmail.com";

    /// <summary>Environment and address pairs the entry point has to accept.</summary>
    public static TheoryData<string, string> Accepted => new()
    {
        { Production, PlainAddress },
        { Staging, PlainAddress },
        { Staging, "kunde+test@finobo.dk" },
        { Staging, "kunde+test@FINOBO.DK" },
    };

    /// <summary>Environment and address pairs the entry point has to refuse.</summary>
    public static TheoryData<string, string> Refused => new()
    {
        { Production, ForeignPlusAddress },
        { Production, "kunde+test@finobo.dk" },
        { Production, "kunde+test@FINOBO.DK" },
        { Production, "kunde+test@beta.finobo.dk" },
        { Staging, ForeignPlusAddress },
        { Staging, "kunde+test@beta.finobo.dk" },
    };

    /// <summary>Asserts the response is the policy's refusal for <paramref name="environment"/>, reported against <c>email</c>.</summary>
    internal static async Task AssertRefusedAsync(HttpResponseMessage response, string environment)
    {
        ArgumentNullException.ThrowIfNull(response);

        var envelope = await ErrorEnvelopeView.ReadAsync(response);
        var details = Assert.NotNull(envelope.Details);
        var reported = details.GetProperty(PlusAddressPolicy.Field).EnumerateArray().Select(message => message.GetString());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", BadRequestException.RequestValidationFailed), (envelope.Code, envelope.Message));
        Assert.Equal([PlusAddressPolicy.Field], details.EnumerateObject().Select(property => property.Name));
        Assert.Equal([MessageIn(environment)], reported);
    }

    private static string MessageIn(string environment) =>
        string.Equals(environment, Production, StringComparison.Ordinal)
            ? PlusAddressPolicy.RefusedMessage
            : PlusAddressPolicy.RefusedOutsideFinoboMessage;
}
