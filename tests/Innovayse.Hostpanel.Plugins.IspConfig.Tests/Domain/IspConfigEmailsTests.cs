using Innovayse.Hostpanel.Plugins.IspConfig.Domain;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>The rule for the contact e-mail address of an account.</summary>
public sealed class IspConfigEmailsTests
{
    /// <summary>Ordinary addresses are valid.</summary>
    /// <param name="email">The address.</param>
    [Theory]
    [InlineData("owner@example.test")]
    [InlineData("first.last+tag@mail.example.test")]
    public void IsValid_Ordinary_IsTrue(string email)
    {
        Assert.True(IspConfigEmails.IsValid(email));
    }

    /// <summary>
    /// Missing addresses, addresses without or with several at signs, with white space, a bad domain or a control
    /// character are refused.
    /// </summary>
    /// <param name="email">The address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("owner")]
    [InlineData("@example.test")]
    [InlineData("owner@")]
    [InlineData("a@b@example.test")]
    [InlineData("own er@example.test")]
    [InlineData("owner@localhost")]
    [InlineData("owner@example.test\n")]
    [InlineData("ow\u0001ner@example.test")]
    public void IsValid_Malformed_IsFalse(string? email)
    {
        Assert.False(IspConfigEmails.IsValid(email));
    }

    /// <summary>The length limits of the whole address and of its local part are exact.</summary>
    [Fact]
    public void IsValid_LengthLimits_AreExact()
    {
        var atLimit = new string('a', IspConfigEmails.MaxLocalPartLength);
        var overLimit = new string('a', IspConfigEmails.MaxLocalPartLength + 1);
        var longDomain = string.Join('.', Enumerable.Repeat(new string('b', 60), 5));

        Assert.True(IspConfigEmails.IsValid(atLimit + "@example.test"));
        Assert.False(IspConfigEmails.IsValid(overLimit + "@example.test"));
        Assert.False(IspConfigEmails.IsValid("a@" + longDomain + ".test"));
    }
}
