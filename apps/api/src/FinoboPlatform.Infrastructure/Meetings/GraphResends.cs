using Microsoft.Kiota.Abstractions;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Graph's answer to a request after its retry handler's resends.</summary>
internal static class GraphResends
{
    /// <summary>Awaits <paramref name="request"/>, throwing Graph's last answer where the retry handler spent its resends.</summary>
    // The retry handler throws its spent resends as one AggregateException of Graph's answers, each quoting Graph's text.
    internal static async Task<T> AnsweredAsync<T>(Task<T> request)
    {
        try
        {
            return await request;
        }
        catch (AggregateException resends) when (resends.InnerExceptions is [.., ApiException lastAnswer])
        {
            throw lastAnswer;
        }
    }
}
