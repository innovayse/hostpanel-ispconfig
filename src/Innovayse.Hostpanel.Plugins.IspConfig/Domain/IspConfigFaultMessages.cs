using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// Places the <c>message</c> of an ISPConfig fault answer. The panel's JSON server gives every fault the code
/// <c>remote_fault</c> and drops the fault's own code, so the message is all that tells a missing client from a refused
/// function. Three kinds of text are known from the panel's source: the fixed English sentences of the remote login and
/// of the client lookup, compared exactly (ordinal, no trimming), and the report of the panel's form validation, whose
/// every line is <c>&lt;text&gt;&lt;br /&gt;</c> followed by a carriage return and a line feed, the last line without
/// them when the client add appended it. A sentence is believed only from the functions that can raise it. A message
/// that is none of these leaves the outcome open and is <see cref="IspConfigFault.Unrecognised"/>. The message is only
/// compared: it is never kept, logged or put in an exception, because it can echo what the caller sent.
/// </summary>
internal static class IspConfigFaultMessages
{
    /// <summary>The sentence of a remote user that may not call the function.</summary>
    public const string PermissionDenied = "You do not have the permissions to access this function.";

    /// <summary>The sentence of a remote user name or password the panel does not accept.</summary>
    public const string LoginFailed = "The login failed. Username or password wrong.";

    /// <summary>
    /// The start of the sentence of a remote user that may not sign in from the caller's address; the address follows
    /// it, which is the one place the panel's source ends a sentence with a variable.
    /// </summary>
    public const string LoginNotAllowedFrom = "The login is not allowed from ";

    /// <summary>The sentence of a lookup by user name that finds no login.</summary>
    public const string NoLoginForUsername = "There is no user account for this user name.";

    /// <summary>The remote function that signs in.</summary>
    private const string LoginMethod = "login";

    /// <summary>The remote function that looks a login up by user name.</summary>
    private const string LookupMethod = "client_get_by_username";

    /// <summary>The functions whose data the panel's form validation checks.</summary>
    private static readonly string[] ValidatedMethods = ["client_add", "client_update", "sites_web_domain_add"];

    /// <summary>The exact shape of a validation report: lines of text closed by the mark and a line break.</summary>
    private static readonly Regex ValidationReport = new(
        @"\A(?:[^\r\n<>]+<br />\r\n)*[^\r\n<>]+<br />(?:\r\n)?\z",
        RegexOptions.CultureInvariant);

    /// <summary>Reads a message.</summary>
    /// <param name="method">The remote function that was called.</param>
    /// <param name="message">
    /// The <c>message</c> member of a fault answer, or <see langword="null"/> when it had none.
    /// </param>
    /// <returns>
    /// The fault the message stands for; <see cref="IspConfigFault.Unrecognised"/> for a missing or unknown message.
    /// </returns>
    public static IspConfigFault Classify(string method, string? message)
    {
        if (message is null)
        {
            return IspConfigFault.Unrecognised;
        }

        if (method == LoginMethod && message.StartsWith(LoginNotAllowedFrom, StringComparison.Ordinal))
        {
            return IspConfigFault.LoginFailed;
        }

        if (Array.IndexOf(ValidatedMethods, method) >= 0 && ValidationReport.IsMatch(message))
        {
            return IspConfigFault.Invalid;
        }

        return message switch
        {
            PermissionDenied => IspConfigFault.PermissionDenied,
            LoginFailed when method == LoginMethod => IspConfigFault.LoginFailed,
            NoLoginForUsername when method == LookupMethod => IspConfigFault.NotFound,
            _ => IspConfigFault.Unrecognised,
        };
    }
}
