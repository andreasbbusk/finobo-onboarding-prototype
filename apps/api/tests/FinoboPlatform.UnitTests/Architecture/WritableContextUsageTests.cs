using System.Text.RegularExpressions;
using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Architecture;

/// <summary>The fence that lets only the auth code in <c>src/</c> name a writable context in Core.</summary>
public sealed class WritableContextUsageTests
{
    [Fact]
    public void Only_the_auth_code_names_a_writable_context()
    {
        var sources = ApiSourceTree.CSharpSources();

        // A discovery or a path filter that matched nothing would pass the fence vacuously.
        Assert.Contains(typeof(AuthContext), WritableContexts.All);
        Assert.Contains(typeof(PhoneVerifiedProofContext), WritableContexts.All);
        Assert.Contains(sources, file => IsOutsideTheAuthCode(file.RelativePath));

        // Whole words, or every IAuthContext would count as an AuthContext.
        List<string> offenders =
        [
            .. from file in sources
               where IsOutsideTheAuthCode(file.RelativePath)
               from context in WritableContexts.All
               where Regex.IsMatch(file.Source, $@"\b{context.Name}\b")
               select $"{file.RelativePath} names {context.Name}",
        ];

        Assert.True(offenders.Count == 0, "Writable contexts named outside the auth code:\n" + string.Join("\n", offenders));
    }

    // Api/Auth/ and Core/Auth/ hold the seams that call Establish, so they alone may name the class.
    private static bool IsOutsideTheAuthCode(string relativePath)
    {
        var segments = ApiSourceTree.Segments(relativePath);

        return segments[0] == "src"
            && !(segments.Length > 3
                && segments[1] is ("FinoboPlatform.Api" or "FinoboPlatform.Core")
                && segments[2] == "Auth");
    }
}
