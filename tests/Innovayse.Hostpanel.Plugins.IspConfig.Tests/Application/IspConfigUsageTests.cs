using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// Usage of an account: the disk figure of the panel's monitor (kilobytes), the traffic of the month (bytes) and the
/// limits of the site (megabytes), all reported in bytes, and the answers for an unknown account and a refusal.
/// </summary>
public sealed class IspConfigUsageTests
{
    /// <summary>The number of bytes in a kilobyte.</summary>
    private const long Kilobyte = 1024;

    /// <summary>The number of bytes in a megabyte.</summary>
    private const long Megabyte = 1024 * 1024;

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>The figures come back in bytes, the limits from the site's quotas, and the read time from the clock.</summary>
    [Fact]
    public async Task GetUsage_MeasuredSite_ReportsBytes()
    {
        var client = Harness.Panel.AddClient("acme01");
        client.DiskUsedKb = 2048;
        client.DiskQuotaMb = 500;
        client.TrafficBytes = 7_000_000;
        client.TrafficQuotaMb = 10_000;

        var result = await Harness.Provider.GetUsageAsync(ProviderHarness.Account("acme01"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var usage = result.Usage;
        Assert.NotNull(usage);
        Assert.Equal(2048 * Kilobyte, usage.DiskUsedBytes);
        Assert.Equal(500 * Megabyte, usage.DiskLimitBytes);
        Assert.Equal(7_000_000L, usage.BandwidthUsedBytes);
        Assert.Equal(10_000 * Megabyte, usage.BandwidthLimitBytes);
        Assert.Equal(Harness.Clock.GetUtcNow(), usage.ReadAt);
    }

    /// <summary>Unlimited quotas are no limit, a disk the monitor has not measured is no figure, and no traffic row is zero.</summary>
    [Fact]
    public async Task GetUsage_UnlimitedAndUnmeasured_LeavesFiguresOut()
    {
        Harness.Panel.AddClient("acme01");

        var result = await Harness.Provider.GetUsageAsync(ProviderHarness.Account("acme01"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Usage);
        Assert.Null(result.Usage.DiskUsedBytes);
        Assert.Null(result.Usage.DiskLimitBytes);
        Assert.Equal(0L, result.Usage.BandwidthUsedBytes);
        Assert.Null(result.Usage.BandwidthLimitBytes);
    }

    /// <summary>A client with no site has no figure at all, and the empty answers of the panel are read.</summary>
    [Fact]
    public async Task GetUsage_ClientWithoutASite_HasNoFigures()
    {
        Harness.Panel.AddClient("acme01", domain: null);

        var result = await Harness.Provider.GetUsageAsync(ProviderHarness.Account("acme01"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Usage);
        Assert.Null(result.Usage.DiskUsedBytes);
        Assert.Null(result.Usage.BandwidthUsedBytes);
        Assert.Null(result.Usage.DiskLimitBytes);
    }

    /// <summary>The usage is read and the session signed out.</summary>
    [Fact]
    public async Task GetUsage_ExistingAccount_ReadsBothFunctionsAndSignsOut()
    {
        Harness.Panel.AddClient("acme01");

        await Harness.Provider.GetUsageAsync(ProviderHarness.Account("acme01"), CancellationToken.None);

        Assert.Equal(1, Harness.Panel.Count("quota_get_by_user"));
        Assert.Equal(1, Harness.Panel.Count("trafficquota_get_by_user"));
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>An account the panel does not hold is not found, and a reference that is no user name sends nothing.</summary>
    [Fact]
    public async Task GetUsage_UnknownAccount_IsNotFound()
    {
        var unknown = await Harness.Provider.GetUsageAsync(ProviderHarness.Account("ghost99"), CancellationToken.None);
        var invalid = await Harness.Provider.GetUsageAsync(ProviderHarness.Account("bad name\n"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, unknown.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, invalid.Outcome);
        Assert.Equal(0, Harness.Panel.Count("quota_get_by_user"));
    }

    /// <summary>A remote user that may not read the disk or the traffic is refused as access denied.</summary>
    /// <param name="function">The function the remote user may not call.</param>
    [Theory]
    [InlineData("quota_get_by_user")]
    [InlineData("trafficquota_get_by_user")]
    public async Task GetUsage_RemoteUserMayNotRead_IsRefused(string function)
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny(function);

        var result = await Harness.Provider.GetUsageAsync(ProviderHarness.Account("acme01"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.Null(result.Usage);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }
}
