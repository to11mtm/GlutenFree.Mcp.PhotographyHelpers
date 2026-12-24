namespace BurstImage.Core;

/// <summary>A request that the caller can fix: bad path, bad argument, folder outside the allowed roots.</summary>
public sealed class ToolInputException(string message) : Exception(message);

/// <summary>Limits every path to the configured root folders, after resolving symbolic links.</summary>
public sealed class AllowedRoots
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string[] _roots;

    public AllowedRoots(IEnumerable<string> roots)
    {
        _roots = roots.Select(r => Path.TrimEndingDirectorySeparator(ResolveLinks(Path.GetFullPath(r)))).ToArray();
        if (_roots.Length == 0) throw new ArgumentException("At least one root folder is required.", nameof(roots));
        foreach (var r in _roots)
            if (!Directory.Exists(r)) throw new ArgumentException($"Root folder does not exist: {r}", nameof(roots));
    }

    public string RequireFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) throw new ToolInputException("folder is required.");
        if (!Path.IsPathFullyQualified(folder)) throw new ToolInputException("folder must be an absolute path.");
        string full = ResolveLinks(Path.GetFullPath(folder));
        // The root check comes first, so a caller cannot use the error text to learn what exists elsewhere.
        if (!Contains(full)) throw new ToolInputException("folder is outside the allowed root folders.");
        if (!Directory.Exists(full)) throw new ToolInputException("folder does not exist.");
        return full;
    }

    public bool ContainsFile(string file) => Contains(ResolveLinks(Path.GetFullPath(file)));

    private bool Contains(string full) => _roots.Any(r =>
        full.Equals(r, PathComparison) ||
        full.StartsWith(Path.EndsInDirectorySeparator(r) ? r : r + Path.DirectorySeparatorChar, PathComparison));

    /// <summary>Resolves links in every path segment, not just the last one.</summary>
    private static string ResolveLinks(string full)
    {
        for (int pass = 0; pass < 40; pass++)
        {
            string current = Path.GetPathRoot(full)!;
            string[] parts = full[current.Length..].Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
            string? replaced = null;
            for (int i = 0; i < parts.Length; i++)
            {
                current = Path.Combine(current, parts[i]);
                string? target = new FileInfo(current).LinkTarget;
                if (target is null) continue;
                string absolute = Path.GetFullPath(target, Path.GetDirectoryName(current)!);
                replaced = Path.GetFullPath(Path.Combine([absolute, .. parts[(i + 1)..]]));
                break;
            }
            if (replaced is null) return full;
            full = replaced;
        }
        throw new ToolInputException("too many symbolic links in the path.");
    }
}
