using System.Globalization;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>
/// Reads the loose values of the ISPConfig JSON server, which prints database values as numbers or as text.
/// </summary>
internal static class IspConfigJson
{
    /// <summary>Reads a whole number that is written as a JSON number or as a JSON text.</summary>
    /// <param name="element">The value.</param>
    /// <param name="number">The number, set when the value is a whole number that fits.</param>
    /// <returns><see langword="true"/> when the value is a whole number.</returns>
    public static bool TryReadNumber(JsonElement element, out int number)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                return element.TryGetInt32(out number);
            case JsonValueKind.String:
                return TryReadNumber(element.GetString(), out number);
            default:
                number = 0;
                return false;
        }
    }

    /// <summary>Reads a whole number that is written as text.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="number">The number, set when the text is a whole number that fits.</param>
    /// <returns>
    /// <see langword="true"/> when the text is a whole number without a sign or a fraction.
    /// </returns>
    public static bool TryReadNumber(string? text, out int number)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Reads a whole number, possibly negative, that is written as text.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="number">The number, set when the text is a whole number that fits.</param>
    /// <returns><see langword="true"/> when the text is a whole number with an optional leading minus.</returns>
    public static bool TryReadSigned(string? text, out long number)
    {
        return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Reads a value that is a JSON text.</summary>
    /// <param name="element">The value.</param>
    /// <returns>The text, or <see langword="null"/> when the value is not a non-empty text.</returns>
    public static string? ReadText(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = element.GetString();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
