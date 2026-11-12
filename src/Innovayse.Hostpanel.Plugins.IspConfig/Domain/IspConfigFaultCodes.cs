using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// Turns the <c>code</c> and the <c>message</c> members of an ISPConfig answer into an <see cref="IspConfigFault"/>.
/// The panel's JSON server answers <c>ok</c> for a call that ran and <c>remote_fault</c> for every fault, whatever the
/// fault's own code was, so a fault is placed by <see cref="IspConfigFaultMessages"/>. Any other code, such as the
/// <c>invalid_method</c> of a function the server cannot dispatch, is <see cref="IspConfigFault.Unrecognised"/>.
/// </summary>
public static class IspConfigFaultCodes
{
    /// <summary>The code of a call that ran.</summary>
    public const string Ok = "ok";

    /// <summary>The code the JSON server gives every fault; the fault's own code never reaches the answer.</summary>
    public const string RemoteFault = "remote_fault";

    /// <summary>Reads an answer's code and message.</summary>
    /// <param name="method">
    /// The remote function that was called; some texts are only believed from some functions.
    /// </param>
    /// <param name="code">The <c>code</c> member of the answer, or <see langword="null"/> when it had none.</param>
    /// <param name="message">
    /// The <c>message</c> member of the answer, or <see langword="null"/> when it had none.
    /// </param>
    /// <returns>
    /// The fault the answer stands for; <see cref="IspConfigFault.Unrecognised"/> for a missing or unknown code, and
    /// for a fault whose message is not known.
    /// </returns>
    public static IspConfigFault Classify(string method, string? code, string? message)
    {
        return code switch
        {
            Ok => IspConfigFault.None,
            RemoteFault => IspConfigFaultMessages.Classify(method, message),
            _ => IspConfigFault.Unrecognised,
        };
    }
}
