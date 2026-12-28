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
    /// PiMP (28 Dec 2026): with two players on, the game that had not heard of a discovery or a scan wiped it on the
    /// server. See ScenarioDataUpdater.KeepDiscoveries and ScanMap.
    /// </summary>
    [TestClass]
    public class ScenarioKeepDiscoveriesTest
    {
        #region ResearchBodies

        private static string Body(string name, bool found, int state) =>
            $"\tBODY\n\t{{\n\t\tbody = {name}\n\t\tisResearched = {found}\n\t\tresearchState = {state}\n\t\tignore = False\n\t}}\n";

        private static ConfigNode Research(string checkedAt, params string[] bodies) =>
            Node("ResearchBodies", $"name = ResearchBodies\nscene = 5, 6, 7, 8\nlastTimeCheckedSOIs = {checkedAt}\nRBGameSettings\n{{\n{string.Concat(bodies)}}}\n");

        private static ConfigNode Node(string name, string text) => new ConfigNode(text) { Name = name };

        private static ConfigNode SaveAndLoad(ConfigNode scenario) => Node(scenario.Name, scenario.ToString());

        private static (string, string, string)[] Found(ConfigNode scenario) =>
            scenario.GetNode("RBGameSettings").Value.GetNodes("BODY").Select(n => n.Value)
                .Select(b => (b.GetValue("body").Value, b.GetValue("isResearched").Value, b.GetValue("researchState").Value)).ToArray();

        [TestMethod]
        public void AStaleGameDoesNotLoseMars()
        {
            var server = Research("100", Body("Earth", true, 100), Body("Mars", true, 40), Body("Venus", false, 0));
            var game = Research("200", Body("Earth", true, 100), Body("Mars", false, 0), Body("Venus", true, 10));

            Assert.AreEqual("Mars", ScenarioDataUpdater.KeepDiscoveries("ResearchBodies", server, game));

            var loaded = SaveAndLoad(game);
            CollectionAssert.AreEqual(new[] { ("Earth", "True", "100"), ("Mars", "True", "40"), ("Venus", "True", "10") }, Found(loaded));
            Assert.AreEqual("200", loaded.GetValue("lastTimeCheckedSOIs").Value, "the rest comes from the game");
        }

        [TestMethod]
        public void ProgressGoesOnAndAnUnlistedBodyStays()
        {
            var server = Research("100", Body("Mars", true, 40), Body("Pluto", true, 100));
            var game = Research("200", Body("Mars", true, 70));

            Assert.AreEqual("Pluto", ScenarioDataUpdater.KeepDiscoveries("ResearchBodies", server, game));
            CollectionAssert.AreEqual(new[] { ("Mars", "True", "70"), ("Pluto", "True", "100") }, Found(SaveAndLoad(game)));
        }

        [TestMethod]
        public void NothingKeptWhenTheGameHasItAll()
        {
            var game = Research("200", Body("Mars", true, 70));
            Assert.IsNull(ScenarioDataUpdater.KeepDiscoveries("ResearchBodies", Research("100", Body("Mars", true, 70)), game));
            Assert.IsNull(ScenarioDataUpdater.KeepDiscoveries("ResearchBodies", null, game));
            Assert.IsNull(ScenarioDataUpdater.KeepDiscoveries("Kerbalism", Research("100", Body("Pluto", true, 70)), game));
        }

        [TestMethod]
        public void AGameWithoutTheListGetsTheServers()
        {
            var game = Node("ResearchBodies", "name = ResearchBodies\nscene = 5, 6, 7, 8\n");
            Assert.AreEqual("Mars", ScenarioDataUpdater.KeepDiscoveries("ResearchBodies", Research("100", Body("Mars", true, 40)), game));
            CollectionAssert.AreEqual(new[] { ("Mars", "True", "40") }, Found(SaveAndLoad(game)));
        }

        #endregion

        #region SCANsat

        // The 27 bytes in front of a map in PiMP Test's universe.
        private static readonly byte[] Header = Convert.FromHexString("0001000000ffffffff01000000000000000f0100000040fa010002");

        // A map as SCANsat stores it; cell(i) gives the flags of cell i.
        private static string Map(Func<int, int> cell)
        {
            var raw = new byte[129628];
            Header.CopyTo(raw, 0);
            for (var i = 0; i < 64800; i++) BitConverter.GetBytes((short)cell(i)).CopyTo(raw, 27 + i * 2);
            raw[129627] = 11;
            return ScanMap.Encode(raw);
        }

        private static int Cell(string map, int i)
        {
            Assert.IsTrue(ScanMap.TryDecode(map, out var raw));
            return BitConverter.ToInt16(raw, 27 + i * 2);
        }

        private static ConfigNode Scans(string color, params (string Body, string Map)[] maps) =>
            Node("SCANcontroller", $"name = SCANcontroller\nbigMapColor = {color}\nScanners\n{{\n}}\nProgress\n{{\n" + string.Concat(maps.Select(m =>
                $"\tBody\n\t{{\n\t\tName = {m.Body}\n\t\tDisabled = False\n\t\tMap = {m.Map}\n\t}}\n")) + "}\n");

        private static string MapOf(ConfigNode scenario, string body) =>
            scenario.GetNode("Progress").Value.GetNodes("Body").Select(n => n.Value).Single(b => b.GetValue("Name").Value == body).GetValue("Map").Value;

        [TestMethod]
        public void TwoHalvesMakeOneMap()
        {
            var server = Scans("True", ("Mars", Map(i => i < 40000 ? 1 : 0)), ("Moon", Map(i => 8)));
            var game = Scans("False", ("Mars", Map(i => i > 30000 ? 2 : 0)));

            Assert.AreEqual("Mars, Moon", ScenarioDataUpdater.KeepDiscoveries("SCANcontroller", server, game));

            var loaded = SaveAndLoad(game);
            var mars = MapOf(loaded, "Mars");
            Assert.AreEqual(1, Cell(mars, 0));
            Assert.AreEqual(3, Cell(mars, 35000));
            Assert.AreEqual(2, Cell(mars, 64799));
            Assert.AreEqual(8, Cell(MapOf(loaded, "Moon"), 5));
            Assert.AreEqual("False", loaded.GetValue("bigMapColor").Value, "the rest comes from the game");
        }

        [TestMethod]
        public void MapsAreNotRewrittenForNothing()
        {
            string little = Map(i => i == 7 ? 4 : 0), much = Map(i => i % 5 == 2 ? 4 : 0);
            Assert.IsTrue(ScanMap.TryJoin(little, much, out var joined, out var added));
            Assert.IsFalse(added);
            Assert.AreSame(much, joined);
            Assert.IsTrue(ScanMap.TryJoin(much, little, out joined, out added));
            Assert.IsTrue(added);
            Assert.AreSame(much, joined);
        }

        [TestMethod]
        public void EveryKindOfMapSurvivesCompression()
        {
            var random = new Random(28);
            var noise = Enumerable.Range(0, 64800).Select(_ => random.Next(short.MinValue, short.MaxValue + 1)).ToArray();
            foreach (var cell in new Func<int, int>[] { i => 0, i => -1, i => i / 180 % 7, i => noise[i], i => i % 4099 == 0 ? 512 : 3, i => noise[i % 4000] & 3 })
            {
                var map = Map(cell);
                for (var i = 0; i < 64800; i += 13) Assert.AreEqual((int)(short)cell(i), Cell(map, i));
            }
        }

        [TestMethod]
        public void ABrokenMapNeverReplacesAGoodOne()
        {
            var good = Map(i => i & 7);
            foreach (var broken in new[] { "nonsense", "AAAA", good.Substring(0, good.Length / 8 * 4), "4AAA", "" })
            {
                Assert.IsFalse(ScanMap.TryDecode(broken, out _), broken.Length.ToString());
                var game = Scans("True", ("Mars", broken));
                Assert.AreEqual("Mars", ScenarioDataUpdater.KeepDiscoveries("SCANcontroller", Scans("True", ("Mars", good)), game));
                Assert.AreEqual(good, MapOf(game, "Mars"));

                game = Scans("True", ("Mars", good));
                Assert.IsNull(ScenarioDataUpdater.KeepDiscoveries("SCANcontroller", Scans("True", ("Mars", broken)), game));
                Assert.AreEqual(good, MapOf(game, "Mars"));
            }
        }

        #endregion

        [TestMethod]
        public void TheServerStoresBoth()
        {
            ScenarioStoreSystem.CurrentScenarios["ResearchBodies"] = Research("100", Body("Mars", true, 40));
            try
            {
                // As a game sends it, with braces around it.
                ScenarioDataUpdater.RawConfigNodeInsertOrUpdate("ResearchBodies", "{\n" + Research("200", Body("Mars", false, 0)) + "\n}");
                SpinWait.SpinUntil(() => ScenarioStoreSystem.CurrentScenarios["ResearchBodies"].GetValue("lastTimeCheckedSOIs").Value == "200", 5000);
                var stored = ScenarioStoreSystem.CurrentScenarios["ResearchBodies"];
                Assert.AreEqual("200", stored.GetValue("lastTimeCheckedSOIs").Value);
                CollectionAssert.AreEqual(new[] { ("Mars", "True", "40") }, Found(stored));
            }
            finally
            {
                ScenarioStoreSystem.CurrentScenarios.TryRemove("ResearchBodies", out _);
            }
        }
    }
}
