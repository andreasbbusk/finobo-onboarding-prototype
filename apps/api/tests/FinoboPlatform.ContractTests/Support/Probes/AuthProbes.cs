using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using Microsoft.AspNetCore.Http;

namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>The routes <see cref="AuthProbeHost"/> publishes, one per guard arrangement, owned by the suite.</summary>
internal static class AuthProbes
{
    /// <summary>No guard at all — where the auth context has to be a null object.</summary>
    internal const string AnonymousProbe = "/__probe/auth/anonymous";

    /// <summary>Echoes the established caller.</summary>
    internal const string CallerProbe = "/__probe/auth/caller";

    /// <summary>
    /// Guarded and binding an annotated required body — the arrangement the
    /// 401-before-400 ordering is about.
    /// </summary>
    internal const string BodyProbe = "/__probe/auth/body";

    /// <summary>Guarded by the pre-account phone-verified proof cookie.</summary>
    internal const string ProofProbe = "/__probe/auth/proof";

    /// <summary>Guarded by a session and the proof cookie together, so both refusals can meet.</summary>
    internal const string SessionAndProofProbe = "/__probe/auth/session-and-proof";

    /// <summary>Answers <c>anonymous</c> where the context refuses to hand out a caller.</summary>
    internal static IResult Identity(IAuthContext auth)
    {
        try
        {
            _ = auth.Caller;

            return Results.Text("authenticated");
        }
        catch (UnauthorizedException)
        {
            return Results.Text("anonymous");
        }
    }
}
