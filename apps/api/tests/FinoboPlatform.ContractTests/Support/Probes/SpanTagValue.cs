namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// A span attribute value whose text a test supplies, read only when something turns the value into
/// text, as the exporter does.
/// </summary>
internal sealed class SpanTagValue(Func<string> text)
{
    public override string ToString() => text();
}
