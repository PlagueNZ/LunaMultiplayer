using System.Collections.Generic;
using UnityEngine;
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
    /// pimp.31: LMP loads scenarios at the main menu, where the Space Center's objects can be inactive, and
    /// GetComponentInParent (what KSP uses, later, in the scene) skips inactive ones. pimp.30 therefore added nothing
    /// (Jacob's KSP.log, 23 Dec 17:34). GetComponent does not skip them, so FindBuilding walks up with that.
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
            var found = 0;
            foreach (var facility in facilities)
            {
                // A launch site or a mod's facility may have no transform, or no building that can be upgraded.
                if (facility == null || facility.facilityTransform == null) continue;
                var building = FindBuilding(facility.facilityTransform);
                if (building == null) continue;
                found++;

                // KSP looks the building up by its id field, which it compiles from the same path when empty.
                var path = HierarchyUtil.CompileID(building.transform, "SpaceCenter");
                var id = string.IsNullOrEmpty(building.id) ? path : building.id;
                if (string.IsNullOrEmpty(id) || scenario.HasNode(id) || scenario.HasNode(path)) continue;

                scenario.AddNode(id).AddValue("lvl", 0);
                added.Add(id);
            }

            // Always logged: silence hid that pimp.30 found no building at all.
            var summary = $"[LMP]: [PiMP] Space Center buildings: {found} found of {facilities.Length} facilities, {added.Count} not listed by the server";
            if (found == 0)
                LunaLog.LogWarning($"{summary}. Buildings that mods add may start fully upgraded.");
            else
                LunaLog.Log(added.Count == 0 ? summary : $"{summary}, set to their lowest level: {string.Join(", ", added.ToArray())}");
        }

        private static UpgradeableObject FindBuilding(Transform transform)
        {
            for (; transform != null; transform = transform.parent)
            {
                var building = transform.GetComponent<UpgradeableObject>();
                if (building != null) return building;
            }
            return null;
        }
    }
}
