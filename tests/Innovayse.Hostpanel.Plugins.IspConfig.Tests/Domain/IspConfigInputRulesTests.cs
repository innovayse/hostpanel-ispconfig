using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>The policy for what may be sent to the panel: control characters, lone surrogates and the two non-characters never are.</summary>
public sealed class IspConfigInputRulesTests
{
    /// <summary>Gets values with a lone or reversed surrogate, built at run time because an attribute cannot carry one.</summary>
    public static TheoryData<string> SurrogateValues => new()
    {
        "lone high " + UnwritableText.LoneHigh,
        "lone high " + UnwritableText.LoneHigh + " then text",
        UnwritableText.LoneLow + " lone low",
        "reversed " + UnwritableText.LoneLow + UnwritableText.LoneHigh,
        UnwritableText.LoneHigh.ToString(),
        UnwritableText.LoneLow.ToString(),
    };

    /// <summary>Gets values with U+FFFE or U+FFFF, wherever they sit.</summary>
    public static TheoryData<string> NonCharacterValues => new()
    {
        "a" + UnwritableText.NonCharacterFffe + "b",
        "a" + UnwritableText.NonCharacterFfff + "b",
        UnwritableText.NonCharacterFffe.ToString(),
        UnwritableText.NonCharacterFfff.ToString(),
    };

    /// <summary>Ordinary text, text with spaces and punctuation, non ASCII letters and a well formed surrogate pair can be sent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("a")]
    [InlineData("Sample-pass-9154")]
    [InlineData("two words, and: punctuation!")]
    [InlineData("caf\u00E9 \u4E2D\u6587")]
    [InlineData("pair \uD83D\uDE00 ok")]
    public void IsSendable_Ordinary_IsTrue(string value)
    {
        Assert.True(IspConfigInputRules.IsSendable(value));
    }

    /// <summary>Missing and empty values cannot be sent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void IsSendable_MissingOrEmpty_IsFalse(string? value)
    {
        Assert.False(IspConfigInputRules.IsSendable(value));
    }

    /// <summary>Control characters cannot be sent, wherever they are.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("a\u0000b")]
    [InlineData("a\u0001b")]
    [InlineData("tab\u0009here")]
    [InlineData("line\u000Abreak")]
    [InlineData("carriage\u000Dreturn")]
    [InlineData("delete\u007Fchar")]
    [InlineData("\u0085next line")]
    public void IsSendable_ControlCharacter_IsFalse(string value)
    {
        Assert.False(IspConfigInputRules.IsSendable(value));
    }

    /// <summary>A lone high surrogate, a lone low surrogate and a reversed pair cannot be sent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [MemberData(nameof(SurrogateValues))]
    public void IsSendable_LoneSurrogate_IsFalse(string value)
    {
        Assert.False(IspConfigInputRules.IsSendable(value));
    }

    /// <summary>The non-characters U+FFFE and U+FFFF cannot be sent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [MemberData(nameof(NonCharacterValues))]
    public void IsSendable_NonCharacter_IsFalse(string value)
    {
        Assert.False(IspConfigInputRules.IsSendable(value));
    }
}
