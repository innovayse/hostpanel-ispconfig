using System.Globalization;
using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests;

/// <summary>
/// The <c>.editorconfig</c> of the repository holds only rules that apply to it: no rule of an analyzer package the
/// build does not reference, which would do nothing and hide that the rule is not enforced, and no line longer than the
/// maximum the file itself declares.
/// </summary>
public sealed class EditorConfigTests
{
    /// <summary>
    /// A line that sets the severity of a StyleCop rule, such as <c>dotnet_diagnostic.SA1600.severity</c>.
    /// </summary>
    private static readonly Regex StyleCopRule = new(
        @"^\s*dotnet_diagnostic\.SA\d+\.severity\b",
        RegexOptions.CultureInvariant);

    /// <summary>A line that declares the maximum line length of every file.</summary>
    private static readonly Regex MaxLineLength = new(
        @"^max_line_length\s*=\s*(\d+)\s*$",
        RegexOptions.CultureInvariant);

    /// <summary>Reads the lines of the <c>.editorconfig</c> as written in the repository.</summary>
    /// <returns>The lines.</returns>
    private static string[] ReadLines()
    {
        return File.ReadAllLines(RepositoryFiles.Resolve(".editorconfig"));
    }

    /// <summary>
    /// A StyleCop rule is configured only while a StyleCop package is referenced; without the package the rule never
    /// runs, so the line says the rule is enforced when it is not.
    /// </summary>
    [Fact]
    public void EditorConfig_HoldsNoStyleCopRuleWhileNoStyleCopPackageIsReferenced()
    {
        var packages = File.ReadAllText(RepositoryFiles.Resolve("Directory.Packages.props"));
        var referenced = packages.Contains("StyleCop", StringComparison.OrdinalIgnoreCase);

        var configured = ReadLines().Where(line => StyleCopRule.IsMatch(line)).ToList();

        Assert.True(
            referenced || configured.Count == 0,
            "StyleCop rules are configured but no StyleCop package is referenced: " + string.Join("; ", configured));
    }

    /// <summary>The file keeps every line within the maximum line length it declares for all files.</summary>
    [Fact]
    public void EditorConfig_KeepsItsLinesWithinTheMaximumLineLength()
    {
        var lines = ReadLines();
        var declared = lines.Select(line => MaxLineLength.Match(line)).First(match => match.Success);
        var maximum = int.Parse(declared.Groups[1].Value, CultureInfo.InvariantCulture);

        var tooLong = lines.Where(line => line.Length > maximum).ToList();

        Assert.True(tooLong.Count == 0, tooLong.Count + " line(s) are longer than " + maximum + " characters.");
    }
}
