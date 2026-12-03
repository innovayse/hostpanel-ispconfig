using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>The package listing: the main client templates with their limits in bytes, and the refusals.</summary>
public sealed class IspConfigPackageListingTests
{
    /// <summary>The number of bytes in a megabyte.</summary>
    private const long Megabyte = 1024 * 1024;

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Only main templates are listed, and a template that sets no limit has none.</summary>
    [Fact]
    public async Task ListPackages_MainTemplates_AreListedWithoutLimitsTheyDoNotSet()
    {
        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Equal(new[] { "starter", "business" }, result.Value.Select(package => package.Name).ToArray());
        Assert.All(result.Value, package => Assert.Null(package.DiskLimitBytes));
        Assert.All(result.Value, package => Assert.Null(package.DomainsLimit));
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>The template's quotas become bytes and its counts stay counts.</summary>
    [Fact]
    public async Task ListPackages_TemplateWithLimits_ReportsThemInBytes()
    {
        Harness.Panel.Templates[0] = new FakeTemplate(1, "starter", "m")
        {
            WebQuotaMb = 1000,
            TrafficQuotaMb = 5000,
            Mailboxes = 10,
            Databases = 3,
            WebDomains = 2,
        };

        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.NotNull(result.Value);
        var starter = result.Value.Single(package => package.Name == "starter");
        Assert.Equal(1000 * Megabyte, starter.DiskLimitBytes);
        Assert.Equal(5000 * Megabyte, starter.BandwidthLimitBytes);
        Assert.Null(starter.InodesLimit);
        Assert.Equal(10, starter.MailboxesLimit);
        Assert.Equal(3, starter.DatabasesLimit);
        Assert.Equal(2, starter.DomainsLimit);
    }

    /// <summary>Two templates of one name are listed once, so the names stay unique.</summary>
    [Fact]
    public async Task ListPackages_DuplicateName_IsListedOnce()
    {
        Harness.Panel.Templates.Add(new FakeTemplate(9, "starter", "m"));

        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.NotNull(result.Value);
        Assert.Single(result.Value, package => package.Name == "starter");
    }

    /// <summary>A remote user that may not read the templates is refused as access denied.</summary>
    [Fact]
    public async Task ListPackages_RemoteUserMayNotRead_IsRefused()
    {
        Harness.Panel.Deny("client_templates_get_all");

        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }
}
