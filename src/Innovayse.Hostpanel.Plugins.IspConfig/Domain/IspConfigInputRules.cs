using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The policy for what goes into a request to ISPConfig. Every value travels inside a JSON text, and a value is sent only
/// when every character of it can be written there and read back unchanged. That rules out control characters, lone
/// surrogates (JSON has no way to carry half of a pair) and the two non-characters U+FFFE and U+FFFF. A value that fails
/// the rule is refused before anything is sent, so it never reaches the panel and is never retried. Beyond that, ISPConfig's
/// own naming rules apply and the plugin does not repeat them.
/// </summary>
public static class IspConfigInputRules
{
    /// <summary>The first non-character at the end of the Basic Multilingual Plane.</summary>
    private const char NonCharacterFffe = '\uFFFE';

    /// <summary>The second non-character at the end of the Basic Multilingual Plane.</summary>
    private const char NonCharacterFfff = '\uFFFF';

    /// <summary>Tells whether a value may be sent to ISPConfig.</summary>
    /// <param name="value">The value, which may be <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="false"/> for a missing or empty value and for one that holds a control character, a lone surrogate,
    /// U+FFFE or U+FFFF; <see langword="true"/> otherwise.
    /// </returns>
    public static bool IsSendable([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsControl(character) || character is NonCharacterFffe or NonCharacterFfff)
            {
                return false;
            }

            if (char.IsHighSurrogate(character))
            {
                // A high surrogate is valid only when a low one follows; the pair is then read as one character.
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1]))
                {
                    return false;
                }

                index++;
            }
            else if (char.IsLowSurrogate(character))
            {
                return false;
            }
        }

        return true;
    }
}
