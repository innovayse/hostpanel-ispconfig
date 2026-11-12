namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

/// <summary>Why a call to ISPConfig ended with an unknown outcome. The values start at 1 and 0 is not valid.</summary>
public enum IspConfigFailure
{
    /// <summary>The request could not be sent or the connection broke: a refused address or a broken stream.</summary>
    Transport = 1,

    /// <summary>The server answered an HTTP status that is not a success.</summary>
    HttpStatus = 2,

    /// <summary>The server answered, but not with the JSON envelope of the ISPConfig remote API.</summary>
    NotAnApiReply = 3,

    /// <summary>The answer carries a fault this plugin does not know, so what happened is not known.</summary>
    UnrecognisedFault = 4,

    /// <summary>The answer is longer than the size cap the plugin reads.</summary>
    ReplyTooLarge = 5,

    /// <summary>
    /// The answers of the panel contradict each other, for example a client that was just created cannot be found.
    /// </summary>
    Inconsistent = 6,

    /// <summary>
    /// The headers or the body of the answer did not arrive within the time the plugin waits, while the caller had not
    /// cancelled, so what the panel did with the call is not known.
    /// </summary>
    TimedOut = 7,

    /// <summary>
    /// The answer did not come from the server the call was sent to (a redirect to another host), so it is not read.
    /// </summary>
    UnexpectedHost = 8,
}
