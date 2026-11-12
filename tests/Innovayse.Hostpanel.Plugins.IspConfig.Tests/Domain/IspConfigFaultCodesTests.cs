using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>
/// What the code of an answer says: only listed codes are acted on, and the sentence of the answer plays no part.
/// </summary>
public sealed class IspConfigFaultCodesTests
{
    /// <summary>Each listed code reads as its fault.</summary>
    /// <param name="code">The code.</param>
    /// <param name="expected">The fault.</param>
    [Theory]
    [InlineData("ok", IspConfigFault.None)]
    [InlineData("permission_denied", IspConfigFault.PermissionDenied)]
    [InlineData("login_failed", IspConfigFault.LoginFailed)]
    [InlineData("no_client_found", IspConfigFault.NotFound)]
    [InlineData("data_processing_error", IspConfigFault.Invalid)]
    public void Classify_ListedCode_IsItsFault(string code, IspConfigFault expected)
    {
        Assert.Equal(expected, IspConfigFaultCodes.Classify(code));
    }

    /// <summary>
    /// A missing, empty, unknown or differently cased code is not recognised, so the call throws instead of guessing.
    /// </summary>
    /// <param name="code">The code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("remote_fault")]
    [InlineData("OK")]
    [InlineData("session_does_not_exist")]
    [InlineData("ok acme01")]
    public void Classify_UnknownCode_IsUnrecognised(string? code)
    {
        Assert.Equal(IspConfigFault.Unrecognised, IspConfigFaultCodes.Classify(code));
    }
}
