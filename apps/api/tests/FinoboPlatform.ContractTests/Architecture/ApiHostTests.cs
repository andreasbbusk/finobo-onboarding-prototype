using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// That the reference direction holds: these tests may see <c>Api</c>, and nothing may
/// see them.
/// </summary>
public sealed class ApiHostTests
{
    [Fact]
    public void Api_assembly_is_loadable()
    {
        Assert.Equal("FinoboPlatform.Api", typeof(Program).Assembly.GetName().Name);
    }
}
