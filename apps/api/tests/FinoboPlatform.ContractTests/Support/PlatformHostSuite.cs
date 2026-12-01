using Xunit;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>
/// One collection for every test that builds a host, started or not, since each sets process-global state
/// (Sentry's hub, OpenTelemetry's propagator).
/// </summary>
[CollectionDefinition(Name)]
public sealed class PlatformHostSuite
{
    /// <summary>The collection name every such test names.</summary>
    public const string Name = "platform-host";
}
