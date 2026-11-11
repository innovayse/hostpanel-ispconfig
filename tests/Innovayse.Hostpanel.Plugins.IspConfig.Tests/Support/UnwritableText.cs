namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// The characters the plugin never sends. They are written as escapes and held in constants so a test can build a value from
/// them at run time: an attribute cannot carry a lone surrogate, because attribute arguments are stored as UTF-8.
/// </summary>
internal static class UnwritableText
{
    /// <summary>A control character, the start of heading.</summary>
    public const char Control = '\u0001';

    /// <summary>A high surrogate with no low surrogate after it.</summary>
    public const char LoneHigh = '\uD800';

    /// <summary>A low surrogate with no high surrogate before it.</summary>
    public const char LoneLow = '\uDC00';

    /// <summary>The non-character U+FFFE.</summary>
    public const char NonCharacterFffe = '\uFFFE';

    /// <summary>The non-character U+FFFF.</summary>
    public const char NonCharacterFfff = '\uFFFF';
}
