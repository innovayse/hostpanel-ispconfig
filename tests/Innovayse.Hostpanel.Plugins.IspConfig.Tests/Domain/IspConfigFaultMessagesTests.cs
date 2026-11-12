using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Domain;

/// <summary>
/// How the message of a fault answer is placed: the fixed sentences of the panel's source are compared exactly and
/// only from the functions that can raise them, the report of the panel's validation must have its exact shape, and any
/// other text leaves the outcome open.
/// </summary>
public sealed class IspConfigFaultMessagesTests
{
    /// <summary>
    /// Each fixed sentence of the panel's source reads as its fault from the function that raises it.
    /// </summary>
    /// <param name="method">The function that was called.</param>
    /// <param name="message">The sentence.</param>
    /// <param name="expected">The fault.</param>
    [Theory]
    [InlineData(
        "client_get",
        "You do not have the permissions to access this function.",
        IspConfigFault.PermissionDenied)]
    [InlineData("login", "The login failed. Username or password wrong.", IspConfigFault.LoginFailed)]
    [InlineData("login", "The login is not allowed from 192.0.2.7", IspConfigFault.LoginFailed)]
    [InlineData("login", "The login is not allowed from 2001:db8::7", IspConfigFault.LoginFailed)]
    [InlineData("client_get_by_username", "There is no user account for this user name.", IspConfigFault.NotFound)]
    public void Classify_FixedSentence_IsItsFault(string method, string message, IspConfigFault expected)
    {
        Assert.Equal(expected, IspConfigFaultMessages.Classify(method, message));
    }

    /// <summary>A sentence is not believed from a function that cannot raise it.</summary>
    /// <param name="method">The function that was called.</param>
    /// <param name="message">The sentence.</param>
    [Theory]
    [InlineData("client_get", "There is no user account for this user name.")]
    [InlineData("client_delete_everything", "There is no user account for this user name.")]
    [InlineData("client_get_by_username", "The login failed. Username or password wrong.")]
    [InlineData("client_add", "The login is not allowed from 192.0.2.7")]
    public void Classify_SentenceFromAnotherFunction_IsUnrecognised(string method, string message)
    {
        Assert.Equal(IspConfigFault.Unrecognised, IspConfigFaultMessages.Classify(method, message));
    }

    /// <summary>
    /// A report of lines closed exactly by the mark and a line break, the last line with or without the break, is a
    /// rejected write.
    /// </summary>
    /// <param name="message">The report.</param>
    [Theory]
    [InlineData("username_error_unique<br />\r\nDuplicate username<br />")]
    [InlineData("Duplicate username<br />")]
    [InlineData("password_error_weak<br />\r\n")]
    [InlineData("first line<br />\r\nsecond line<br />\r\n")]
    public void Classify_ValidationReport_IsInvalid(string message)
    {
        Assert.Equal(IspConfigFault.Invalid, IspConfigFaultMessages.Classify("client_add", message));
    }

    /// <summary>A report is believed only from the writes the panel validates.</summary>
    [Fact]
    public void Classify_ValidationReportFromARead_IsUnrecognised()
    {
        Assert.Equal(IspConfigFault.Unrecognised, IspConfigFaultMessages.Classify("client_get_all", "a<br />\r\n"));
    }

    /// <summary>
    /// Any other text leaves the outcome open: texts of faults the plugin does not act on, a database error, a
    /// sentence that is not exactly a known one, trailing white space, a mark that is not at the end of every line,
    /// and a report with a blank line or markup inside a line.
    /// </summary>
    /// <param name="message">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("There is no group for this client ID.")]
    [InlineData("The Session is expired or does not exist.")]
    [InlineData("Invalid reseller")]
    [InlineData("Duplicate entry 'acme01' for key 'username' INSERT INTO client (username) VALUES ('acme01')")]
    [InlineData("You do not have the permissions to access this function. ")]
    [InlineData("you do not have the permissions to access this function.")]
    [InlineData("no_client_found")]
    [InlineData("A<br />B")]
    [InlineData("A<br /> ")]
    [InlineData("A<br />\r\n\r\n")]
    [InlineData("<br />")]
    [InlineData("a<b>x</b><br />")]
    [InlineData("A<br />\r\nB")]
    public void Classify_OtherText_IsUnrecognised(string? message)
    {
        Assert.Equal(IspConfigFault.Unrecognised, IspConfigFaultMessages.Classify("client_add", message));
    }
}
