using System.Diagnostics.CodeAnalysis;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The answer of an ISPConfig read that names one client: the data, no such client, or the reason the panel refused.
/// Built only through <see cref="Found"/>, <see cref="Missing"/> and <see cref="Refuse"/>, so a found result always
/// carries its value.
/// </summary>
/// <typeparam name="T">The kind of data the read returns.</typeparam>
public sealed class IspConfigLookup<T>
    where T : notnull
{
    /// <summary>The data of a found result; unused otherwise.</summary>
    private readonly T? _value;

    /// <summary>The reason of a refusal; unused otherwise.</summary>
    private readonly PanelRefusalReason _reason;

    /// <summary>Initializes the lookup.</summary>
    /// <param name="outcome">How the panel answered.</param>
    /// <param name="value">The data of a found result.</param>
    /// <param name="reason">The reason of a refusal.</param>
    private IspConfigLookup(IspConfigOutcome outcome, T? value, PanelRefusalReason reason)
    {
        Outcome = outcome;
        _value = value;
        _reason = reason;
    }

    /// <summary>Gets how the panel answered.</summary>
    public IspConfigOutcome Outcome { get; }

    /// <summary>Builds the answer for data the panel returned.</summary>
    /// <param name="value">The data.</param>
    /// <returns>An <see cref="IspConfigOutcome.Accepted"/> lookup.</returns>
    public static IspConfigLookup<T> Found(T value)
    {
        return new IspConfigLookup<T>(IspConfigOutcome.Accepted, value, default);
    }

    /// <summary>Builds the answer for a client the panel does not hold.</summary>
    /// <returns>An <see cref="IspConfigOutcome.Absent"/> lookup.</returns>
    public static IspConfigLookup<T> Missing()
    {
        return new IspConfigLookup<T>(IspConfigOutcome.Absent, default, default);
    }

    /// <summary>Builds the answer for a refused read.</summary>
    /// <param name="reason">Why the panel refused.</param>
    /// <returns>An <see cref="IspConfigOutcome.Refused"/> lookup.</returns>
    public static IspConfigLookup<T> Refuse(PanelRefusalReason reason)
    {
        return new IspConfigLookup<T>(IspConfigOutcome.Refused, default, reason);
    }

    /// <summary>Reads the data of a found result.</summary>
    /// <param name="value">The data, set when the panel returned it.</param>
    /// <returns><see langword="true"/> when the panel returned data.</returns>
    public bool TryGet([MaybeNullWhen(false)] out T value)
    {
        if (Outcome == IspConfigOutcome.Accepted && _value is { } data)
        {
            value = data;
            return true;
        }

        value = default;
        return false;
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
