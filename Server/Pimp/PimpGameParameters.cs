using Server.Context;
using Server.Log;
using System;
using System.IO;

namespace Server.Pimp
{
    /// <summary>
    /// PiMP universe difficulty (30 Nov 2026; Documents/plans/2026-11-30_Universe_difficulty_settings.md
    /// in the PiMP repo, stage S1). The universe's difficulty is one file, Universe/GameParameters.cfg:
    /// KSP's whole PARAMETERS node (GameParameters.Save), every stock tab and every mod's tab, whatever
    /// mods they come from. The server never reads inside it; it sends the text to every joining game
    /// with the settings reply, and the game loads the tabs its mods know. No file: joining is as
    /// before, from GameplaySettings.xml.
    /// </summary>
    public static class PimpGameParameters
    {
        public const string FileName = "GameParameters.cfg";

        public static string FilePath => Path.Combine(ServerContext.UniverseDirectory, FileName);

        /// <summary>The file's text, or false (and empty) when the universe has none or it cannot be read.</summary>
        public static bool TryRead(out string text) => TryRead(FilePath, out text);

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
