using LmpCommon.Enums;
using LmpCommon.Message;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Data.Kerbal;
using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ServerTest
{
    // PiMP 0.31.0-pimp.41 (30 Dec 2026): a new universe waits until an admin has created it in the game.
    [TestClass]
    public class UniverseCreationTest
    {
        private const string Node = "PARAMETERS\n{\n\tpreset = Custom\n\tAnyMod\n\t{\n\t\tx = 1\n\t}\n}\n";

        private string _universe;
        private string _savedUniverse, _savedVessels, _savedPassword, _savedAutoYes, _savedScenarios;
        private bool _savedCreateInGame;
        private string _savedConfig;
        private GameMode _savedMode;
        private DateTime _savedStart;
        private Dictionary<int, Subspace> _savedSubspaces;
        private Dictionary<string, ConfigNode> _savedStore;

        private string Mark => Path.Combine(_universe, UniverseCreation.MarkName);
        private string StartFile => Path.Combine(_universe, "StartTime.txt");
        private string SettingsFile => Path.Combine(_universe, UniverseDifficulty.FileName);
        // KerbalsPath is fixed for the whole test run; the rest follows UniverseDirectory.
        private static string[] Kerbals => Directory.GetFiles(KerbalSystem.KerbalsPath).Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        [TestInitialize]
        public void SetUp()
        {
            _savedUniverse = ServerContext.UniverseDirectory;
            _savedVessels = VesselStoreSystem.VesselsPath;
            _savedScenarios = ScenarioSystem.ScenariosPath;
            _savedPassword = GeneralSettings.SettingsStore.AdminPassword;
            _savedCreateInGame = GeneralSettings.SettingsStore.CreateUniverseInGame;
            _savedConfig = ServerContext.ConfigDirectory;
            _savedMode = GeneralSettings.SettingsStore.GameMode;
            _savedAutoYes = WarpSettings.SettingsStore.ConsensusAutoYesPlayers;
            _savedStart = TimeContext.StartTime;
            _savedSubspaces = new Dictionary<int, Subspace>(WarpContext.Subspaces);
            _savedStore = new Dictionary<string, ConfigNode>(ScenarioStoreSystem.CurrentScenarios);

            _universe = Path.Combine(Path.GetTempPath(), "lmp-create-" + Guid.NewGuid());
            ServerContext.UniverseDirectory = _universe;
            ServerContext.ConfigDirectory = Path.Combine(_universe, "Config");
            VesselStoreSystem.VesselsPath = Path.Combine(_universe, "Vessels");
            ScenarioSystem.ScenariosPath = Path.Combine(_universe, "Scenarios");
            Directory.CreateDirectory(VesselStoreSystem.VesselsPath);
            Directory.CreateDirectory(ScenarioSystem.ScenariosPath);
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            foreach (var f in Directory.GetFiles(KerbalSystem.KerbalsPath)) File.Delete(f);
            KerbalSystem.GenerateDefaultKerbals();

            GeneralSettings.SettingsStore.CreateUniverseInGame = true;
            GeneralSettings.SettingsStore.AdminPassword = "pass";
            WarpSettings.SettingsStore.ConsensusAutoYesPlayers = "";
            WarpContext.Subspaces.Clear();
            WarpContext.Subspaces.TryAdd(0, new Subspace(0));
            ScenarioStoreSystem.CurrentScenarios.Clear();
            ScenarioStoreSystem.CurrentScenarios["Funding"] = new ConfigNode("name = Funding\nfunds = 25000\n") { Name = "Funding" };
            ScenarioStoreSystem.CurrentScenarios["ResearchAndDevelopment"] = new ConfigNode("name = ResearchAndDevelopment\nsci = 0\n") { Name = "ResearchAndDevelopment" };
            ScenarioStoreSystem.CurrentScenarios["Reputation"] = new ConfigNode("name = Reputation\nrep = 0\n") { Name = "Reputation" };
        }

        [TestCleanup]
        public void TearDown()
        {
            UniverseCreation.SetForTest(false);
            ServerContext.UniverseDirectory = _savedUniverse;
            VesselStoreSystem.VesselsPath = _savedVessels;
            ScenarioSystem.ScenariosPath = _savedScenarios;
            GeneralSettings.SettingsStore.AdminPassword = _savedPassword;
            GeneralSettings.SettingsStore.CreateUniverseInGame = _savedCreateInGame;
            GeneralSettings.SettingsStore.GameMode = _savedMode;
            ServerContext.ConfigDirectory = _savedConfig;
            WarpSettings.SettingsStore.ConsensusAutoYesPlayers = _savedAutoYes;
            TimeContext.StartTime = _savedStart;
            WarpContext.Subspaces.Clear();
            foreach (var s in _savedSubspaces) WarpContext.Subspaces.TryAdd(s.Key, s.Value);
            ScenarioStoreSystem.CurrentScenarios.Clear();
            foreach (var s in _savedStore) ScenarioStoreSystem.CurrentScenarios.TryAdd(s.Key, s.Value);
            foreach (var f in Directory.GetFiles(KerbalSystem.KerbalsPath)) File.Delete(f);
            Directory.Delete(_universe, true);
        }

        private static ClientStructure Player(string name) => new ClientStructure(null) { PlayerName = name, Authenticated = true };

        private static AdminUniverseCreateMsgData NewUniverse(params string[] kerbals)
        {
            var d = new ClientMessageFactory().CreateNewMessageData<AdminUniverseCreateMsgData>();
            d.GameParametersNode = Node;
            d.StartingFunds = 123456.5f;
            d.StartingScience = 7;
            d.StartingReputation = -2;
            d.Kerbals = kerbals.Select(n =>
            {
                var b = Encoding.UTF8.GetBytes($"name = {n}\n");
                return new KerbalInfo { KerbalName = n, KerbalData = b, NumBytes = b.Length };
            }).ToArray();
            d.KerbalsCount = kerbals.Length;
            return d;
        }

        [TestMethod]
        public void TestANewUniverseWaitsAlsoAfterARestart()
        {
            UniverseCreation.CheckAtStart();
            Assert.IsTrue(UniverseCreation.Waiting);
            Assert.IsTrue(File.Exists(Mark));

            TimeContext.StartTime = DateTime.UtcNow.AddHours(-5);
            Assert.AreEqual(0, WarpContext.UniverseTime, "the clock stands still, whenever the server was started");

            // Players join and leave, and the server stops: LMP saves then, which would start the universe.
            BackupSystem.RunBackup();
            Assert.IsFalse(File.Exists(StartFile));
            Assert.IsFalse(File.Exists(Path.Combine(_universe, "Subspace.txt")));

            UniverseCreation.CheckAtStart();
            Assert.IsTrue(UniverseCreation.Waiting);
        }

        [TestMethod]
        public void TestAnExistingUniverseNeverWaits()
        {
            foreach (var file in new[] { StartFile, SettingsFile, Path.Combine(VesselStoreSystem.VesselsPath, Guid.NewGuid() + ".txt") })
            {
                File.WriteAllText(file, "x");
                UniverseCreation.CheckAtStart();
                Assert.IsFalse(UniverseCreation.Waiting, file);
                Assert.IsFalse(File.Exists(Mark), file);
                Assert.IsTrue(File.Exists(file), "nothing of it is touched");
                File.Delete(file);
            }
        }

        [TestMethod]
        public void TestWithTheSettingOffOrWithoutAnAdminPasswordItStartsAsBefore()
        {
            GeneralSettings.SettingsStore.CreateUniverseInGame = false;
            UniverseCreation.CheckAtStart();
            Assert.IsFalse(UniverseCreation.Waiting);
            Assert.IsFalse(File.Exists(Mark));

            GeneralSettings.SettingsStore.CreateUniverseInGame = true;
            GeneralSettings.SettingsStore.AdminPassword = "";
            UniverseCreation.CheckAtStart();
            Assert.IsFalse(UniverseCreation.Waiting);
            Assert.IsFalse(File.Exists(Mark));
        }

        [TestMethod]
        public void TestSwitchingTheSettingOffStartsAWaitingUniverse()
        {
            UniverseCreation.CheckAtStart();
            GeneralSettings.SettingsStore.CreateUniverseInGame = false;
            UniverseCreation.CheckAtStart();
            Assert.IsFalse(UniverseCreation.Waiting);
            Assert.IsFalse(File.Exists(Mark));
        }

        [TestMethod]
        public void TestTheStatusPageSaysThatItWaitsAndForWhom()
        {
            var page = new Server.Web.Structures.CurrentState();
            StartWith(GameMode.Career);
            page.Refresh();
            Assert.IsTrue(page.UniverseWaiting);
            Assert.AreEqual("", page.UniverseCreator);
            var a = Player("A");
            UniverseCreation.Claim(a, true);
            page.Refresh();
            Assert.AreEqual("A", page.UniverseCreator);
            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse("Juliya Ivanova")));
            page.Refresh();
            Assert.IsFalse(page.UniverseWaiting);
            Assert.AreEqual("", page.UniverseCreator);
        }

        [TestMethod]
        public void TestOneCreatorAtATime()
        {
            UniverseCreation.CheckAtStart();
            ClientStructure a = Player("A"), b = Player("B");
            Assert.IsTrue(UniverseCreation.Claim(a, true));
            Assert.IsTrue(UniverseCreation.Claim(b, true));
            Assert.AreEqual("A", UniverseCreation.CreatorName, "the first keeps it");

            Assert.IsFalse(UniverseCreation.Create(b, NewUniverse("X Y")), "the second cannot create it");
            Assert.IsTrue(UniverseCreation.Waiting);
            Assert.IsFalse(File.Exists(SettingsFile));

            UniverseCreation.Claim(b, false);
            Assert.AreEqual("A", UniverseCreation.CreatorName, "nor cancel for the first");
            UniverseCreation.Claim(a, false);
            Assert.AreEqual("", UniverseCreation.CreatorName);

            UniverseCreation.Claim(b, true);
            UniverseCreation.Release(b, "left");
            Assert.AreEqual("", UniverseCreation.CreatorName, "a creator who leaves frees it");
            Assert.IsTrue(UniverseCreation.Waiting);
            Assert.IsTrue(File.Exists(Mark));
        }

        [TestMethod]
        public void TestMissionControlIsNeverAsked()
        {
            WarpSettings.SettingsStore.ConsensusAutoYesPlayers = "MissionControl";
            UniverseCreation.CheckAtStart();
            Assert.IsFalse(UniverseCreation.MayCreate(Player("missioncontrol")));
            Assert.IsFalse(UniverseCreation.Claim(Player("MissionControl"), true));
            Assert.AreEqual("", UniverseCreation.CreatorName);
            Assert.IsTrue(UniverseCreation.MayCreate(Player("A")));
        }

        [TestMethod]
        public void TestTheUniverseIsAsTheAdminMadeIt()
        {
            UniverseCreation.CheckAtStart();
            TimeContext.StartTime = DateTime.UtcNow.AddHours(-5);
            var a = Player("A");
            UniverseCreation.Claim(a, true);
            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse("Juliya Ivanova", "Lew Bukin")));

            Assert.IsFalse(UniverseCreation.Waiting);
            Assert.AreEqual("", UniverseCreation.CreatorName);
            Assert.IsFalse(File.Exists(Mark));
            Assert.AreEqual(Node, File.ReadAllText(SettingsFile));
            CollectionAssert.AreEqual(new[] { "Juliya Ivanova", "Lew Bukin" }, Kerbals, "the four default kerbals are gone");
            Assert.AreEqual("name = Lew Bukin\n", File.ReadAllText(Path.Combine(KerbalSystem.KerbalsPath, "Lew Bukin.txt")));

            // On disk, not only in memory: the server may stop right now.
            StringAssert.Contains(File.ReadAllText(Path.Combine(ScenarioSystem.ScenariosPath, "Funding.txt")), "funds = 123456.5");
            StringAssert.Contains(File.ReadAllText(Path.Combine(ScenarioSystem.ScenariosPath, "ResearchAndDevelopment.txt")), "sci = 7");
            StringAssert.Contains(File.ReadAllText(Path.Combine(ScenarioSystem.ScenariosPath, "Reputation.txt")), "rep = -2");

            var t = WarpContext.UniverseTime;
            Assert.IsTrue(t >= 0 && t < 10, $"it starts now, at 0 (t={t})");
            var start = TimeContext.StartTime;

            UniverseCreation.CheckAtStart();
            TimeSystem.Reset();
            Assert.IsFalse(UniverseCreation.Waiting, "and it exists after a restart");
            Assert.AreEqual(start, TimeContext.StartTime, "with the same start time to the tick");

            Assert.IsFalse(UniverseCreation.Create(a, NewUniverse()), "nobody can create it again");
        }

        // pimp.42: as MainServer does at a start.
        private static void StartWith(GameMode mode)
        {
            GeneralSettings.SettingsStore.GameMode = mode;
            foreach (var f in Directory.GetFiles(ScenarioSystem.ScenariosPath)) File.Delete(f);
            ScenarioStoreSystem.CurrentScenarios.Clear();
            UniverseCreation.CheckAtStart();
            ScenarioSystem.GenerateDefaultScenarios();
            ScenarioStoreSystem.LoadExistingScenarios(false);
        }

        private static string ConfigFile => Path.Combine(ServerContext.ConfigDirectory, "GeneralSettings.xml");
        private static string Scenario(string name) => Path.Combine(ScenarioSystem.ScenariosPath, name + ".txt");

        /// <summary>
        /// pimp.44: LMP's four starter contracts are gone. Contract Configurator could not read them and KSP took their
        /// penalty at each join. The games make the contracts, and the first one that comes in has a place to go.
        /// </summary>
        [TestMethod]
        public void TestANewCareerHasNoContractsOfItsOwn()
        {
            StartWith(GameMode.Career);
            var contracts = ScenarioStoreSystem.CurrentScenarios["ContractSystem"].GetNode("CONTRACTS");
            Assert.IsNotNull(contracts);
            Assert.AreEqual(0, contracts.Value.GetNodes("CONTRACT").Count);
            Assert.IsFalse(File.ReadAllText(Scenario("ContractSystem")).Contains("guid ="));
            Assert.IsNotNull(ScenarioStoreSystem.CurrentScenarios["ContractSystem"].GetNode("WEIGHTS"));

            // Also after the server wrote it and read it again.
            BackupSystem.SaveNow();
            ScenarioStoreSystem.CurrentScenarios.Clear();
            ScenarioStoreSystem.LoadExistingScenarios(false);
            Assert.IsNotNull(ScenarioStoreSystem.CurrentScenarios["ContractSystem"].GetNode("CONTRACTS"));
        }

        [TestMethod]
        public void TestTheAdminChoosesTheGameType()
        {
            var career = new[] { "Funding", "Reputation", "ContractSystem", "StrategySystem", "ScenarioUpgradeableFacilities", "ScenarioContractEvents" };
            foreach (var from in new[] { GameMode.Career, GameMode.Science, GameMode.Sandbox })
            foreach (var to in new[] { GameMode.Career, GameMode.Science, GameMode.Sandbox })
            {
                File.Delete(StartFile); File.Delete(SettingsFile);
                if (Directory.Exists(ServerContext.ConfigDirectory)) Directory.Delete(ServerContext.ConfigDirectory, true);
                StartWith(from);
                Assert.IsTrue(UniverseCreation.Waiting);
                var a = Player("A");
                UniverseCreation.Claim(a, true);
                var d = NewUniverse("Juliya Ivanova");
                d.GameMode = (int)to;
                Assert.IsTrue(UniverseCreation.Create(a, d), $"{from} to {to}");

                Assert.AreEqual(to, GeneralSettings.SettingsStore.GameMode);
                if (from != to) StringAssert.Contains(File.ReadAllText(ConfigFile), $"<GameMode>{to}</GameMode>", "also after a restart");
                foreach (var name in career)
                {
                    Assert.AreEqual(to == GameMode.Career, File.Exists(Scenario(name)), $"{from} to {to}: {name} on disk");
                    Assert.AreEqual(to == GameMode.Career, ScenarioStoreSystem.CurrentScenarios.ContainsKey(name), $"{from} to {to}: {name} in memory");
                }
                Assert.AreEqual(to != GameMode.Sandbox, File.Exists(Scenario("ResearchAndDevelopment")), $"{from} to {to}: science on disk");
                Assert.AreEqual(to != GameMode.Sandbox, ScenarioStoreSystem.CurrentScenarios.ContainsKey("ResearchAndDevelopment"), $"{from} to {to}: science in memory");
                Assert.IsTrue(File.Exists(Scenario("ProgressTracking")) && ScenarioStoreSystem.CurrentScenarios.ContainsKey("ProgressTracking"));
                if (to == GameMode.Career) StringAssert.Contains(File.ReadAllText(Scenario("Funding")), "funds = 123456.5");
                if (to != GameMode.Sandbox) StringAssert.Contains(File.ReadAllText(Scenario("ResearchAndDevelopment")), "sci = 7");
            }
        }

        [TestMethod]
        public void TestAGameTypeThatIsNotSentOrDoesNotExistChangesNothing()
        {
            StartWith(GameMode.Science);
            var a = Player("A");
            UniverseCreation.Claim(a, true);
            foreach (var bad in new[] { 3, 4, -2, int.MaxValue })
            {
                var d = NewUniverse("Juliya Ivanova");
                d.GameMode = bad;
                Assert.IsFalse(UniverseCreation.Create(a, d), $"type {bad}");
                Assert.IsTrue(UniverseCreation.Waiting);
            }
            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse("Juliya Ivanova")), "from a pimp.41 client");
            Assert.AreEqual(GameMode.Science, GeneralSettings.SettingsStore.GameMode);
            Assert.IsFalse(File.Exists(ConfigFile), "nothing to save");
        }

        [TestMethod]
        public void TestAGameTypeThatCannotBeSavedLeavesItWaiting()
        {
            StartWith(GameMode.Career);
            var a = Player("A");
            UniverseCreation.Claim(a, true);
            Directory.CreateDirectory(ConfigFile);   // a folder in its place
            var d = NewUniverse("Juliya Ivanova");
            d.GameMode = (int)GameMode.Sandbox;
            Assert.IsFalse(UniverseCreation.Create(a, d));
            Assert.IsTrue(UniverseCreation.Waiting);
            Assert.AreEqual(GameMode.Career, GeneralSettings.SettingsStore.GameMode);
            Assert.IsTrue(File.Exists(Scenario("Funding")));

            Directory.Delete(ConfigFile);
            Assert.IsTrue(UniverseCreation.Create(a, d));
            Assert.AreEqual(GameMode.Sandbox, GeneralSettings.SettingsStore.GameMode);
        }

        [TestMethod]
        public void TestNoCrewSentKeepsTheDefaultFour()
        {
            UniverseCreation.CheckAtStart();
            var a = Player("A");
            UniverseCreation.Claim(a, true);
            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse()));
            Assert.AreEqual(4, Kerbals.Length);
            CollectionAssert.Contains(Kerbals, "Jebediah Kerman");
        }

        [TestMethod]
        public void TestABadUniverseIsRefusedAndTheAdminMayTryAgain()
        {
            UniverseCreation.CheckAtStart();
            var a = Player("A");
            UniverseCreation.Claim(a, true);

            var bad = new List<AdminUniverseCreateMsgData>
            {
                NewUniverse("../../Config/GeneralSettings"), NewUniverse("a\\b"), NewUniverse(".."), NewUniverse(""),
                NewUniverse("Same Name", "same name"), NewUniverse(Enumerable.Range(0, UniverseCreation.MaxKerbals + 1).Select(i => "K" + i).ToArray()),
                NewUniverse(), NewUniverse(), NewUniverse()
            };
            bad[6].GameParametersNode = "not settings";
            bad[7].StartingFunds = float.NaN;
            bad[8].KerbalsCount = -1;
            foreach (var d in bad)
            {
                Assert.IsFalse(UniverseCreation.Create(a, d));
                Assert.IsTrue(UniverseCreation.Waiting);
                Assert.IsTrue(File.Exists(Mark));
                Assert.IsFalse(File.Exists(StartFile));
                Assert.IsFalse(File.Exists(SettingsFile));
                Assert.AreEqual(4, Kerbals.Length);
            }

            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse("Good Name")));
        }

        [TestMethod]
        public void TestAServerThatStopsWhileCreatingStillWaits()
        {
            // Everything was written but the mark is still there: the last moment before it counts as created.
            UniverseCreation.CheckAtStart();
            File.WriteAllText(SettingsFile, Node);
            File.WriteAllText(StartFile, "2026-12-30T01:02:03");
            File.WriteAllText(Path.Combine(_universe, "Subspace.txt"), "0:0");

            UniverseCreation.CheckAtStart();
            Assert.IsTrue(UniverseCreation.Waiting);
            Assert.IsFalse(File.Exists(StartFile), "it would start in the past");
            Assert.IsTrue(File.Exists(SettingsFile), "the settings are kept, to begin from");

            var a = Player("A");
            UniverseCreation.Claim(a, true);
            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse("Juliya Ivanova")));
            Assert.IsTrue(WarpContext.UniverseTime < 10);
        }

        [TestMethod]
        public void TestASaveThatFailsLeavesItWaiting()
        {
            UniverseCreation.CheckAtStart();
            var a = Player("A");
            UniverseCreation.Claim(a, true);
            Directory.CreateDirectory(StartFile);   // a folder in its place: the file cannot be written
            Assert.IsFalse(UniverseCreation.Create(a, NewUniverse("Juliya Ivanova")));
            Assert.IsTrue(UniverseCreation.Waiting);
            Assert.IsTrue(File.Exists(Mark));
            Assert.AreEqual("A", UniverseCreation.CreatorName);
            Assert.AreEqual(0, WarpContext.UniverseTime);

            Directory.Delete(StartFile);
            Assert.IsTrue(UniverseCreation.Create(a, NewUniverse("Juliya Ivanova")));
            Assert.AreEqual(1, Kerbals.Length);
        }

        [TestMethod]
        public void TestOnlyAGameThatCanWaitIsAnswered()
        {
            var answered = Enum.GetValues(typeof(ClientMessageType)).Cast<ClientMessageType>().Where(UniverseCreation.Answers).ToArray();
            CollectionAssert.AreEquivalent(new[] { ClientMessageType.Handshake, ClientMessageType.Settings, ClientMessageType.Admin, ClientMessageType.Mod }, answered);
        }
    }
}
