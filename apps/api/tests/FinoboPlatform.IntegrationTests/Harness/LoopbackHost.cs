using System.Net;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Whether a <c>host</c> or <c>host:port</c> value names this machine.</summary>
internal static class LoopbackHost
{
    /// <summary>True for <c>localhost</c> and any loopback address, with or without a port.</summary>
    /// <param name="server">A host name or address, optionally with <c>:port</c>; IPv6 with a port goes in brackets.</param>
    // A comma is refused outright: Npgsql reads it as a list of hosts to fail over to.
    internal static bool Is(string server)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);

        if (server.Contains(',', StringComparison.Ordinal))
        {
            return false;
        }

        var host = WithoutPort(server.Trim());

        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
    }

    // A bare IPv6 address has several colons and no port; "[::1]:5432" and "host:5432" have one.
    private static string WithoutPort(string server)
    {
        if (server.StartsWith('['))
        {
            var close = server.IndexOf(']', StringComparison.Ordinal);
            return close > 0 && IsEmptyOrPort(server[(close + 1)..]) ? server[1..close] : server;
        }

        var colon = server.IndexOf(':', StringComparison.Ordinal);
        var isHostAndPort = colon >= 0 && colon == server.LastIndexOf(':');

        return isHostAndPort ? server[..colon] : server;
    }

    private static bool IsEmptyOrPort(string rest) =>
        rest.Length == 0 || (rest.Length > 1 && rest[0] == ':' && rest[1..].All(char.IsAsciiDigit));
}
