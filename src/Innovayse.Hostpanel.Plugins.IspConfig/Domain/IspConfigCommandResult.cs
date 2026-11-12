using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// How ISPConfig answered a write that returns nothing the plugin needs: it did it, the client is not there, or the
/// panel refused for a reason. Built only through <see cref="Accept"/>, <see cref="Missing"/> and
/// <see cref="Refuse"/>.
/// </summary>
public sealed class IspConfigCommandResult
{
    /// <summary>The reason of a refusal; unused otherwise.</summary>
    private readonly PanelRefusalReason _reason;

    /// <summary>Initializes the result.</summary>
    /// <param name="outcome">How the panel answered.</param>
    /// <param name="reason">The reason of a refusal.</param>
    private IspConfigCommandResult(IspConfigOutcome outcome, PanelRefusalReason reason)
    {
        Outcome = outcome;
        _reason = reason;
    }

    /// <summary>Gets how the panel answered.</summary>
    public IspConfigOutcome Outcome { get; }

    /// <summary>Builds the answer for a write the panel carried out.</summary>
    /// <returns>An <see cref="IspConfigOutcome.Accepted"/> result.</returns>
    public static IspConfigCommandResult Accept()
    {
        return new IspConfigCommandResult(IspConfigOutcome.Accepted, default);
    }

    /// <summary>Builds the answer for a client the panel does not hold.</summary>
    /// <returns>An <see cref="IspConfigOutcome.Absent"/> result.</returns>
    public static IspConfigCommandResult Missing()
    {
        return new IspConfigCommandResult(IspConfigOutcome.Absent, default);
    }

    /// <summary>Builds the answer for a refused write.</summary>
    /// <param name="reason">Why the panel refused.</param>
    /// <returns>An <see cref="IspConfigOutcome.Refused"/> result.</returns>
    public static IspConfigCommandResult Refuse(PanelRefusalReason reason)
    {
        return new IspConfigCommandResult(IspConfigOutcome.Refused, reason);
    }

    /// <summary>Reads the reason of a refusal.</summary>
    /// <param name="reason">The reason, set when the panel refused.</param>
    /// <returns><see langword="true"/> when the panel refused.</returns>
    public bool TryGetRefusal(out PanelRefusalReason reason)
    {
        reason = _reason;
        return Outcome == IspConfigOutcome.Refused;
    }
}
