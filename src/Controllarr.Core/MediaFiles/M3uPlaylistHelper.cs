using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Controllarr.Core.MediaFiles
{
    public static class M3uPlaylistHelper
    {
        private static readonly HashSet<string> MultiDiscExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".chd", ".rvz", ".cue", ".iso", ".gdi", ".ccd", ".mds", ".pbp", ".cso", ".wbfs"
        };

        private static readonly Regex DiscSuffixRegex = new Regex(
            @"\s*\((?:Disc|Disk|Side)\s*[A-Z0-9]+(?:\s+of\s+[A-Z0-9]+)?\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool HasDiscSuffix(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && DiscSuffixRegex.IsMatch(name);
        }

        public static string StripDiscSuffix(string fileNameWithoutExtension)
        {
            if (string.IsNullOrWhiteSpace(fileNameWithoutExtension))
            {
                return string.Empty;
            }

            var stripped = DiscSuffixRegex.Replace(fileNameWithoutExtension, string.Empty);
            return Regex.Replace(stripped, @"\s{2,}", " ").Trim();
        }

        public static List<string> EnsureM3uPlaylistsForDirectory(string directoryPath, bool recursive = false)
        {
            var generated = new List<string>();
            if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            {
                return generated;
            }

            var dirsToScan = new List<string> { directoryPath };
            if (recursive)
            {
                try
                {
                    dirsToScan.AddRange(Directory.GetDirectories(directoryPath, "*", SearchOption.AllDirectories));
                }
                catch (Exception)
                {
                    // Ignore inaccessible subdirectories
                }
            }

            foreach (var dir in dirsToScan)
            {
                generated.AddRange(GenerateInSingleDirectory(dir));
                generated.AddRange(GenerateFromSiblingDiscFolders(dir));
            }

            return generated.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static List<string> GenerateInSingleDirectory(string dir)
        {
            var generated = new List<string>();
            if (!Directory.Exists(dir))
            {
                return generated;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(dir);
            }
            catch (Exception)
            {
                return generated;
            }

            var discGroups = files
                .Where(f => MultiDiscExtensions.Contains(Path.GetExtension(f)))
                .Select(f => new
                {
                    FullPath = f,
                    Name = Path.GetFileNameWithoutExtension(f)
                })
                .Where(x => HasDiscSuffix(x.Name))
                .GroupBy(x => StripDiscSuffix(x.Name), StringComparer.OrdinalIgnoreCase)
                .Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() > 1);

            foreach (var group in discGroups)
            {
                var ordered = group.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(x => Path.GetFileName(x.FullPath))
                    .ToList();

                var m3uPath = Path.Combine(dir, $"{group.Key}.m3u");
                if (WriteM3uIfChanged(m3uPath, ordered))
                {
                    generated.Add(m3uPath);
                }
            }

            return generated;
        }

        private static List<string> GenerateFromSiblingDiscFolders(string parentDir)
        {
            var generated = new List<string>();
            if (!Directory.Exists(parentDir))
            {
                return generated;
            }

            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(parentDir);
            }
            catch (Exception)
            {
                return generated;
            }

            var folderDiscEntries = new List<(string BaseTitle, string RelativePath)>();
            foreach (var subDir in subDirs)
            {
                var subDirName = Path.GetFileName(subDir);
                if (!HasDiscSuffix(subDirName))
                {
                    continue;
                }

                var baseTitle = StripDiscSuffix(subDirName);
                if (string.IsNullOrWhiteSpace(baseTitle))
                {
                    continue;
                }

                string[] subFiles;
                try
                {
                    subFiles = Directory.GetFiles(subDir);
                }
                catch (Exception)
                {
                    continue;
                }

                var primaryDisc = subFiles
                    .Where(f => MultiDiscExtensions.Contains(Path.GetExtension(f)))
                    .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(primaryDisc))
                {
                    var rel = Path.Combine(subDirName, Path.GetFileName(primaryDisc)).Replace('\\', '/');
                    folderDiscEntries.Add((baseTitle, rel));
                }
            }

            foreach (var group in folderDiscEntries.GroupBy(e => e.BaseTitle, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                var ordered = group.Select(x => x.RelativePath)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var m3uPath = Path.Combine(parentDir, $"{group.Key}.m3u");
                if (WriteM3uIfChanged(m3uPath, ordered))
                {
                    generated.Add(m3uPath);
                }
            }

            return generated;
        }

        private static bool WriteM3uIfChanged(string m3uPath, IReadOnlyList<string> lines)
        {
            var content = string.Join("\n", lines) + "\n";
            try
            {
                if (File.Exists(m3uPath))
                {
                    var existing = File.ReadAllText(m3uPath, Encoding.UTF8);
                    if (string.Equals(existing.Replace("\r\n", "\n"), content, StringComparison.Ordinal))
                    {
                        return false;
                    }
                }

                File.WriteAllText(m3uPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
