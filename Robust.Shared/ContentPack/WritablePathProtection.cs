using System;
using System.Linq;
using System.Text;
using Robust.Shared.Utility;

namespace Robust.Shared.ContentPack;

/// <summary>
/// Keeps write protection anchored to the original provider root, including through subproviders.
/// A protected path denotes a directory only if its declaration ends in a slash.
/// </summary>
internal sealed class WritablePathProtection
{
    private readonly char _separator;
    private readonly (string Path, bool IsDirectory)[] _paths;

    public bool IsEmpty => _paths.Length == 0;

    public WritablePathProtection(ResPath[] protectedPaths, Func<ResPath, string> getFullPath, char separator)
    {
        _separator = separator;
        _paths = protectedPaths.Select(path =>
            (Normalize(getFullPath(path)), path.CanonPath.EndsWith(ResPath.Separator))).ToArray();
    }

    public void CheckNotProtected(ResPath path, string fullPath, bool allowDirectoryRoot = false)
    {
        var normalized = Normalize(fullPath);
        foreach (var (protectedPath, isDirectory) in _paths)
        {
            if (normalized == protectedPath && !(allowDirectoryRoot && isDirectory)
                || normalized.StartsWith(protectedPath + _separator, StringComparison.Ordinal))
            {
                throw new ArgumentException($"Path is protected: {path}");
            }
        }
    }

    public void CheckRemovable(ResPath path, string fullPath)
    {
        CheckNotProtected(path, fullPath);

        // Removing a directory also removes all its descendants.
        var directory = Normalize(fullPath) + _separator;
        if (_paths.Any(p => p.Path.StartsWith(directory, StringComparison.Ordinal)))
            throw new ArgumentException($"Path contains protected files: {path}");
    }

    private string Normalize(string path)
    {
        // File systems can be case and normalization insensitive.
        return path.TrimEnd(_separator).Normalize(NormalizationForm.FormKC).ToUpperInvariant();
    }
}
