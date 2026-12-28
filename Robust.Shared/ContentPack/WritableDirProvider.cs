using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Robust.Shared.ContentPack
{
    /// <inheritdoc />
    internal sealed class WritableDirProvider : IWritableDirProvider
    {
        // Files that are safe to open from the OS file browser, as we allow content to open one.
        // Do not add anything here that can run code, on any OS.
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "", ".bak", ".bin", ".bmp", ".csv", ".dat", ".dls", ".flac", ".ftl", ".gif", ".jpeg", ".jpg", ".json",
            ".log", ".md", ".mid", ".midi", ".mp3", ".ogg", ".old", ".png", ".rsi", ".sav", ".sf2", ".sf3", ".swsl",
            ".tga", ".tmp", ".toml", ".txt", ".wav", ".webp", ".yaml", ".yml", ".zip", ".zst", ".zstd",
            ".asc", ".sig", ".gpg", ".pgp", ".age"
        };

        // Matches 8.3 names, which are aliases for other files on Windows.
        private static readonly Regex ShortNameRegex = new("~[0-9]");

        private readonly bool _hideRootDir;
        private readonly string _originalRoot;
        private readonly WritablePathProtection _protectedPaths;

        public string RootDir { get; }

        string? IWritableDirProvider.RootDir => _hideRootDir ? null : RootDir;

        /// <summary>
        /// Constructs an instance of <see cref="WritableDirProvider"/>.
        /// </summary>
        /// <param name="rootDir">Root file system directory to allow writing.</param>
        /// <param name="hideRootDir">
        /// If true, <see cref="IWritableDirProvider.RootDir"/> is reported as null,
        /// and only files that are safe to open from the OS can be written.
        /// </param>
        /// <param name="protectedPaths">
        /// Paths that cannot be written to. A trailing slash declares a protected directory whose root may be created.
        /// </param>
        public WritableDirProvider(DirectoryInfo rootDir, bool hideRootDir, params ResPath[] protectedPaths)
        {
            // SafeGetResourcePath expects a trailing separator, including on subprovider roots.
            RootDir = Path.EndsInDirectorySeparator(rootDir.FullName)
                ? rootDir.FullName
                : rootDir.FullName + Path.DirectorySeparatorChar;
            _originalRoot = RootDir;
            _hideRootDir = hideRootDir;
            _protectedPaths = new WritablePathProtection(protectedPaths, GetFullPath, Path.DirectorySeparatorChar);
        }

        private WritableDirProvider(DirectoryInfo rootDir, WritableDirProvider parent)
            : this(rootDir, parent._hideRootDir)
        {
            _originalRoot = parent._originalRoot;
            _protectedPaths = parent._protectedPaths;
        }

        #region File Access

        /// <inheritdoc />
        public void CreateDir(ResPath path)
        {
            var fullPath = GetWritePath(path, allowProtectedRoot: true);
            HidePathErrors(path.ToString(), () => Directory.CreateDirectory(fullPath));
        }

        /// <inheritdoc />
        public void Delete(ResPath path)
        {
            var fullPath = GetFullPath(path);
            CheckRemovable(path, fullPath);
            CheckLinkSegments(path, fullPath);

            HidePathErrors(path.ToString(),
                () =>
                {
                    if (Directory.Exists(fullPath))
                    {
                        Directory.Delete(fullPath, true);
                    }
                    else if (File.Exists(fullPath))
                    {
                        File.Delete(fullPath);
                    }

                    return true;
                });
        }

        /// <inheritdoc />
        public bool Exists(ResPath path)
        {
            var fullPath = GetFullPath(path);
            return Directory.Exists(fullPath) || File.Exists(fullPath);
        }

        /// <inheritdoc />
        public (IEnumerable<ResPath> files, IEnumerable<ResPath> directories) Find(string pattern, bool recursive = true)
        {
            if (pattern.Contains(".."))
                throw new InvalidOperationException($"Pattern may not contain '..'. Pattern: {pattern}.");

            var rootLen = RootDir.Length - 1;
            var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            var files = HidePathErrors(pattern, () => Directory.GetFiles(RootDir, pattern, option));
            var dirs = HidePathErrors(pattern, () => Directory.GetDirectories(RootDir, pattern, option));

            var resFiles = new List<ResPath>(files.Length);
            var resDirs = new List<ResPath>(dirs.Length);

            foreach (var file in files)
            {
                if (file.Contains("\\..") || file.Contains("/.."))
                    continue;

                resFiles.Add(ResPath.FromRelativeSystemPath(file.Substring(rootLen)).ToRootedPath());
            }

            foreach (var dir in dirs)
            {
                if (dir.Contains("\\..") || dir.Contains("/.."))
                    continue;

                resDirs.Add(ResPath.FromRelativeSystemPath(dir.Substring(rootLen)).ToRootedPath());
            }

            return (resFiles, resDirs);
        }

        public IEnumerable<string> DirectoryEntries(ResPath path)
        {
            var fullPath = GetFullPath(path);

            if (!Directory.Exists(fullPath))
                yield break;

            foreach (var entry in HidePathErrors(path.ToString(), () => Directory.GetFileSystemEntries(fullPath)))
            {
                yield return Path.GetRelativePath(fullPath, entry);
            }
        }

        /// <inheritdoc />
        public bool IsDir(ResPath path)
        {
            return Directory.Exists(GetFullPath(path));
        }

        /// <inheritdoc />
        public Stream Open(ResPath path, FileMode fileMode, FileAccess access, FileShare share)
        {
            var write = fileMode != FileMode.Open || (access & FileAccess.Write) != 0;
            var fullPath = write ? GetWritePath(path) : GetFullPath(path);
            return HidePathErrors(path.ToString(), () => File.Open(fullPath, fileMode, access, share));
        }

        public IWritableDirProvider OpenSubdirectory(ResPath path)
        {
            // Check every segment against the original root before creating a new validation root.
            var fullPath = GetFullPath(path);
            CheckSafeName(path, fullPath);
            CheckLinkSegments(path, fullPath);
            if (!Directory.Exists(fullPath))
                throw new FileNotFoundException();

            var dirInfo = new DirectoryInfo(fullPath);
            return new WritableDirProvider(dirInfo, this);
        }

        /// <inheritdoc />
        public void Rename(ResPath oldPath, ResPath newPath)
        {
            CheckRemovable(oldPath, GetFullPath(oldPath));
            RenameProtected(oldPath, newPath);
        }

        /// <summary>
        /// Rename a file even if it is protected, for engine code.
        /// </summary>
        internal void RenameProtected(ResPath oldPath, ResPath newPath)
        {
            var fullOldPath = GetFullPath(oldPath);
            CheckLinkSegments(oldPath, fullOldPath);
            var fullNewPath = GetWritePath(newPath);
            HidePathErrors(oldPath.ToString(),
                () =>
                {
                    File.Move(fullOldPath, fullNewPath);
                    return true;
                });
        }

        public void OpenOsWindow(ResPath path)
        {
            if (!IsDir(path))
                path = path.Directory;

            var fullPath = GetFullPath(path);
            CheckSafeName(path, fullPath);
            CheckLinkSegments(path, fullPath);

            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = $"{Environment.GetEnvironmentVariable("SystemRoot")}\\explorer.exe",
                    Arguments = ".",
                    WorkingDirectory = fullPath,
                });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "open",
                    Arguments = ".",
                    WorkingDirectory = fullPath,
                });
            }
            else if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "xdg-open",
                    Arguments = ".",
                    WorkingDirectory = fullPath,
                });
            }
            else
            {
                throw new NotSupportedException("Opening OS windows not supported on this OS");
            }
        }

        #endregion

        public string GetFullPath(ResPath path)
        {
            if (!path.IsRooted)
            {
                throw new ArgumentException($"Path must be rooted. Path: {path}");
            }

            path = path.Clean();

            return PathHelpers.SafeGetResourcePath(RootDir, path);
        }

        // A lexical path can pass the protected-name checks while the OS follows a link.
        // The configured root is trusted. Inspect every existing entry *below* that root,
        // including subprovider roots and the final filename. The content API cannot create
        // links; this is not an atomic defense against a concurrent local filesystem writer.
        private void CheckLinkSegments(ResPath path, string fullPath)
        {
            if (!_hideRootDir && _protectedPaths.IsEmpty)
                return;

            HidePathErrors(path.ToString(), () =>
            {
                var relative = Path.GetRelativePath(_originalRoot, fullPath);
                if (relative == ".")
                    return true;

                var current = _originalRoot;
                foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
                {
                    current = Path.Join(current, segment);
                    try
                    {
                        // GetAttributes inspects the entry itself, including dangling links
                        // and Windows reparse points. Exists would miss dangling links.
                        if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                            throw new ArgumentException($"Linked path is not allowed: {path}");
                    }
                    catch (FileNotFoundException)
                    {
                        break; // This and the remaining entries are being created.
                    }
                    catch (DirectoryNotFoundException)
                    {
                        break;
                    }
                }

                return true;
            });
        }

        private string GetWritePath(ResPath path, bool allowProtectedRoot = false)
        {
            var fullPath = GetFullPath(path);
            CheckSafeName(path, fullPath);
            _protectedPaths.CheckNotProtected(path, fullPath, allowProtectedRoot);
            CheckLinkSegments(path, fullPath);
            return fullPath;
        }

        private void CheckSafeName(ResPath path, string fullPath)
        {
            if (!_hideRootDir || fullPath.Length <= RootDir.Length)
                return;

            // Directories are also checked, as some are executable (e.g. .app on macOS).
            foreach (var segment in fullPath[RootDir.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            {
                var extension = Path.GetExtension(segment);
                if (IsAlias(segment)
                    || !AllowedExtensions.Contains(extension) && !extension[1..].All(char.IsAsciiDigit))
                {
                    throw new ArgumentException($"File name is not allowed: {path}");
                }
            }
        }

        private static bool IsAlias(string segment)
        {
            // Windows can resolve these to a file with another name.
            return segment.Contains(':')
                   || segment.EndsWith('.')
                   || segment.EndsWith(' ')
                   || ShortNameRegex.IsMatch(segment)
                   || IsWindowsDeviceName(segment);
        }

        private static bool IsWindowsDeviceName(string segment)
        {
            // Windows resolves a DOS device basename even when followed by an extension.
            // NFKC also covers the superscript digits recognized in COM/LPT device names.
            var name = segment.Normalize(NormalizationForm.FormKC).Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
            return name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
                   || name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal)
                                           || name.StartsWith("LPT", StringComparison.Ordinal))
                                       && name[3] is >= '1' and <= '9';
        }

        private void CheckRemovable(ResPath path, string fullPath)
        {
            if (_protectedPaths.IsEmpty)
                return;

            _protectedPaths.CheckRemovable(path, fullPath);

            if (fullPath.Length > RootDir.Length
                && fullPath[RootDir.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(IsAlias))
            {
                throw new ArgumentException($"File name is not allowed: {path}");
            }
        }

        /// <summary>
        /// IO exceptions contain the real path on disk, don't leak that if we're hiding it.
        /// </summary>
        private T HidePathErrors<T>(string path, Func<T> func)
        {
            if (!_hideRootDir)
                return func();

            try
            {
                return func();
            }
            catch (FileNotFoundException)
            {
                throw new FileNotFoundException($"File not found: {path}", path);
            }
            catch (DirectoryNotFoundException)
            {
                throw new DirectoryNotFoundException($"Directory not found: {path}");
            }
            catch (UnauthorizedAccessException)
            {
                throw new UnauthorizedAccessException($"Access denied: {path}");
            }
            catch (IOException e)
            {
                throw new IOException($"IO error accessing {path}", e.HResult);
            }
        }
    }
}
