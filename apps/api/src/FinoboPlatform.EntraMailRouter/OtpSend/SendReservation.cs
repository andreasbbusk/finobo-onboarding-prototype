namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>One send's place in its recipient's cap, held until it is committed or disposed.</summary>
// Holds the bucket, never the address, so a reservation carries no personal data.
internal sealed class SendReservation : IDisposable
{
    private readonly RecipientSendCap _cap;

    private readonly string _bucket;

    private bool _settled;

    /// <summary>Wraps a place <see cref="RecipientSendCap.TryReserve"/> has already counted.</summary>
    internal SendReservation(RecipientSendCap cap, string bucket)
    {
        _cap = cap;
        _bucket = bucket;
    }

    /// <summary>Keeps the place for the rest of the window, because the code was delivered.</summary>
    /// <exception cref="InvalidOperationException">The reservation was already committed or released.</exception>
    internal void Commit()
    {
        if (_settled)
        {
            throw new InvalidOperationException("A send reservation is settled once.");
        }

        _settled = true;
        _cap.CountDelivered(_bucket);
    }

    /// <summary>Gives the place back unless the send was committed.</summary>
    public void Dispose()
    {
        if (_settled)
        {
            return;
        }

        _settled = true;
        _cap.Release(_bucket);
    }
}
