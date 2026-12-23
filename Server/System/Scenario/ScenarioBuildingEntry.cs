using LunaConfigNode.CfgNode;
using System.Linq;

namespace Server.System.Scenario
{
    /// <summary>
    /// PiMP (0.31.0-pimp.30, 23 Dec 2026): writes one Space Center building's value into ScenarioUpgradeableFacilities
    /// ("lvl") or ScenarioDestructibles ("intact"). Upstream updated listed buildings only, and a fresh universe lists
    /// only KSP's own. GetNode returns null for any other, so ".Value" threw inside a Task nobody watched, and the change
    /// of a building that a mod adds (ResearchBodies' Observatory) was never saved, without a line in the log.
    /// </summary>
    public static class ScenarioBuildingEntry
    {
        public enum Result { Updated, Created, Refused }

        /// <summary>Sets the value; a building that is not listed gets its own entry. The other entries are not touched.</summary>
        public static Result Set(ConfigNode scenario, string buildingId, string key, string value)
        {
            if (!IsValidId(buildingId)) return Result.Refused;

            // GetNode throws when a name is listed twice (a hand-edited file); GetNodes gives every copy.
            var listed = scenario.GetNodes(buildingId).Select(n => n.Value).ToList();
            foreach (var node in listed)
            {
                if (node.GetValues(key).Any())
                    node.UpdateValue(key, value);
                else
                    node.CreateValue(new CfgNodeValue<string, string>(key, value));
            }
            if (listed.Count > 0) return Result.Updated;

            var created = new ConfigNode(buildingId, scenario);
            created.CreateValue(new CfgNodeValue<string, string>(key, value));
            scenario.AddNode(created);
            return Result.Created;
        }

        /// <summary>
        /// The id comes from a game and becomes a line of its own in the universe file, so anything that would not
        /// read back as the same single name is refused.
        /// </summary>
        public static bool IsValidId(string buildingId) =>
            !string.IsNullOrWhiteSpace(buildingId)
            && buildingId.Length <= 256
            && buildingId == buildingId.Trim()
            && !buildingId.Any(c => char.IsControl(c) || c == '{' || c == '}' || c == '=')
            && !buildingId.Contains("//");
    }
}
