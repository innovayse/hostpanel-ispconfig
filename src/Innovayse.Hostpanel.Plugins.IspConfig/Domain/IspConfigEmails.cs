using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>The rule for the contact e-mail address of an account, checked before any request.</summary>
public static class IspConfigEmails
{
    /// <summary>The most characters an e-mail address may have.</summary>
    public const int MaxLength = 254;

    /// <summary>The most characters the part before the at sign may have.</summary>
    public const int MaxLocalPartLength = 64;

    /// <summary>The character that separates the local part from the domain.</summary>
    private const char AtSign = '@';

    /// <summary>Tells whether an address has the shape of an e-mail address the panel can store.</summary>
    /// <param name="email">The address the host has for the client, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the address is at most <see cref="MaxLength"/> characters, can be sent
    /// (<see cref="IspConfigInputRules.IsSendable"/>), has exactly one at sign, a local part of 1 to
    /// <see cref="MaxLocalPartLength"/> characters without white space, and a domain that
    /// <see cref="IspConfigDomains.IsValid"/> accepts.
    /// </returns>
    public static bool IsValid([NotNullWhen(true)] string? email)
    {
        if (!IspConfigInputRules.IsSendable(email) || email.Length > MaxLength)
        {
            return false;
        }

        var separator = email.IndexOf(AtSign);
        if (separator < 1 || separator != email.LastIndexOf(AtSign))
        {
            return false;
        }

        var localPart = email[..separator];
        return localPart.Length <= MaxLocalPartLength
            && !localPart.Any(char.IsWhiteSpace)
            && IspConfigDomains.IsValid(email[(separator + 1)..]);
    }
}
