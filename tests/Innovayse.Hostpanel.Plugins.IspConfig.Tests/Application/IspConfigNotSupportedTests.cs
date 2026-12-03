using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// Single sign on: ISPConfig's remote API offers no sign in link, so it answers not supported and never touches the
/// panel.
/// </summary>
public sealed class IspConfigNotSupportedTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Single sign on is not supported, and no link is made up or requested.</summary>
    [Fact]
    public async Task Sso_IsNotSupported_AndSendsNothing()
    {
        Harness.Panel.AddClient("acme01");

        var result = await Harness.Provider.CreateSsoLinkAsync(
            new PanelSsoContext(ProviderHarness.Server(), ProviderHarness.Service("acme01"), "203.0.113.7"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Null(result.Url);
        Assert.Empty(Harness.Panel.Calls);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>Single sign on honours a cancelled token like every other operation.</summary>
    [Fact]
    public async Task Sso_Cancelled_PropagatesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        var sso = new PanelSsoContext(ProviderHarness.Server(), ProviderHarness.Service("acme01"), null);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Harness.Provider.CreateSsoLinkAsync(sso, source.Token));
    }
}
