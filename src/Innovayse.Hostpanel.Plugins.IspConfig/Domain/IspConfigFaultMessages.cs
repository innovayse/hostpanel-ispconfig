using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// Places the <c>message</c> of an ISPConfig fault answer. The panel's JSON server gives every fault the code
/// <c>remote_fault</c> and drops the fault's own code, so the message is all that tells a missing client from a refused
/// function. Three kinds of text are known from the panel's source: the fixed English sentences of the remote login and
/// of the client lookup, which are compared exactly, and the report of the panel's form validation, whose every line is
/// closed by <c>&lt;br /&gt;</c>. A message that is none of these leaves the outcome open and is
/// <see cref="IspConfigFault.Unrecognised"/>. The message is only compared: it is never kept, logged or put in an
/// exception, because it can echo what the caller sent.
/// </summary>
internal static class IspConfigFaultMessages
{
    /// <summary>The sentence of a remote user that may not call the function.</summary>
    public const string PermissionDenied = "You do not have the permissions to access this function.";

    /// <summary>The sentence of a remote user name or password the panel does not accept.</summary>
    public const string LoginFailed = "The login failed. Username or password wrong.";

    /// <summary>
    /// The start of the sentence of a remote user that may not sign in from the caller's address; the address follows
    /// it.
    /// </summary>
    public const string LoginNotAllowedFrom = "The login is not allowed from ";

    /// <summary>The sentence of a lookup by user name that finds no login.</summary>
    public const string NoLoginForUsername = "There is no user account for this user name.";

    /// <summary>The mark that closes every line of the panel's validation report.</summary>
    public const string ValidationLineEnd = "<br />";

    /// <summary>Reads a message.</summary>
    /// <param name="message">
    /// The <c>message</c> member of a fault answer, or <see langword="null"/> when it had none.
    /// </param>
    /// <returns>
    /// The fault the message stands for; <see cref="IspConfigFault.Unrecognised"/> for a missing or unknown message.
    /// </returns>
    public static IspConfigFault Classify(string? message)
    {
        if (message is null)
        {
            return IspConfigFault.Unrecognised;
        }

        if (message.StartsWith(LoginNotAllowedFrom, StringComparison.Ordinal))
        {
            return IspConfigFault.LoginFailed;
        }

        if (message.TrimEnd().EndsWith(ValidationLineEnd, StringComparison.Ordinal))
        {
            return IspConfigFault.Invalid;
        }

        return message switch
        {
            PermissionDenied => IspConfigFault.PermissionDenied,
            LoginFailed => IspConfigFault.LoginFailed,
            NoLoginForUsername => IspConfigFault.NotFound,
            _ => IspConfigFault.Unrecognised,
        };
    }
}
