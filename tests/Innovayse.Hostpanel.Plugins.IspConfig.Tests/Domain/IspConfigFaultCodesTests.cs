using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>
/// What the code and message of an answer say: the code separates a call that ran from a fault, and the message
/// separates one fault from another, because the panel's JSON server gives every fault the same code.
/// </summary>
public sealed class IspConfigFaultCodesTests
{
    /// <summary>A call that ran is no fault, whatever its message holds.</summary>
    /// <param name="message">The message.</param>
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("There is no user account for this user name.")]
    public void Classify_Ok_IsNone(string? message)
    {
        Assert.Equal(IspConfigFault.None, IspConfigFaultCodes.Classify("client_get", "ok", message));
    }

    /// <summary>A fault of the called function is placed by its message.</summary>
    /// <param name="method">The function that was called.</param>
    /// <param name="message">The message.</param>
    /// <param name="expected">The fault.</param>
    [Theory]
    [InlineData(
        "client_get",
        "You do not have the permissions to access this function.",
        IspConfigFault.PermissionDenied)]
    [InlineData("login", "The login failed. Username or password wrong.", IspConfigFault.LoginFailed)]
    [InlineData("client_get_by_username", "There is no user account for this user name.", IspConfigFault.NotFound)]
    [InlineData("client_add", "username_error_unique<br />\r\nDuplicate username<br />", IspConfigFault.Invalid)]
    [InlineData("client_get", "Failed for acme01 on isp.example.test", IspConfigFault.Unrecognised)]
    public void Classify_RemoteFault_IsPlacedByTheMessage(string method, string message, IspConfigFault expected)
    {
        Assert.Equal(expected, IspConfigFaultCodes.Classify(method, "remote_fault", message));
    }

    /// <summary>
    /// A fault's own code is never in the answer of the JSON server, so a code other than <c>ok</c> and
    /// <c>remote_fault</c> is not acted on, whatever message comes with it.
    /// </summary>
    /// <param name="code">The code.</param>
    [Theory]
    [InlineData("permission_denied")]
    [InlineData("login_failed")]
    [InlineData("no_client_found")]
    [InlineData("data_processing_error")]
    [InlineData("invalid_method")]
    public void Classify_FaultOwnCode_IsUnrecognised(string code)
    {
        const string known = "There is no user account for this user name.";

        var fault = IspConfigFaultCodes.Classify("client_get_by_username", code, known);

        Assert.Equal(IspConfigFault.Unrecognised, fault);
    }

    /// <summary>
    /// A missing, empty, unknown or differently cased code is not recognised, so the call throws instead of guessing.
    /// </summary>
    /// <param name="code">The code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("OK")]
    [InlineData("Remote_Fault")]
    [InlineData("session_does_not_exist")]
    [InlineData("ok acme01")]
    public void Classify_UnknownCode_IsUnrecognised(string? code)
    {
        Assert.Equal(IspConfigFault.Unrecognised, IspConfigFaultCodes.Classify("client_get", code, string.Empty));
    }
}
