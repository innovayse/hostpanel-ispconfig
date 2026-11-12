using System.Net;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;

/// <summary>
/// A call to ISPConfig ended in a way that leaves the outcome unknown: the panel could not be reached, did not answer
/// in time, answered an HTTP error or from another host, answered something that is not its remote API, or answered a
/// fault the plugin does not know. The host retries the operation. The message names the kind of failure and the HTTP
/// status and nothing else: no response body, no address, no credential, no session and no account name. The
/// exception never carries an inner exception, because the fault behind it can name the address or an argument.
/// </summary>
public sealed class IspConfigApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="failure">What went wrong.</param>
    /// <param name="status">
    /// The HTTP status the server answered, or <see langword="null"/> when no status is involved.
    /// </param>
    public IspConfigApiException(IspConfigFailure failure, HttpStatusCode? status = null)
        : base(Describe(failure, status))
    {
        Failure = failure;
        Status = status;
    }

    /// <summary>Gets what went wrong.</summary>
    public IspConfigFailure Failure { get; }

    /// <summary>
    /// Gets the HTTP status the server answered, or <see langword="null"/> when no status is involved.
    /// </summary>
    public HttpStatusCode? Status { get; }

    /// <summary>Builds the message, which holds only words of this plugin's own.</summary>
    /// <param name="failure">What went wrong.</param>
    /// <param name="status">The HTTP status, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string Describe(IspConfigFailure failure, HttpStatusCode? status)
    {
        var text = $"An ISPConfig call ended with an unknown outcome ({failure}";
        return status is { } code ? $"{text}, HTTP {(int)code})." : $"{text}).";
    }
}
