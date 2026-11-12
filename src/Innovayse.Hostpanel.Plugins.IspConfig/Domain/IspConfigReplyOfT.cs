using System.Diagnostics.CodeAnalysis;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The answer of an ISPConfig call that returns data and cannot miss a client: the data, or the reason the panel
/// refused. Built only through <see cref="Accept"/> and <see cref="Refuse"/>, so a success always carries its value and
/// a refusal always carries its reason.
/// </summary>
/// <typeparam name="T">The kind of data the call returns.</typeparam>
public sealed class IspConfigReply<T>
    where T : notnull
{
    /// <summary>The data of a success; unused for a refusal.</summary>
    private readonly T? _value;

    /// <summary>The reason of a refusal; unused for a success.</summary>
    private readonly PanelRefusalReason _reason;

    /// <summary>Whether this reply holds data.</summary>
    private readonly bool _accepted;

    /// <summary>Initializes the reply.</summary>
    /// <param name="accepted">Whether the reply holds data.</param>
    /// <param name="value">The data of a success.</param>
    /// <param name="reason">The reason of a refusal.</param>
    private IspConfigReply(bool accepted, T? value, PanelRefusalReason reason)
    {
        _accepted = accepted;
        _value = value;
        _reason = reason;
    }

    /// <summary>Builds the reply of a call that returned data.</summary>
    /// <param name="value">The data.</param>
    /// <returns>An accepted reply.</returns>
    public static IspConfigReply<T> Accept(T value)
    {
        return new IspConfigReply<T>(true, value, default);
    }

    /// <summary>Builds the reply of a refused call.</summary>
    /// <param name="reason">Why the panel refused.</param>
    /// <returns>A refused reply.</returns>
    public static IspConfigReply<T> Refuse(PanelRefusalReason reason)
    {
        return new IspConfigReply<T>(false, default, reason);
    }

    /// <summary>Reads the reply.</summary>
    /// <param name="value">The data, set when the call returned data.</param>
    /// <param name="refusal">The reason, set when the call was refused.</param>
    /// <returns>
    /// <see langword="true"/> when the call returned data; <see langword="false"/> when it was refused, whose reason is
    /// <paramref name="refusal"/>.
    /// </returns>
    public bool TryGet([MaybeNullWhen(false)] out T value, out PanelRefusalReason refusal)
    {
        refusal = _reason;
        if (_accepted && _value is { } data)
        {
            value = data;
            return true;
        }

        value = default;
        return false;
    }
}
