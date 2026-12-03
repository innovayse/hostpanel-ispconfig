using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// What a product's options change in a create: the site's quotas, address, PHP and certificate, the client's language
/// and theme, the web server and the reseller; and that a product without options keeps the plugin's defaults.
/// </summary>
public sealed class IspConfigProductOptionsTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A create without product options sends the defaults the plugin always sent.</summary>
    [Fact]
    public async Task Create_NoProductOptions_SendsTheDefaults()
    {
        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        var client = Harness.Panel.Find("acme01");
        Assert.NotNull(client);
        var site = Assert.Single(client.SiteFields);
        Assert.Equal(-1, site["hd_quota"]!.GetValue<int>());
        Assert.Equal(-1, site["traffic_quota"]!.GetValue<int>());
        Assert.Equal("*", site["ip_address"]!.GetValue<string>());
        Assert.Equal("y", site["php"]!.GetValue<string>());
        Assert.Equal("n", site["ssl"]!.GetValue<string>());
        Assert.Equal("n", site["ssl_letsencrypt"]!.GetValue<string>());
        Assert.Equal("en", client.ClientFields!["language"]!.GetValue<string>());
        Assert.Equal("default", client.ClientFields["usertheme"]!.GetValue<string>());
        Assert.Equal(0, client.ResellerId);
    }

    /// <summary>Every option reaches the panel in the field that carries it.</summary>
    [Fact]
    public async Task Create_ProductOptions_ReachThePanel()
    {
        Harness.Panel.WebServerIds.Add(4);
        var options = new Dictionary<string, string>
        {
            [IspConfigProductOptionKeys.DiskQuotaMb] = "2000",
            [IspConfigProductOptionKeys.TrafficQuotaMb] = "50000",
            [IspConfigProductOptionKeys.IpAddress] = "192.0.2.44",
            [IspConfigProductOptionKeys.Php] = "n",
            [IspConfigProductOptionKeys.LetsEncrypt] = "y",
            [IspConfigProductOptionKeys.Language] = "de",
            [IspConfigProductOptionKeys.Theme] = "dark",
            [IspConfigProductOptionKeys.WebServerId] = "4",
            [IspConfigProductOptionKeys.ResellerId] = "7",
        };

        var result = await Harness.Provider.CreateAccountAsync(
            ProviderHarness.Create(productOptions: options),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var client = Harness.Panel.Find("acme01");
        Assert.NotNull(client);
        var site = Assert.Single(client.SiteFields);
        Assert.Equal(2000, site["hd_quota"]!.GetValue<int>());
        Assert.Equal(50000, site["traffic_quota"]!.GetValue<int>());
        Assert.Equal("192.0.2.44", site["ip_address"]!.GetValue<string>());
        Assert.Equal("n", site["php"]!.GetValue<string>());
        Assert.Equal("y", site["ssl"]!.GetValue<string>());
        Assert.Equal("y", site["ssl_letsencrypt"]!.GetValue<string>());
        Assert.Equal(4, site["server_id"]!.GetValue<int>());
        Assert.Equal("de", client.ClientFields!["language"]!.GetValue<string>());
        Assert.Equal("dark", client.ClientFields["usertheme"]!.GetValue<string>());
        Assert.Equal(7, client.ResellerId);
    }

    /// <summary>An option the plugin does not know is ignored.</summary>
    [Fact]
    public async Task Create_UnknownProductOption_IsIgnored()
    {
        var options = new Dictionary<string, string> { ["somethingElse"] = "whatever" };

        var result = await Harness.Provider.CreateAccountAsync(
            ProviderHarness.Create(productOptions: options),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
    }

    /// <summary>A known option with a value the panel would misread is refused, and nothing is sent.</summary>
    /// <param name="key">The option.</param>
    /// <param name="value">The unusable value.</param>
    [Theory]
    [InlineData("diskQuotaMb", "0")]
    [InlineData("diskQuotaMb", "-5")]
    [InlineData("diskQuotaMb", "lots")]
    [InlineData("trafficQuotaMb", "1.5")]
    [InlineData("ipAddress", "not-an-address")]
    [InlineData("ipAddress", "1")]
    [InlineData("php", "yes")]
    [InlineData("letsEncrypt", "")]
    [InlineData("language", "English")]
    [InlineData("theme", "../x")]
    [InlineData("webServerId", "0")]
    [InlineData("resellerId", "-1")]
    public async Task Create_UnusableProductOption_IsRefusedWithoutARequest(string key, string value)
    {
        var options = new Dictionary<string, string> { [key] = value };

        var result = await Harness.Provider.CreateAccountAsync(
            ProviderHarness.Create(productOptions: options),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A repeated create that finishes a client without a site gives the site the product's options.</summary>
    [Fact]
    public async Task Create_RepeatFinishingASite_UsesTheProductOptions()
    {
        Harness.Panel.AddClient("acme01", domain: null);
        var options = new Dictionary<string, string> { [IspConfigProductOptionKeys.DiskQuotaMb] = "300" };

        await Harness.Provider.CreateAccountAsync(
            ProviderHarness.Create(productOptions: options),
            CancellationToken.None);

        var site = Assert.Single(Harness.Panel.Find("acme01")!.SiteFields);
        Assert.Equal(300, site["hd_quota"]!.GetValue<int>());
    }
}
