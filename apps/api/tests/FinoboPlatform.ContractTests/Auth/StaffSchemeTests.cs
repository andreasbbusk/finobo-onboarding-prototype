using FinoboPlatform.Api.Auth.Schemes;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Identity.Web;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>The workforce tenant's scheme, registered from its configuration section alone (D125, D133).</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class StaffSchemeTests
{
    private static readonly Guid StaffId = Guid.Parse("4b8e1d27-6a03-4c95-b1f7-8d2e5a90c634");

    [Fact]
    public async Task The_staff_scheme_is_absent_where_its_section_is_not_configured()
    {
        await using var host = await StartAsync(staff: false);

        var schemes = host.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        // The customer scheme too, so an empty scheme table cannot pass this.
        Assert.Null(await schemes.GetSchemeAsync(PlatformAuthenticationSchemes.Staff));
        Assert.NotNull(await schemes.GetSchemeAsync(PlatformAuthenticationSchemes.Customers));
    }

    [Fact]
    public async Task The_staff_scheme_is_registered_where_its_section_is_configured()
    {
        await using var host = await StartAsync(staff: true);

        var schemes = host.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        Assert.NotNull(await schemes.GetSchemeAsync(PlatformAuthenticationSchemes.Staff));
    }

    [Fact]
    public async Task A_token_the_workforce_tenant_signed_validates_against_the_staff_scheme()
    {
        await using var host = await StartAsync(staff: true);

        var authenticated = await SyntheticStaff.AuthenticateAsync(host, SyntheticStaff.Tenant.Mint(StaffId));

        Assert.True(authenticated.Succeeded);
        // Microsoft.Identity.Web maps `oid` onto the long claim URI, so a bare "oid" lookup finds nothing.
        Assert.Equal(StaffId.ToString(), authenticated.Principal?.GetObjectId());
    }

    [Fact]
    public async Task A_customer_token_does_not_pass_as_a_staff_one()
    {
        await using var host = await StartAsync(staff: true);

        var authenticated = await SyntheticStaff.AuthenticateAsync(host, AuthProbeHost.BearerToken);

        Assert.False(authenticated.Succeeded);
    }

    private static Task<AuthProbeHost> StartAsync(bool staff) =>
        AuthProbeHost.StartAsync(staff: staff);
}
