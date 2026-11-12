using Innovayse.Hostpanel.Plugins.IspConfig.Domain;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>The rule for the primary domain of an account.</summary>
public sealed class IspConfigDomainsTests
{
    /// <summary>Well formed domain names are valid.</summary>
    /// <param name="domain">The name.</param>
    [Theory]
    [InlineData("example.test")]
    [InlineData("Sub-Domain.Example.co.uk")]
    [InlineData("a1.b2")]
    public void IsValid_WellFormed_IsTrue(string domain)
    {
        Assert.True(IspConfigDomains.IsValid(domain));
    }

    /// <summary>
    /// Names that are missing, have no dot, an empty or hyphen edged label, a space, non ASCII text or a control
    /// character are refused.
    /// </summary>
    /// <param name="domain">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("example..test")]
    [InlineData(".example.test")]
    [InlineData("example.test.")]
    [InlineData("-example.test")]
    [InlineData("example-.test")]
    [InlineData("exa mple.test")]
    [InlineData("exampl\u00E9.test")]
    [InlineData("example.test\n")]
    [InlineData("example.te\u0000st")]
    public void IsValid_Malformed_IsFalse(string? domain)
    {
        Assert.False(IspConfigDomains.IsValid(domain));
    }

    /// <summary>The length limits of a label and of the whole name are exact.</summary>
    [Fact]
    public void IsValid_LengthLimits_AreExact()
    {
        var label = new string('a', IspConfigDomains.MaxLabelLength);
        Assert.True(IspConfigDomains.IsValid(label + ".test"));
        Assert.False(IspConfigDomains.IsValid(label + "a.test"));
        Assert.False(IspConfigDomains.IsValid(string.Join('.', Enumerable.Repeat(label, 5))));
    }
}
