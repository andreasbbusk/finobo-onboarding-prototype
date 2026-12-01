using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The contact mirror, keeping what it was told.</summary>
internal sealed class RecordingContactMirror : IPersonContactMirror
{
    private readonly List<(Guid AuthUserId, string? Email)> _mirroredEmails = [];

    /// <summary>Every call it received, in order.</summary>
    internal IReadOnlyList<(Guid AuthUserId, string? Email)> MirroredEmails => _mirroredEmails;

    /// <summary>Whether the account still has a person row to mirror onto.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <inheritdoc/>
    public Task<bool> MirrorEmailAsync(Guid authUserId, string? email, CancellationToken cancellationToken)
    {
        _mirroredEmails.Add((authUserId, email));

        return Task.FromResult(HasPerson);
    }
}
