using FinoboPlatform.Core.Modules.Meetings;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

public sealed class MeetingEmailKeyTests
{
    // HMAC-SHA256 of "aase@finobo.dk" under the key below, computed with openssl.
    private const string Expected = "aa3f92f843fd165fd021d117b8a28b5d64b2413c742ecb422af9c232141541a2";

    [Theory]
    [InlineData("aase@finobo.dk")]
    [InlineData(" Aase@Finobo.DK ")]
    public void An_email_is_keyed_trimmed_and_lowercased(string email)
    {
        Assert.Equal(Expected, new MeetingEmailKey("unit-test-meetings-key").Of(email));
    }
}
