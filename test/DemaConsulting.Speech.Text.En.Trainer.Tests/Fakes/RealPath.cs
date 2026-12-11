namespace DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;

/// <summary>
///     Resolves the links in a path for a test expectation, without the code under test: the operating system's temporary folder is
///     itself behind a link on some platforms (on macOS <c>/var</c> is a link to <c>/private/var</c>), so a path built from it is
///     not spelled the way the guard, which resolves every link, returns it.
/// </summary>
internal static class RealPath
{
    /// <summary>
    ///     Gets the full path with the link in each existing component resolved to its final target.
    /// </summary>
    /// <param name="path">The path (it need not exist).</param>
    /// <returns>The full path, spelled by the real folders.</returns>
    public static string Of(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var segment in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo info = new DirectoryInfo(current);
            if (info.LinkTarget is not null && info.ResolveLinkTarget(true) is { } target)
            {
                // The target of the link can lie behind a link too: resolve it the same way
                current = Of(target.FullName);
            }
        }

        return current;
    }
}
