using LunaConfigNode.CfgNode;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// PiMP (29 Dec 2026): our own mod in place of ResearchBodies and Tarsier. Its scenario is a list of lines, one for each
        /// thing that happened, only ever added. Two copies are joined line by line; of two lines about the same thing the
        /// earlier one stays, and both copies give the same result in either order. The mod joins in the same way (SaveData.Take),
        /// so the rules here must stay the same as there. A line that the mod would not read is not carried over.
        /// </summary>
        private static readonly string[] ObservatoryLines = { "id", "level", "world", "signal", "photo", "job", "paid" };

        private static List<string> KeepObservatory(ConfigNode existing, ConfigNode incoming)
        {
            var kept = new List<string>();
            foreach (var kind in ObservatoryLines)
            {
                var sent = new Dictionary<string, CfgNodeValue<string, string>>();
                foreach (var line in incoming.GetValues(kind))
                    if (ObservatoryKey(kind, line.Value) is string key && !sent.ContainsKey(key)) sent[key] = line;

                foreach (var have in existing.GetValues(kind).Select(v => v.Value).ToList())
                {
                    if (!(ObservatoryKey(kind, have) is string key)) continue;
                    if (!sent.TryGetValue(key, out var line))
                    {
                        line = new CfgNodeValue<string, string>(kind, have);
                        incoming.CreateValue(line);
                        sent[key] = line;
                    }
                    else if (ObservatoryWins(kind, have, line.Value)) line.Value = have;
                    else continue;
                    kept.Add($"{kind} {have}");
                }
            }

            // A copy that never began: from a game where the mod could not start. Its settings say nothing.
            if (IsTrue(existing, "chosen") && !IsTrue(incoming, "chosen"))
            {
                foreach (var key in new[] { "chosen", "hide", "inSettings", "start" })
                    if (Text(existing, key) is string value) SetText(incoming, key, value);
                kept.Add("chosen");
            }
            return kept;
        }

        /// <summary>What a line is about, or null when the mod would not read it.</summary>
        private static string ObservatoryKey(string kind, string line)
        {
            var part = (line ?? "").Split('|');
            var first = part[0].Trim();
            if (first == "") return null;
            switch (kind)
            {
                case "id": return "";
                case "level": return part.Length >= 3 && Time(part[0], out var n) && n >= 2 && n <= 9 && Time(part[1], out _) ? "" : null;
                case "world": return first;
                case "signal": return part.Length >= 3 && Time(part[1], out _) && Time(part[2], out _) ? first : null;
                case "photo": return part.Length >= 3 && Time(part[1], out _) ? line.Trim() : null;
                case "job": return part.Length >= 4 && part[1].Trim() != "" && Time(part[2], out _) && Time(part[3], out _) ? first + "|" + part[1].Trim() : null;
                case "paid": return part.Length >= 2 && Time(part[1], out _) ? first : null;
                default: return null;
            }
        }

        /// <summary>Of two lines with the same key: is a the one that stays?</summary>
        private static bool ObservatoryWins(string kind, string a, string b)
        {
            string[] x = a.Split('|'), y = b.Split('|');
            int order;
            switch (kind)
            {
                case "id": return string.CompareOrdinal(a.Trim(), b.Trim()) < 0;
                case "level":
                    order = At(y, 0).CompareTo(At(x, 0));                                      // the highest
                    if (order == 0) order = At(x, 1).CompareTo(At(y, 1));
                    return order < 0 || (order == 0 && string.CompareOrdinal(x[2].Trim(), y[2].Trim()) < 0);
                case "world":
                    order = At(x, 1).CompareTo(At(y, 1));
                    return order < 0 || (order == 0 && string.CompareOrdinal(Rest(x), Rest(y)) < 0);
                case "signal":
                    order = At(x, 1).CompareTo(At(y, 1));
                    return order < 0 || (order == 0 && At(x, 2) > At(y, 2));
                case "job":
                    order = At(x, 2).CompareTo(At(y, 2));
                    return order < 0 || (order == 0 && At(x, 3) < At(y, 3));
                case "paid": return At(x, 1) < At(y, 1);
                default: return false;                                                         // photo: the same line
            }
        }

        private static bool Time(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        /// <summary>A world without a readable time counts as known from the start, as in the mod.</summary>
        private static double At(string[] part, int i) => part.Length > i && Time(part[i], out var value) ? value : 0;

        private static string Rest(string[] part) => string.Join("|", part.Skip(2)).Trim();
    }
}
