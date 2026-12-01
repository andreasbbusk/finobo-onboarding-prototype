using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Records the contact details each mirroring call was asked to write.</summary>
internal sealed class RecordingPersonContactMirror : IPersonContactMirror
{
    private readonly List<(Guid AuthUserId, string? Email)> _mirroredEmails = [];

    /// <summary>Every call it received, in order.</summary>
    internal IReadOnlyList<(Guid AuthUserId, string? Email)> MirroredEmails => _mirroredEmails;

    /// <summary>Whether the write is to report having found a person row.</summary>
    internal bool Found { get; set; } = true;

    /// <inheritdoc/>
    public Task<bool> MirrorEmailAsync(Guid authUserId, string? email, CancellationToken cancellationToken)
    {
        _mirroredEmails.Add((authUserId, email));

        return Task.FromResult(Found);
    }
}
