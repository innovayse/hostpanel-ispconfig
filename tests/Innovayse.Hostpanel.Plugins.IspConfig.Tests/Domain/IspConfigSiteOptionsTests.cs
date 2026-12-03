using Innovayse.Hostpanel.Plugins.IspConfig.Domain;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>The reading of a product's options into the choices of an account.</summary>
public sealed class IspConfigSiteOptionsTests
{
    /// <summary>No options, and an empty set, give the defaults.</summary>
    [Fact]
    public void TryParse_NoOptions_ReturnsTheDefaults()
    {
        Assert.True(IspConfigSiteOptions.TryParse(null, out var none));
        Assert.True(IspConfigSiteOptions.TryParse(new Dictionary<string, string>(), out var empty));

        Assert.Equal(IspConfigSiteOptions.Defaults, none);
        Assert.Equal(IspConfigSiteOptions.Defaults, empty);
        Assert.Equal(-1, none.DiskQuotaMb);
        Assert.Equal("*", none.IpAddress);
        Assert.True(none.Php);
        Assert.False(none.LetsEncrypt);
        Assert.Null(none.WebServerId);
        Assert.Equal(0, none.ResellerId);
    }

    /// <summary>An unlimited quota is written as -1, and an IPv6 address is accepted in its canonical text.</summary>
    [Fact]
    public void TryParse_UnlimitedQuotaAndIpv6_AreAccepted()
    {
        var values = new Dictionary<string, string>
        {
            [IspConfigProductOptionKeys.DiskQuotaMb] = "-1",
            [IspConfigProductOptionKeys.IpAddress] = "2001:db8::1",
        };

        Assert.True(IspConfigSiteOptions.TryParse(values, out var options));
        Assert.Equal(-1, options.DiskQuotaMb);
        Assert.Equal("2001:db8::1", options.IpAddress);
    }

    /// <summary>A quota above the limit of the plugin is refused.</summary>
    [Fact]
    public void TryParse_QuotaTooLarge_IsRefused()
    {
        var values = new Dictionary<string, string> { [IspConfigProductOptionKeys.TrafficQuotaMb] = "100000001" };

        Assert.False(IspConfigSiteOptions.TryParse(values, out var options));
        Assert.Equal(IspConfigSiteOptions.Defaults, options);
    }
}
