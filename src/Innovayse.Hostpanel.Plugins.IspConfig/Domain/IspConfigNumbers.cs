using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>Reads whole numbers that arrive as text from the host.</summary>
internal static class IspConfigNumbers
{
    /// <summary>Reads a positive whole number written with digits only.</summary>
    /// <param name="text">The text.</param>
    /// <param name="number">The number.</param>
    /// <returns><see langword="true"/> when the text is digits only and the number is above zero.</returns>
    public static bool TryPositive(string text, out int number)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
    }
}
