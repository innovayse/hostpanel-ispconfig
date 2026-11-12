using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The rule for an ISPConfig client user name, checked before any request so an unusable name never reaches the panel.
/// The rule is the narrow part of the panel's own pattern that every ISPConfig release accepts; the panel may still
/// refuse a name it reserves.
/// </summary>
public static class IspConfigUsernames
{
    /// <summary>The most characters a client user name may have.</summary>
    public const int MaxLength = 64;

    /// <summary>
    /// Tells whether a name is one ISPConfig can accept: ASCII letters, digits, dots, hyphens and underscores.
    /// </summary>
    /// <param name="username">The name the host chose, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is 1 to <see cref="MaxLength"/> characters of the allowed set.
    /// </returns>
    public static bool IsValid([NotNullWhen(true)] string? username)
    {
        if (string.IsNullOrEmpty(username) || username.Length > MaxLength)
        {
            return false;
        }

        foreach (var character in username)
        {
            var allowed = character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9')
                or '.' or '-' or '_';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }
}
