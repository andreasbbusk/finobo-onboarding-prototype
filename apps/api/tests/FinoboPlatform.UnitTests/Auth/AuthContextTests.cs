using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.UnitTests.Auth;

/// <summary>
/// The auth context as a null object: without an identity it refuses, rather than answering a
/// <see langword="null"/> a caller can forget to check.
/// </summary>
public sealed class AuthContextTests
{
    private static readonly AuthenticatedCaller Caller = new(
        new AuthenticatedUser(Guid.Parse("6f1a5f1e-6b1e-4f2e-9c1a-7d3e5f9a1b2c"), "kunde@finobo.dk"),
        "access-token");

    private static readonly AuthenticatedCaller Forged = new(
        new AuthenticatedUser(Guid.Parse("0b6e2c4d-8a1f-4c3e-9d2b-5e7f1a3c9d4e"), "forged@finobo.dk"),
        "forged-token");

    [Fact]
    public void Reading_the_caller_outside_an_authenticated_route_is_a_401()
    {
        var refused = Assert.Throws<UnauthorizedException>(() => new AuthContext().Caller);

        Assert.Equal(401, refused.Status);
        Assert.Equal(UnauthorizedException.DefaultMessage, refused.Message);
    }

    [Fact]
    public void An_established_caller_is_readable()
    {
        var context = new AuthContext();

        context.Establish(Caller);

        Assert.Equal(Caller, context.Caller);
    }

    [Fact]
    public void Establishing_a_second_caller_is_refused()
    {
        var context = new AuthContext();
        context.Establish(Caller);

        Assert.Throws<InvalidOperationException>(() => context.Establish(Forged));
        Assert.Equal(Caller, context.Caller);
    }
}
