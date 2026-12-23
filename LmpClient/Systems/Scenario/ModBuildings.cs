using System.Collections.Generic;
using Upgradeables;

namespace LmpClient.Systems.Scenario
{
    /// <summary>
    /// PiMP (0.31.0-pimp.30, 23 Dec 2026). The server's ScenarioUpgradeableFacilities lists only KSP's own buildings
    /// until one is upgraded. KSP puts a building that is missing from the list at its highest level
    /// (UpgradeableFacility: RegisterUpgradeable returns false, then Reset sets MaxLevel), and it fills in level 0
    /// itself only when the list is empty. So in a fresh career universe, a building that a mod adds
    /// (ResearchBodies' Observatory) was fully upgraded for free. Here every building this game has that the server
    /// does not list starts at level 0, found the way KSP does it (ScenarioUpgradeableFacilities.getInitialState).
    /// Listed buildings are never changed, and nothing is sent: the server adds a building at its first upgrade.
    /// </summary>
    public static class ModBuildings
    {
        public static void AddMissing(ConfigNode scenario)
        {
            var facilities = PSystemSetup.Instance == null ? null : PSystemSetup.Instance.SpaceCenterFacilities;
            if (facilities == null)
            {
                LunaLog.LogWarning("[LMP]: [PiMP] KSP has no list of Space Center buildings yet; none added to ScenarioUpgradeableFacilities");
                return;
            }

            var added = new List<string>();
            foreach (var facility in facilities)
            {
                // A launch site or a mod's facility may have no transform, or no building that can be upgraded.
                if (facility == null || facility.facilityTransform == null) continue;
                var building = facility.facilityTransform.GetComponentInParent<UpgradeableObject>();
                if (building == null) continue;

                // KSP looks the building up by its id field, which it compiles from the same path when empty.
                var path = HierarchyUtil.CompileID(building.transform, "SpaceCenter");
                var id = string.IsNullOrEmpty(building.id) ? path : building.id;
                if (string.IsNullOrEmpty(id) || scenario.HasNode(id) || scenario.HasNode(path)) continue;

                scenario.AddNode(id).AddValue("lvl", 0);
                added.Add(id);
            }

            if (added.Count > 0)
                LunaLog.Log($"[LMP]: [PiMP] {added.Count} building(s) the server does not list start at their lowest level: {string.Join(", ", added.ToArray())}");
        }
    }
}
