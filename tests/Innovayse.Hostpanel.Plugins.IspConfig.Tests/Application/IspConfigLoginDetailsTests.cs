using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// The login details of an account: the user name, the first site, the server address and the panel's login page, with no
/// password, and the answers for an unknown account and a remote user that may not read.
/// </summary>
public sealed class IspConfigLoginDetailsTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>The details name the client, its first site, the server and the login page, and hold no password.</summary>
    [Fact]
    public async Task GetLoginDetails_ExistingAccount_ReturnsWhereToSignInAndNoPassword()
    {
        Harness.Panel.AddClient("acme01");

        var result = await Harness.Provider.GetLoginDetailsAsync(
            ProviderHarness.Account("acme01"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var details = result.Value;
        Assert.NotNull(details);
        Assert.Equal("acme01", details.Username);
        Assert.Null(details.Password);
        Assert.Equal("example.test", details.Domain);
        Assert.Equal("192.0.2.10", details.ServerIp);
        Assert.Equal("https://isp.example.test:8080/", details.LoginUrl);
    }

    /// <summary>The session that read the details is signed out again.</summary>
    [Fact]
    public async Task GetLoginDetails_ExistingAccount_SignsOut()
    {
        Harness.Panel.AddClient("acme01");

        await Harness.Provider.GetLoginDetailsAsync(ProviderHarness.Account("acme01"), CancellationToken.None);

        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(1, Harness.Panel.SignOuts);
    }

    /// <summary>A client with no site yet still has details, without a domain.</summary>
    [Fact]
    public async Task GetLoginDetails_AccountWithoutASite_HasNoDomain()
    {
        Harness.Panel.AddClient("acme01", domain: null);

        var result = await Harness.Provider.GetLoginDetailsAsync(
            ProviderHarness.Account("acme01"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Null(result.Value.Domain);
    }

    /// <summary>The SDK's own checks accept the details and the answer for an unknown account.</summary>
    [Fact]
    public async Task GetLoginDetails_SdkContract_IsKept()
    {
        Harness.Panel.AddClient("acme01");

        await ProvisioningContract.AssertLoginDetailsAreReadableAsync(
            Harness.Provider,
            ProviderHarness.Account("acme01"),
            CancellationToken.None);
        await ProvisioningContract.AssertUnknownAccountLoginIsNotFoundAsync(
            Harness.Provider,
            ProviderHarness.Account("ghost99"),
            CancellationToken.None);
    }

    /// <summary>A reference that cannot be a user name is NotFound, and nothing is sent.</summary>
    [Fact]
    public async Task GetLoginDetails_ReferenceThatIsNoUserName_IsNotFoundWithoutARequest()
    {
        var result = await Harness.Provider.GetLoginDetailsAsync(
            ProviderHarness.Account("bad name\n"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A remote user that may not read clients is refused as access denied, with nothing of the panel returned.</summary>
    [Fact]
    public async Task GetLoginDetails_RemoteUserMayNotRead_IsRefused()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_get_by_username");

        var result = await Harness.Provider.GetLoginDetailsAsync(
            ProviderHarness.Account("acme01"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.Null(result.Value);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }
}
