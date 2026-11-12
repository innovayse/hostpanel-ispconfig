using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>
/// The three answer types: a success always carries its value and a refusal always carries its reason.
/// </summary>
public sealed class IspConfigAnswerTypesTests
{
    /// <summary>An accepted reply carries its value, even a zero, and no refusal.</summary>
    [Fact]
    public void Reply_Accepted_CarriesItsValue()
    {
        var reply = IspConfigReply<int>.Accept(0);

        Assert.True(reply.TryGet(out var value, out _));
        Assert.Equal(0, value);
    }

    /// <summary>A refused reply carries its reason and no value.</summary>
    [Fact]
    public void Reply_Refused_CarriesItsReason()
    {
        var reply = IspConfigReply<string>.Refuse(PanelRefusalReason.AccessDenied);

        Assert.False(reply.TryGet(out var value, out var reason));
        Assert.Null(value);
        Assert.Equal(PanelRefusalReason.AccessDenied, reason);
    }

    /// <summary>A found lookup carries its value and is neither refused nor missing.</summary>
    [Fact]
    public void Lookup_Found_CarriesItsValue()
    {
        var lookup = IspConfigLookup<string>.Found("value");

        Assert.Equal(IspConfigOutcome.Accepted, lookup.Outcome);
        Assert.True(lookup.TryGet(out var value));
        Assert.Equal("value", value);
        Assert.False(lookup.TryGetRefusal(out _));
    }

    /// <summary>A missing lookup has no value and no refusal.</summary>
    [Fact]
    public void Lookup_Missing_HasNeitherValueNorRefusal()
    {
        var lookup = IspConfigLookup<string>.Missing();

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
        Assert.False(lookup.TryGet(out _));
        Assert.False(lookup.TryGetRefusal(out _));
    }

    /// <summary>A refused lookup carries its reason and no value.</summary>
    [Fact]
    public void Lookup_Refused_CarriesItsReason()
    {
        var lookup = IspConfigLookup<string>.Refuse(PanelRefusalReason.Other);

        Assert.Equal(IspConfigOutcome.Refused, lookup.Outcome);
        Assert.False(lookup.TryGet(out _));
        Assert.True(lookup.TryGetRefusal(out var reason));
        Assert.Equal(PanelRefusalReason.Other, reason);
    }

    /// <summary>
    /// A command result reports exactly the outcome it was built for, and only a refusal carries a reason.
    /// </summary>
    [Fact]
    public void CommandResult_ReportsItsOutcome()
    {
        Assert.Equal(IspConfigOutcome.Accepted, IspConfigCommandResult.Accept().Outcome);
        Assert.False(IspConfigCommandResult.Accept().TryGetRefusal(out _));
        Assert.Equal(IspConfigOutcome.Absent, IspConfigCommandResult.Missing().Outcome);
        Assert.False(IspConfigCommandResult.Missing().TryGetRefusal(out _));

        var refused = IspConfigCommandResult.Refuse(PanelRefusalReason.PasswordRejected);
        Assert.Equal(IspConfigOutcome.Refused, refused.Outcome);
        Assert.True(refused.TryGetRefusal(out var reason));
        Assert.Equal(PanelRefusalReason.PasswordRejected, reason);
    }

    /// <summary>The printed form of a new client masks the password and keeps the rest.</summary>
    [Fact]
    public void NewClient_ToString_MasksThePassword()
    {
        var client = new IspConfigNewClient("acme01", "Sample-pass-9154", "Sample Client", "owner@example.test", 1);

        var text = client.ToString();

        Assert.DoesNotContain("Sample-pass-9154", text, StringComparison.Ordinal);
        Assert.Contains("acme01", text, StringComparison.Ordinal);
        Assert.Contains("***", text, StringComparison.Ordinal);
    }
}
