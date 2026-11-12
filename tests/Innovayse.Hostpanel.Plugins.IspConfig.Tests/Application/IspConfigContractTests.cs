using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// The promises of <see cref="IProvisioningPanelPlugin"/> that the compiler cannot see, checked with the SDK's own
/// <see cref="ProvisioningContract"/> against the fake panel.
/// </summary>
public sealed class IspConfigContractTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A repeated create creates once and answers the same reference.</summary>
    [Fact]
    public async Task Create_Repeated_CreatesOnceAndKeepsTheReference()
    {
        var first = await ProvisioningContract.AssertCreateIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Create(),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal("acme01", first.ProvisioningRef);
        Assert.Equal(1, Harness.Panel.Count("client_add"));
    }

    /// <summary>A repeated suspend locks once.</summary>
    [Fact]
    public async Task Suspend_Repeated_SuspendsOnce()
    {
        Harness.Panel.AddClient("acme01");

        var first = await ProvisioningContract.AssertSuspendIsIdempotentAsync(
            Harness.Provider,
            new PanelSuspendContext(ProviderHarness.Server(), ProviderHarness.Service("acme01"), "overdue"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.True(Harness.Panel.Find("acme01")?.Locked);
        Assert.Equal(1, Harness.Panel.Count("client_update"));
    }

    /// <summary>A repeated unsuspend unlocks once.</summary>
    [Fact]
    public async Task Unsuspend_Repeated_UnsuspendsOnce()
    {
        Harness.Panel.AddClient("acme01", locked: true);

        var first = await ProvisioningContract.AssertUnsuspendIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Account("acme01"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.False(Harness.Panel.Find("acme01")?.Locked);
        Assert.Equal(1, Harness.Panel.Count("client_update"));
    }

    /// <summary>A repeated terminate removes the account once and then answers that it is already gone.</summary>
    [Fact]
    public async Task Terminate_Repeated_RemovesOnce()
    {
        Harness.Panel.AddClient("acme01");

        var first = await ProvisioningContract.AssertTerminateIsIdempotentAsync(
            Harness.Provider,
            new PanelTerminateContext(ProviderHarness.Server(), ProviderHarness.Service("acme01"), "cancelled"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Null(Harness.Panel.Find("acme01"));
        Assert.Equal(1, Harness.Panel.Count("client_delete_everything"));
    }

    /// <summary>A repeated package change moves the account once.</summary>
    [Fact]
    public async Task ChangePackage_Repeated_MovesOnce()
    {
        Harness.Panel.AddClient("acme01", packageId: 1);

        var first = await ProvisioningContract.AssertChangePackageIsIdempotentAsync(
            Harness.Provider,
            new PanelChangePackageContext(
                ProviderHarness.Server(),
                ProviderHarness.Service("acme01"),
                new PanelPackage("business")),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(2, Harness.Panel.Find("acme01")?.PackageId);
        Assert.Equal(1, Harness.Panel.Count("client_update"));
    }

    /// <summary>A repeated password change sets the password each time and succeeds.</summary>
    [Fact]
    public async Task ChangePassword_Repeated_Succeeds()
    {
        Harness.Panel.AddClient("acme01");

        var first = await ProvisioningContract.AssertChangePasswordIsIdempotentAsync(
            Harness.Provider,
            new PanelChangePasswordContext(
                ProviderHarness.Server(),
                ProviderHarness.Service("acme01"),
                ProviderHarness.NewPassword),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(ProviderHarness.NewPassword, Harness.Panel.Find("acme01")?.Password);
    }

    /// <summary>
    /// An account the panel does not hold is a missing account everywhere, an already terminated one for terminate,
    /// and not supported for single sign on and usage.
    /// </summary>
    [Fact]
    public async Task UnknownAccount_IsNotFoundWithoutThrowing()
    {
        await ProvisioningContract.AssertUnknownAccountIsNotFoundAsync(
            Harness.Provider,
            ProviderHarness.Account("ghost99"),
            new PanelPackage("starter"),
            CancellationToken.None);
    }

    /// <summary>The connection test answers for a reachable panel.</summary>
    [Fact]
    public async Task TestConnection_ReachablePanel_Connects()
    {
        Harness.Panel.AddClient("acme01");

        var result = await ProvisioningContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
    }

    /// <summary>Following the cursors returns every account exactly once, in pages.</summary>
    [Fact]
    public async Task ListAccounts_FollowingTheCursors_ReturnsEveryAccountOnce()
    {
        for (var index = 0; index < 120; index++)
        {
            Harness.Panel.AddClient($"user{index:000}");
        }

        var accounts = await ProvisioningContract.AssertListAccountsIsCompleteAsync(
            Harness.Provider,
            ProviderHarness.Server(),
            5,
            CancellationToken.None);

        Assert.Equal(120, accounts.Count);
        Assert.Equal(3, Harness.Panel.Count("client_get_all"));
    }
}
