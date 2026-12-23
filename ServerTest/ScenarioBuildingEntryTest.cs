using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System;
using Server.System.Scenario;
using System;
using System.Linq;
using System.Threading;

namespace ServerTest
{
    /// <summary>
    /// PiMP (23 Dec 2026): a Space Center building that a mod adds (ResearchBodies' Observatory) is not in the server's
    /// default scenarios, and its upgrades and collapses were dropped without a word. See ScenarioBuildingEntry.
    /// </summary>
    [TestClass]
    public class ScenarioBuildingEntryTest
    {
        private const string Observatory = "SpaceCenter/Observatory";

        private static ConfigNode Levels() => new ConfigNode(
            "name = ScenarioUpgradeableFacilities\nscene = 5, 6, 7, 8\n" +
            "SpaceCenter/LaunchPad\n{\n\tlvl = 0.5\n}\nSpaceCenter/Runway\n{\n\tlvl = 0\n}\n") { Name = "ScenarioUpgradeableFacilities" };

        private static ConfigNode Destructibles() => new ConfigNode(
            "name = ScenarioDestructibles\nscene = 5, 7, 6, 8\n" +
            "SpaceCenter/Administration/Facility/mainBuilding\n{\n\tintact = True\n}\n") { Name = "ScenarioDestructibles" };

        private static string Value(ConfigNode scenario, string id, string key) => scenario.GetNode(id)?.Value.GetValue(key)?.Value;

        // As the server does it: ToString to the file, and the text back into a ConfigNode at the next start.
        private static ConfigNode SaveAndLoad(ConfigNode scenario) => new ConfigNode(scenario.ToString()) { Name = scenario.Name };

        [TestMethod]
        public void UnlistedBuildingIsCreatedAndTheRestIsUntouched()
        {
            var scenario = Levels();
            Assert.AreEqual(ScenarioBuildingEntry.Result.Created, ScenarioBuildingEntry.Set(scenario, Observatory, "lvl", "1"));

            Assert.AreEqual("1", Value(scenario, Observatory, "lvl"));
            Assert.AreEqual("0.5", Value(scenario, "SpaceCenter/LaunchPad", "lvl"));
            Assert.AreEqual("0", Value(scenario, "SpaceCenter/Runway", "lvl"));
            Assert.AreEqual(3, scenario.GetAllNodes().Count);
            Assert.AreEqual("5, 6, 7, 8", scenario.GetValue("scene").Value);
        }

        [TestMethod]
        public void ListedBuildingIsUpdatedNotDuplicated()
        {
            var scenario = Levels();
            Assert.AreEqual(ScenarioBuildingEntry.Result.Updated, ScenarioBuildingEntry.Set(scenario, "SpaceCenter/LaunchPad", "lvl", "1"));
            ScenarioBuildingEntry.Set(scenario, Observatory, "lvl", "0.5");
            Assert.AreEqual(ScenarioBuildingEntry.Result.Updated, ScenarioBuildingEntry.Set(scenario, Observatory, "lvl", "1"));

            Assert.AreEqual("1", Value(scenario, "SpaceCenter/LaunchPad", "lvl"));
            Assert.AreEqual("1", Value(scenario, Observatory, "lvl"));
            Assert.AreEqual(3, scenario.GetAllNodes().Count);
        }

        [TestMethod]
        public void SurvivesSaveAndLoad()
        {
            var scenario = Levels();
            ScenarioBuildingEntry.Set(scenario, Observatory, "lvl", "1");

            var loaded = SaveAndLoad(SaveAndLoad(scenario));
            Assert.AreEqual("1", Value(loaded, Observatory, "lvl"));
            Assert.AreEqual("0.5", Value(loaded, "SpaceCenter/LaunchPad", "lvl"));
            Assert.AreEqual(3, loaded.GetAllNodes().Count);
            Assert.AreEqual("ScenarioUpgradeableFacilities", loaded.GetValue("name").Value);
        }

        [TestMethod]
        public void DestroyedModBuildingIsSavedAndRepaired()
        {
            const string dome = "SpaceCenter/Observatory/Facility/dome";
            var scenario = Destructibles();
            Assert.AreEqual(ScenarioBuildingEntry.Result.Created, ScenarioBuildingEntry.Set(scenario, dome, "intact", "False"));
            scenario = SaveAndLoad(scenario);
            Assert.AreEqual("False", Value(scenario, dome, "intact"));

            Assert.AreEqual(ScenarioBuildingEntry.Result.Updated, ScenarioBuildingEntry.Set(scenario, dome, "intact", "True"));
            Assert.AreEqual("True", Value(scenario, dome, "intact"));
            Assert.AreEqual("True", Value(scenario, "SpaceCenter/Administration/Facility/mainBuilding", "intact"));
            Assert.AreEqual(2, scenario.GetAllNodes().Count);
        }

        [TestMethod]
        public void EveryCopyOfABuildingListedTwiceIsUpdated()
        {
            var scenario = new ConfigNode("name = X\nSpaceCenter/Observatory\n{\n\tlvl = 0\n}\nSpaceCenter/Observatory\n{\n}\n");
            Assert.AreEqual(ScenarioBuildingEntry.Result.Updated, ScenarioBuildingEntry.Set(scenario, Observatory, "lvl", "1"));
            Assert.IsTrue(scenario.GetNodes(Observatory).All(n => n.Value.GetValue("lvl").Value == "1"));
            Assert.AreEqual(2, scenario.GetAllNodes().Count);
        }

        [TestMethod]
        public void UnusableNamesAreRefused()
        {
            foreach (var id in new[] { null, "", "  ", " SpaceCenter/A", "SpaceCenter/A\nlvl = 1", "A\n{\n}", "A{", "}", "a = b", "A//B", new string('a', 257) })
            {
                var scenario = Levels();
                Assert.AreEqual(ScenarioBuildingEntry.Result.Refused, ScenarioBuildingEntry.Set(scenario, id, "lvl", "1"), id ?? "null");
                Assert.AreEqual(2, scenario.GetAllNodes().Count);
            }
            Assert.IsTrue(ScenarioBuildingEntry.IsValidId("SpaceCenter/Some Mod's Building (2)"));
        }

        [TestMethod]
        public void TheServersOwnWritersSaveAModBuilding()
        {
            try
            {
                ScenarioStoreSystem.CurrentScenarios["ScenarioUpgradeableFacilities"] = Levels();
                ScenarioStoreSystem.CurrentScenarios["ScenarioDestructibles"] = Destructibles();

                ScenarioDataUpdater.WriteFacilityLevelDataToFile(Observatory, 0.5f);
                ScenarioDataUpdater.WriteRepairedDestroyedDataToFile(Observatory, false);

                Assert.IsTrue(Eventually(() => Value(ScenarioStoreSystem.CurrentScenarios["ScenarioUpgradeableFacilities"], Observatory, "lvl") == "0.5"));
                Assert.IsTrue(Eventually(() => Value(ScenarioStoreSystem.CurrentScenarios["ScenarioDestructibles"], Observatory, "intact") == "False"));
            }
            finally
            {
                ScenarioStoreSystem.CurrentScenarios.TryRemove("ScenarioUpgradeableFacilities", out _);
                ScenarioStoreSystem.CurrentScenarios.TryRemove("ScenarioDestructibles", out _);
            }
        }

        private static bool Eventually(Func<bool> condition) => SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(10));
    }
}
