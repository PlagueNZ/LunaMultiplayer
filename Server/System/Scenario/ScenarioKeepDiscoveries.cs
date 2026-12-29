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
        /// PiMP (Jacob, 28 Dec 2026): one player's game never erases what another found. A game gets the scenarios once,
        /// when it joins, and sends its whole copy back whenever something in it changed; the server kept the last one. So with two players
        /// a game that had not heard of a discovery wiped it, and a SCANsat map lost what the other had scanned.
        /// Changes <paramref name="incoming"/> to hold both. Returns what was kept, for the log, or null for nothing.
        /// The price: neither can be undone from inside a game (clearing a map, stopping a research plan).
        /// </summary>
        internal static string KeepDiscoveries(string scenarioModule, ConfigNode existing, ConfigNode incoming)
        {
            if (existing == null || incoming == null) return null;
            List<string> kept;
            switch (scenarioModule)
            {
                case "ResearchBodies": kept = KeepBodies(existing, incoming, "RBGameSettings", "BODY", "body", KeepResearch); break;
                case "SCANcontroller": kept = KeepBodies(existing, incoming, "Progress", "Body", "Name", KeepMap); break;
                case "PiMPObservatoryScenario": kept = KeepObservatory(existing, incoming); break;
                default: return null;
            }
            return kept.Count == 0 ? null : string.Join(", ", kept);
        }

        private static List<string> KeepBodies(ConfigNode existing, ConfigNode incoming, string parentName, string bodyName, string nameKey, Func<ConfigNode, ConfigNode, bool> keep)
        {
            var kept = new List<string>();
            // GetNode throws when a name is listed twice; GetNodes does not.
            var have = existing.GetNodes(parentName).Select(n => n.Value).FirstOrDefault();
            if (have == null) return kept;
            var sent = incoming.GetNodes(parentName).Select(n => n.Value).FirstOrDefault();
            if (sent == null)
            {
                sent = new ConfigNode(parentName, incoming);
                incoming.AddNode(sent);
            }

            var sentBodies = new Dictionary<string, ConfigNode>();
            foreach (var body in sent.GetNodes(bodyName).Select(n => n.Value))
                if (Text(body, nameKey) is string name) sentBodies[name] = body;

            foreach (var body in have.GetNodes(bodyName).Select(n => n.Value).ToList())
            {
                if (!(Text(body, nameKey) is string name)) continue;
                if (!sentBodies.TryGetValue(name, out var sentBody))
                {
                    // SCANsat lists a body only once it has been looked at, so a game may not have it at all.
                    sent.AddNode(body);   // the server's copy of the scenario is dropped after this
                    kept.Add(name);
                }
                else if (keep(body, sentBody))
                    kept.Add(name);
            }
            return kept;
        }

        private static bool KeepResearch(ConfigNode have, ConfigNode sent)
        {
            var kept = false;
            if (IsTrue(have, "isResearched") && !IsTrue(sent, "isResearched"))
            {
                SetText(sent, "isResearched", "True");
                kept = true;
            }
            if (Number(have, "researchState") > Number(sent, "researchState"))
            {
                SetText(sent, "researchState", Text(have, "researchState"));
                kept = true;
            }
            return kept;
        }

        private static bool KeepMap(ConfigNode have, ConfigNode sent)
        {
            var haveMap = Text(have, "Map");
            var sentMap = Text(sent, "Map");
            if (ScanMap.TryJoin(haveMap, sentMap, out var joined, out var added))
            {
                if (added) SetText(sent, "Map", joined);
                return added;
            }
            // One of them cannot be read. A readable map is never given up for one that is not.
            if (!ScanMap.TryDecode(haveMap, out _)) return false;
            SetText(sent, "Map", haveMap);
            return true;
        }

        private static string Text(ConfigNode node, string key) => node.GetValues(key).Select(v => v.Value).FirstOrDefault();

        private static bool IsTrue(ConfigNode node, string key) => bool.TryParse(Text(node, key), out var value) && value;

        private static double Number(ConfigNode node, string key) =>
            double.TryParse(Text(node, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;

        private static void SetText(ConfigNode node, string key, string value)
        {
            if (node.GetValues(key).Any()) node.UpdateValue(key, value);
            else node.CreateValue(new CfgNodeValue<string, string>(key, value));
        }
    }
}
