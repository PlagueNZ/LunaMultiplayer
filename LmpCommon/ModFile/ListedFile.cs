using System;
using System.IO;
using System.Linq;

namespace LmpCommon.ModFile
{
    /// <summary>
    /// PiMP (0.31.0-pimp.36, 24 Dec 2026): the mandatory list of LMPModControl.xml may name any file under GameData, not only
    /// DLLs. A settings file such as PiMPCareer.cfg decides prices and times, and players with different copies would play by
    /// different rules without anybody noticing. Files are named as DLLs are: the path under GameData, with forward slashes.
    /// </summary>
    public static class ListedFile
    {
        public static bool IsPlugin(string listedPath) => listedPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

        /// <summary>Where a listed file is on this computer. Null when the path leads out of GameData: the list comes from a server.</summary>
        public static string FullPath(string gameData, string listedPath)
        {
            if (string.IsNullOrWhiteSpace(listedPath)) return null;
            try
            {
                var root = Path.GetFullPath(gameData).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(Path.Combine(root, listedPath.Replace('\\', '/')));
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.Length > root.Length ? full : null;
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return null;
            }
        }

        /// <summary>The file's hash as the list writes it (AA-BB-...), or null when the file is missing, unreadable or outside GameData.</summary>
        public static string Sha(string gameData, string listedPath)
        {
            var file = FullPath(gameData, listedPath);
            if (file == null) return null;
            try
            {
                file = OnDisk(Path.GetFullPath(gameData), file);
                return file == null ? null : Common.CalculateSha256FileHash(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// The file whatever the case of its name: LMP lower-cases the list's paths, and on Linux that is another name. The exact
        /// name wins. Null when there is no such file.
        /// </summary>
        private static string OnDisk(string gameData, string file)
        {
            if (File.Exists(file)) return file;

            var current = gameData.TrimEnd('/', '\\');
            foreach (var name in file.Substring(current.Length + 1).Split(Path.DirectorySeparatorChar))
            {
                if (!Directory.Exists(current)) return null;
                current = Directory.GetFileSystemEntries(current)
                    .FirstOrDefault(e => string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase));
                if (current == null) return null;
            }
            return File.Exists(current) ? current : null;
        }
    }
}
