namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>One order several doubles append to, since per-double lists accept any interleaving.</summary>
internal sealed class CallJournal
{
    private readonly List<string> _calls = [];

    /// <summary>Every call recorded, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>Records one call.</summary>
    internal void Record(string call) => _calls.Add(call);
}
