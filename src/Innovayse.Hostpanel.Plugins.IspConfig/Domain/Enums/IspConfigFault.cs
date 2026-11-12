namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

/// <summary>
/// What the <c>code</c> and <c>message</c> members of an ISPConfig answer say. The values start at 1 and 0 is not
/// valid.
/// </summary>
public enum IspConfigFault
{
    /// <summary>The call ran: the code is <c>ok</c>.</summary>
    None = 1,

    /// <summary>The remote user is known and signed in, but is not allowed to call this function.</summary>
    PermissionDenied = 2,

    /// <summary>The panel did not accept the remote user and password.</summary>
    LoginFailed = 3,

    /// <summary>The panel holds no client for what was asked.</summary>
    NotFound = 4,

    /// <summary>The panel rejected the data of a write: its validation refused it.</summary>
    Invalid = 5,

    /// <summary>
    /// A code or a message this plugin does not know. The outcome of the call is unknown, so it is raised and never
    /// answered.
    /// </summary>
    Unrecognised = 6,
}
