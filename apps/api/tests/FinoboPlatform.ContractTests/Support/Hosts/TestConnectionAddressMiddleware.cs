using System.Net;
using Microsoft.AspNetCore.Http;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// Gives a <c>TestServer</c> request, which has no socket, a connection address, ahead of the
/// forwarded-header middleware so a test can tell the two apart.
/// </summary>
internal sealed class TestConnectionAddressMiddleware(RequestDelegate next)
{
    /// <summary>Sets the connection address from the test header, then continues.</summary>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var header = context.Request.Headers[PlatformTestHost.RemoteIpHeader];
        if (header.Count == 1 && IPAddress.TryParse(header[0], out var address))
        {
            context.Connection.RemoteIpAddress = address;
        }

        return next(context);
    }
}
