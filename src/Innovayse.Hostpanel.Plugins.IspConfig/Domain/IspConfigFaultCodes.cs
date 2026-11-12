using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// Turns the <c>code</c> member of an ISPConfig answer into an <see cref="IspConfigFault"/>. Only the code is read,
/// never the <c>message</c>: the message is free text that can echo a user name, a domain or a password, so it decides
/// nothing and is never logged. A code not listed here (<c>no_group_found</c> and <c>error_user_too_many_logins</c>
/// among them, see the README) is <see cref="IspConfigFault.Unrecognised"/>.
/// </summary>
public static class IspConfigFaultCodes
{
    /// <summary>The code of a call that ran.</summary>
    public const string Ok = "ok";

    /// <summary>The code of a remote user that may not call the function.</summary>
    public const string PermissionDenied = "permission_denied";

    /// <summary>The code of a remote user and password the panel does not accept.</summary>
    public const string LoginFailed = "login_failed";

    /// <summary>The code of a lookup that found no client.</summary>
    public const string NoClientFound = "no_client_found";

    /// <summary>The code of a write whose data the panel's validation rejected.</summary>
    public const string DataProcessingError = "data_processing_error";

    /// <summary>Reads a code.</summary>
    /// <param name="code">The <c>code</c> member of the answer, or <see langword="null"/> when it had none.</param>
    /// <returns>
    /// The fault the code stands for; <see cref="IspConfigFault.Unrecognised"/> for a missing or unknown code.
    /// </returns>
    public static IspConfigFault Classify(string? code)
    {
        return code switch
        {
            Ok => IspConfigFault.None,
            PermissionDenied => IspConfigFault.PermissionDenied,
            LoginFailed => IspConfigFault.LoginFailed,
            NoClientFound => IspConfigFault.NotFound,
            DataProcessingError => IspConfigFault.Invalid,
            _ => IspConfigFault.Unrecognised,
        };
    }
}
