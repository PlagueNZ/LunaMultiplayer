using Server.Log;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a facility destroy/repair message so update the scenario file accordingly
        /// </summary>
        public static void WriteRepairedDestroyedDataToFile(string facilityId, bool intact)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    lock (Semaphore.GetOrAdd("ScenarioDestructibles", new object()))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ScenarioDestructibles", out var scenario)) return;

                        // PiMP (pimp.30): a building that a mod adds gets its own entry (ScenarioBuildingEntry.cs).
                        var result = ScenarioBuildingEntry.Set(scenario, facilityId, "intact", intact.ToString(CultureInfo.InvariantCulture));
                        if (result == ScenarioBuildingEntry.Result.Created)
                            LunaLog.Normal($"[PiMP] ScenarioDestructibles: added building {facilityId}, intact = {intact}");
                        else if (result == ScenarioBuildingEntry.Result.Refused)
                            LunaLog.Warning("[PiMP] ScenarioDestructibles: a game sent a building without a usable name; not saved");
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating ScenarioDestructibles for {facilityId}: {e}");
                }
            });
        }
    }
}
