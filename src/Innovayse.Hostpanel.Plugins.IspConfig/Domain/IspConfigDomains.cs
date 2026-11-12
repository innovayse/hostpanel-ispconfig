namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The rule for the primary domain of an account, checked before any request so an unusable name never reaches the
/// panel.
/// </summary>
public static class IspConfigDomains
{
    /// <summary>The most characters a domain name may have.</summary>
    public const int MaxLength = 253;

    /// <summary>The most characters one label of a domain name may have.</summary>
    public const int MaxLabelLength = 63;

    /// <summary>The character that separates the labels of a domain name.</summary>
    private const char LabelSeparator = '.';

    /// <summary>The character a label may neither start nor end with.</summary>
    private const char Hyphen = '-';

    /// <summary>
    /// Tells whether a name is a domain ISPConfig can host: dot separated labels of ASCII letters, digits and hyphens,
    /// at least two labels.
    /// </summary>
    /// <param name="domain">The name the host sent, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is at most <see cref="MaxLength"/> characters, has at least one dot, and
    /// every label is 1 to <see cref="MaxLabelLength"/> letters, digits or hyphens that does not start or end with a
    /// hyphen.
    /// </returns>
    public static bool IsValid(string? domain)
    {
        if (string.IsNullOrEmpty(domain) || domain.Length > MaxLength || !domain.Contains(LabelSeparator))
        {
            return false;
        }

        foreach (var label in domain.Split(LabelSeparator))
        {
            if (!IsValidLabel(label))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether one label is well formed.</summary>
    /// <param name="label">The text between two dots.</param>
    /// <returns>
    /// <see langword="true"/> for 1 to <see cref="MaxLabelLength"/> letters, digits or hyphens, not starting or ending
    /// with a hyphen.
    /// </returns>
    private static bool IsValidLabel(string label)
    {
        if (label.Length is 0 or > MaxLabelLength || label[0] == Hyphen || label[^1] == Hyphen)
        {
            return false;
        }

        foreach (var character in label)
        {
            var allowed = character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or Hyphen;
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }
}
