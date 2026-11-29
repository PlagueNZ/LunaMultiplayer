using Server.Context;
using Server.Log;
using System;
using System.IO;

namespace Server.System
{
    /// <summary>
    /// PiMP universe difficulty (30 Nov 2026; Documents/plans/2026-11-30_Universe_difficulty_settings.md
    /// in the PiMP repo, stage S1). The universe's difficulty is one file, Universe/GameParameters.cfg:
    /// KSP's whole PARAMETERS node (GameParameters.Save), every stock tab and every mod's tab, whatever
    /// mods they come from. The server never reads inside it; it sends the text to every joining game
    /// with the settings reply, and the game loads the tabs its mods know. No file: joining is as
    /// before, from GameplaySettings.xml.
    /// </summary>
    public static class UniverseDifficulty
    {
        public const string FileName = "GameParameters.cfg";

        public static string FilePath => Path.Combine(ServerContext.UniverseDirectory, FileName);

        /// <summary>The file's text, or false (and empty) when the universe has none or it cannot be read.</summary>
        public static bool TryRead(out string text) => TryRead(FilePath, out text);

        /// <summary>Largest file accepted from an admin: far above any real difficulty block (tens of KB).</summary>
        public const int MaxChars = 1 << 20;

        /// <summary>
        /// An admin's new difficulty (S2): saved as the universe's file. The previous file, if any, is kept beside
        /// it as GameParameters.cfg.&lt;UTC&gt; (the plan's undo). The text must hold a PARAMETERS node; nothing else
        /// inside it is checked, so any mod's tab is kept as it is.
        /// </summary>
        public static bool Save(string text, string playerName) => Save(FilePath, text, playerName, DateTime.UtcNow);

        public static bool Save(string path, string text, string playerName, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxChars || !text.Contains("PARAMETERS"))
            {
                LunaLog.Warning($"[PiMP] universe difficulty from {playerName} refused: {(string.IsNullOrWhiteSpace(text) ? "empty" : text.Length > MaxChars ? $"{text.Length} chars, over {MaxChars}" : "no PARAMETERS node")}");
                return false;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                if (File.Exists(path))
                    File.Copy(path, $"{path}.{nowUtc:yyyyMMdd-HHmmss}", true);
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                File.Move(tmp, path, true);
                LunaLog.Normal($"[PiMP] universe difficulty set by {playerName}: {text.Length} chars saved to {FileName}");
                return true;
            }
            catch (Exception e)
            {
                LunaLog.Error($"[PiMP] universe difficulty from {playerName} not saved: {e.Message}");
                return false;
            }
        }

        public static bool TryRead(string path, out string text)
        {
            text = string.Empty;
            try
            {
                if (!File.Exists(path)) return false;
                text = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(text)) return true;
                text = string.Empty;
                return false;
            }
            catch (Exception e)
            {
                LunaLog.Error($"[PiMP] universe difficulty: could not read {path}: {e.Message}");
                text = string.Empty;
                return false;
            }
        }
    }
}
