using System.Globalization;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// PiMP (pimp.41): what a new universe starts with. Done when this returns, so it can be saved right after;
        /// WriteFundsDataToFile and its like do it on another thread. A game without a career has no such scenarios.
        /// </summary>
        internal static void SetStartingValues(float funds, float science, float reputation)
        {
            SetValue("Funding", "funds", funds);
            SetValue("ResearchAndDevelopment", "sci", science);
            SetValue("Reputation", "rep", reputation);
        }

        private static void SetValue(string scenarioName, string key, float value)
        {
            lock (Semaphore.GetOrAdd(scenarioName, new object()))
            {
                if (ScenarioStoreSystem.CurrentScenarios.TryGetValue(scenarioName, out var scenario))
                    scenario.UpdateValue(key, value.ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}
