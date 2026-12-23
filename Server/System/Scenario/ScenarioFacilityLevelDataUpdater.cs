using Server.Log;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a facility upgrade message so update the scenario file accordingly
        /// </summary>
        public static void WriteFacilityLevelDataToFile(string facilityId, float level)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    lock (Semaphore.GetOrAdd("ScenarioUpgradeableFacilities", new object()))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ScenarioUpgradeableFacilities", out var scenario)) return;

                        // PiMP (pimp.30): a building that a mod adds gets its own entry (ScenarioBuildingEntry.cs).
                        var result = ScenarioBuildingEntry.Set(scenario, facilityId, "lvl", level.ToString(CultureInfo.InvariantCulture));
                        if (result == ScenarioBuildingEntry.Result.Created)
                            LunaLog.Normal($"[PiMP] ScenarioUpgradeableFacilities: added building {facilityId}, lvl = {level}");
                        else if (result == ScenarioBuildingEntry.Result.Refused)
                            LunaLog.Warning("[PiMP] ScenarioUpgradeableFacilities: a game sent a building without a usable name; not saved");
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating ScenarioUpgradeableFacilities for {facilityId}: {e}");
                }
            });
        }
    }
}
