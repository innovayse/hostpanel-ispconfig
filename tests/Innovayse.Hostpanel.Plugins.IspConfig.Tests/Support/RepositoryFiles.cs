using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// Reads the files of the repository as they are written in it, not the copies beside the test assembly, so a test
/// checks what a release would ship.
/// </summary>
internal static class RepositoryFiles
{
    /// <summary>The plugin project folder below the repository root.</summary>
    private const string PluginProject = "Innovayse.Hostpanel.Plugins.IspConfig";

    /// <summary>
    /// Finds the repository root: the nearest folder above the test output that holds a solution file.
    /// </summary>
    /// <returns>The repository root folder.</returns>
    public static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>
    /// Builds the path of a file or folder inside the repository.
    /// </summary>
    /// <param name="segments">The path segments below the repository root.</param>
    /// <returns>The full path.</returns>
    public static string Resolve(params string[] segments)
    {
        return System.IO.Path.Combine([Root(), .. segments]);
    }

    /// <summary>
    /// Builds the path of a file or folder inside the plugin project.
    /// </summary>
    /// <param name="segments">The path segments below the plugin project folder.</param>
    /// <returns>The full path.</returns>
    public static string PluginPath(params string[] segments)
    {
        return Resolve(["src", PluginProject, .. segments]);
    }

    /// <summary>
    /// Reads the manifest as written in the repository.
    /// </summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(File.ReadAllText(PluginPath("plugin.json")));
    }
}
