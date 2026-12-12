using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System.Scenario;
using System.Linq;

namespace ServerTest
{
    /// <summary>
    /// PiMP (12 Dec 2026): a game's whole ContractSystem scenario must not erase the server's finished contracts
    /// (lmp-hardcore lost four archived contracts this way). See ScenarioDataUpdater.KeepFinishedContracts.
    /// </summary>
    [TestClass]
    public class ScenarioContractsKeepFinishedTest
    {
        private static string Contract(string node, string guid, string type, string state) =>
            $"\t{node}\n\t{{\n\t\tguid = {guid}\n\t\ttype = {type}\n\t\tstate = {state}\n\t\tPARAM\n\t\t{{\n\t\t\tname = X\n\t\t\tstate = Incomplete\n\t\t}}\n\t}}\n";

        private static ConfigNode Scenario(params string[] contracts) =>
            new ConfigNode("name = ContractSystem\nupdate = 1\nWEIGHTS\n{\n\tKerbin = 30\n}\nCONTRACTS\n{\n" + string.Concat(contracts) + "}\n") { Name = "ContractSystem" };

        private static (string Name, string Guid, string State)[] Contracts(ConfigNode scenario) =>
            scenario.GetNode("CONTRACTS").Value.GetAllNodes()
                .Select(n => (n.Name, n.GetValue("guid").Value, n.GetValue("state").Value)).ToArray();

        [TestMethod]
        public void KeepsFinishedContractsTheGameLacks()
        {
            var server = Scenario(
                Contract("CONTRACT", "aaaa", "SurveyContract", "Offered"),
                Contract("CONTRACT_FINISHED", "f1", "ExplorationContract", "Completed"),
                Contract("CONTRACT_FINISHED", "f2", "PartTest", "Failed"),
                Contract("CONTRACT_FINISHED", "f3", "PartTest", "Completed"));
            // The game's view after a join that dropped the archive, then one contract completed.
            var game = Scenario(
                Contract("CONTRACT", "aaaa", "SurveyContract", "Offered"),
                Contract("CONTRACT", "bbbb", "PartTest", "Offered"),
                Contract("CONTRACT_FINISHED", "f4", "PartTest", "Completed"));

            Assert.AreEqual(3, ScenarioDataUpdater.KeepFinishedContracts(server, game));

            var result = Contracts(game);
            CollectionAssert.AreEquivalent(new[] { "aaaa", "bbbb", "f1", "f2", "f3", "f4" }, result.Select(c => c.Guid).ToArray());
            Assert.IsTrue(result.Where(c => c.Guid.StartsWith("f")).All(c => c.Name == "CONTRACT_FINISHED"));
            Assert.AreEqual("Failed", result.Single(c => c.Guid == "f2").State);
            Assert.IsNotNull(game.GetNode("WEIGHTS"), "the rest of the scenario is untouched");
        }

        [TestMethod]
        public void FinishedWinsOverAStaleActiveCopy()
        {
            var server = Scenario(Contract("CONTRACT_FINISHED", "f1", "PartTest", "Completed"));
            var game = Scenario(Contract("CONTRACT", "f1", "PartTest", "Active"));

            Assert.AreEqual(1, ScenarioDataUpdater.KeepFinishedContracts(server, game));

            var only = Contracts(game).Single();
            Assert.AreEqual(("CONTRACT_FINISHED", "f1", "Completed"), only);
        }

        [TestMethod]
        public void NothingToKeepLeavesTheGameScenarioAlone()
        {
            var server = Scenario(Contract("CONTRACT", "aaaa", "SurveyContract", "Offered"));
            var game = Scenario(Contract("CONTRACT", "aaaa", "SurveyContract", "Active"),
                                Contract("CONTRACT_FINISHED", "f1", "PartTest", "Completed"));
            var before = game.ToString();

            Assert.AreEqual(0, ScenarioDataUpdater.KeepFinishedContracts(server, game));
            Assert.AreEqual(before, game.ToString());
        }

        [TestMethod]
        public void TheGameKeepsItsOwnFinishedCopy()
        {
            var server = Scenario(Contract("CONTRACT_FINISHED", "f1", "PartTest", "Completed"));
            var game = Scenario(Contract("CONTRACT_FINISHED", "f1", "PartTest", "Completed"));

            Assert.AreEqual(0, ScenarioDataUpdater.KeepFinishedContracts(server, game));
            Assert.AreEqual(1, Contracts(game).Length);
        }
    }
}
