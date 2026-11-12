using Innovayse.Hostpanel.Plugins.IspConfig.Domain;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>The rule for a client user name.</summary>
public sealed class IspConfigUsernamesTests
{
    /// <summary>Names of ASCII letters, digits, dots, hyphens and underscores are valid.</summary>
    /// <param name="username">The name.</param>
    [Theory]
    [InlineData("a")]
    [InlineData("acme01")]
    [InlineData("Acme.Hosting-01_x")]
    public void IsValid_AllowedCharacters_IsTrue(string username)
    {
        Assert.True(IspConfigUsernames.IsValid(username));
    }

    /// <summary>A name of exactly the longest length is valid and one character more is not.</summary>
    [Fact]
    public void IsValid_LengthLimit_IsAtSixtyFour()
    {
        Assert.True(IspConfigUsernames.IsValid(new string('a', IspConfigUsernames.MaxLength)));
        Assert.False(IspConfigUsernames.IsValid(new string('a', IspConfigUsernames.MaxLength + 1)));
    }

    /// <summary>
    /// Missing, empty and malformed names are refused, including white space, quotes, non ASCII text and control
    /// characters.
    /// </summary>
    /// <param name="username">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("acme 01")]
    [InlineData("acme\"01")]
    [InlineData("acme/01")]
    [InlineData("\u00E9acme")]
    [InlineData("acme\u0001")]
    [InlineData("acme\n")]
    public void IsValid_Malformed_IsFalse(string? username)
    {
        Assert.False(IspConfigUsernames.IsValid(username));
    }
}
