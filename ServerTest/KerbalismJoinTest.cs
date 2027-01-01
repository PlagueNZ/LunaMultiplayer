using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System.Scenario;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ServerTest
{
    /// <summary>
    /// PiMP (28 Dec 2026): with two games on, the last Kerbalism scenario sent overwrote the other's. See KerbalismJoin.
    /// </summary>
    [TestClass]
    public class KerbalismJoinTest
    {
        private const string Probe = "11111111-1111-1111-1111-111111111111", Station = "22222222-2222-2222-2222-222222222222";
        private static readonly DateTime Start = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);

        private readonly Dictionary<string, string> _locks = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _aboard = new Dictionary<string, string>();
        private readonly HashSet<string> _online = new HashSet<string> { "Jacob", "Terrence" };
        private readonly HashSet<string> _craft = new HashSet<string> { Probe, Station };
        private KerbalismJoin _join;
        private ConfigNode _server;
        private DateTime _now = Start;

        [TestInitialize]
        public void Setup()
        {
            _join = new KerbalismJoin
            {
                LockOwner = id => _locks.TryGetValue(id, out var player) ? player : null,
                Online = _online.Contains,
                CraftExists = _craft.Contains,
                CrewAboard = () => _aboard,
            };
            _server = Scenario();
        }

        private static ConfigNode Node(string text) => new ConfigNode(text) { Name = "Kerbalism" };
        private static ConfigNode Scenario(params string[] parts) => Node("name = Kerbalism\nversion = 3.44\n" + string.Concat(parts));
        private static string Group(string name, params string[] children) => $"{name}\n{{\n{string.Concat(children)}}}\n";
        private static string Craft(string id, int data) => Group(id, $"msg_signal = False\n", Group("drives", Group("7", $"data = {data}\n")));
        private static string Kerbal(string name, int dose) => Group(name, $"dose = {dose}\n");

        /// <summary>A game sends its copy; the server stores the joined one as it does on disk. Returns the news.</summary>
        private ConfigNode Send(string player, params string[] parts)
        {
            var game = Scenario(parts);
            var news = _join.Join(_server, game, player, _now);
            _server = Node(game.ToString());
            return Node(news.Length == 0 ? "empty = True\n" : news);
        }

        private static ConfigNode At(ConfigNode node, params string[] path) =>
            path.Aggregate(node, (n, name) => n?.GetNodes(name).Select(c => c.Value).SingleOrDefault());

        private static string Data(ConfigNode scenario, string craft) => At(scenario, "vessels2", craft, "drives", "7")?.GetValue("data").Value;
        private static string Dose(ConfigNode scenario, string kerbal) => At(scenario, "kerbals", kerbal)?.GetValue("dose").Value;

        [TestMethod]
        public void OnePlayerIsStoredAsSent()
        {
            var parts = new[] { Group("kerbals", Kerbal("Bob___Kerman", 1)), Group("vessels2", Craft(Probe, 5)), Group("bodies", Group("Sun", "storm = 3\n")), Group("landmarks", "manned_orbit = False\n") };
            Send("Jacob", parts);
            Assert.AreEqual(Scenario(parts).ToString(), _server.ToString());
            parts[1] = Group("vessels2", Craft(Probe, 0));
            Send("Jacob", parts);
            Assert.AreEqual(Scenario(parts).ToString(), _server.ToString(), "data sent home leaves the drive");
        }

        [TestMethod]
        public void OnlyTheGameThatFliesTheCraftChangesIt()
        {
            _locks[Probe] = "Jacob";
            Send("Jacob", Group("vessels2", Craft(Probe, 50)));
            var news = Send("Terrence", Group("vessels2", Craft(Probe, 0)));
            Assert.AreEqual("50", Data(_server, Probe));
            Assert.IsNull(At(news, "vessels2"), "an old copy is no news");
            Assert.AreEqual("80", Data(Send("Jacob", Group("vessels2", Craft(Probe, 80))), Probe), "the others are told");
        }

        [TestMethod]
        public void SuppliesCountFromTheGameThatAnswers()
        {
            Assert.IsTrue(_join.MaySendSupplies(Probe, "Terrence"), "nobody is named yet");
            _locks[Probe] = "Jacob";
            Send("Jacob", Group("vessels2", Craft(Probe, 50)));
            Assert.IsTrue(_join.MaySendSupplies(Probe, "Jacob"));
            Assert.IsFalse(_join.MaySendSupplies(Probe, "Terrence"), "he only watches");
            _locks.Clear();
            Assert.IsFalse(_join.MaySendSupplies(Probe, "Terrence"), "Jacob is at the Space Center and goes on");
            _locks[Probe] = "Terrence";
            Assert.IsTrue(_join.MaySendSupplies(Probe, "Terrence"), "the lock is enough");
            _locks[Probe] = "Jacob";
            _online.Remove("Jacob");
            Assert.IsTrue(_join.MaySendSupplies(Probe, "Terrence"), "Jacob left");
        }

        [TestMethod]
        public void ACraftTheGameHasNotReceivedStaysAndARemovedOneGoes()
        {
            Send("Jacob", Group("vessels2", Craft(Probe, 50), Craft(Station, 7)));
            _craft.Remove(Station);
            Send("Terrence", "uncreditedScience = 2\n");
            Assert.AreEqual("50", Data(_server, Probe));
            Assert.IsNull(At(_server, "vessels2", Station));
        }

        [TestMethod]
        public void TheLastGameGoesOnAtTheSpaceCenter()
        {
            _locks[Probe] = "Jacob";
            Send("Jacob", Group("vessels2", Craft(Probe, 50)));
            _locks.Clear();
            Send("Terrence", Group("vessels2", Craft(Probe, 0)));
            Assert.AreEqual("50", Data(_server, Probe));
            _online.Remove("Jacob");
            Send("Terrence", Group("vessels2", Craft(Probe, 60)));
            Assert.AreEqual("60", Data(_server, Probe), "offline: the next game takes over");
            StringAssert.Contains(_join.Answers(), $"{Probe} = Terrence");
        }

        [TestMethod]
        public void ACraftThatChangesHandsWaitsForTheLastCopy()
        {
            _locks[Probe] = "Jacob";
            Send("Jacob", Group("vessels2", Craft(Probe, 50)));
            _locks[Probe] = "Terrence";
            Send("Terrence", Group("vessels2", Craft(Probe, 10)));
            Assert.AreEqual("50", Data(_server, Probe));
            _now += TimeSpan.FromSeconds(2);
            Send("Jacob", Group("vessels2", Craft(Probe, 55)));
            Assert.AreEqual("55", Data(_server, Probe), "the final copy");
            _now += KerbalismJoin.HandOver;
            Send("Terrence", Group("vessels2", Craft(Probe, 56)));
            Assert.AreEqual("56", Data(_server, Probe));
            Send("Jacob", Group("vessels2", Craft(Probe, 55)));
            Assert.AreEqual("56", Data(_server, Probe));
        }

        [TestMethod]
        public void CrewGoWithTheirCraft()
        {
            _locks[Station] = "Jacob";
            _aboard["Bob Kerman"] = Station;
            Send("Jacob", Group("vessels2", Craft(Station, 0)), Group("kerbals", Kerbal("Bob___Kerman", 30), Kerbal("Val___Kerman", 1)));
            Send("Terrence", Group("vessels2", Craft(Station, 0)), Group("kerbals", Kerbal("Bob___Kerman", 2), Kerbal("Val___Kerman", 3)));
            Assert.AreEqual("30", Dose(_server, "Bob___Kerman"));
            Assert.AreEqual("3", Dose(_server, "Val___Kerman"), "at home, never flown: whoever sends");

            _aboard.Clear();
            Send("Terrence", Group("kerbals", Kerbal("Bob___Kerman", 2)));
            Assert.AreEqual("30", Dose(_server, "Bob___Kerman"), "recovered: the game that flew them knows");
            Send("Jacob", Group("kerbals", Kerbal("Val___Kerman", 3)));
            Assert.IsNull(At(_server, "kerbals", "Bob___Kerman"), "gone in the game that answers");
        }

        [TestMethod]
        public void StormsComeFromOneGame()
        {
            Send("Jacob", Group("bodies", Group("Sun", "storm = 1\n")));
            Assert.IsNull(At(Send("Terrence", Group("bodies", Group("Sun", "storm = 2\n"))), "bodies"));
            Assert.AreEqual("1", At(_server, "bodies", "Sun").GetValue("storm").Value);
            _online.Remove("Jacob");
            Send("Terrence", Group("bodies", Group("Sun", "storm = 2\n")));
            Assert.AreEqual("2", At(_server, "bodies", "Sun").GetValue("storm").Value);
        }

        [TestMethod]
        public void FirstsScienceAndScansNeverGoBack()
        {
            string Scan(int body, int observed) => Group("entry", $"bodyIndex = {body}\nexperimentType = 1\nsensorType = A\nobserved = {observed}\n");
            Send("Jacob", Group("landmarks", "manned_orbit = True\nbelt_crossing = False\n"),
                Group("subjectData", Group("goo@Moon", "percentRetrieved = 0.5\n"), Group("goo@Mars", "percentRetrieved = 0.1\n")), Group("scan_global", Scan(1, 9), Scan(2, 4)));
            Send("Terrence", Group("landmarks", "manned_orbit = False\nbelt_crossing = True\n"),
                Group("subjectData", Group("goo@Mars", "percentRetrieved = 0.7\n")), Group("scan_global", Scan(1, 3)));

            Assert.AreEqual("True", At(_server, "landmarks").GetValue("manned_orbit").Value);
            Assert.AreEqual("True", At(_server, "landmarks").GetValue("belt_crossing").Value);
            Assert.AreEqual("0.5", At(_server, "subjectData", "goo@Moon").GetValue("percentRetrieved").Value);
            Assert.AreEqual("0.7", At(_server, "subjectData", "goo@Mars").GetValue("percentRetrieved").Value);
            CollectionAssert.AreEqual(new[] { "9", "4" }, At(_server, "scan_global").GetNodes("entry").Select(e => e.Value.GetValue("observed").Value).ToArray());
        }
    }
}
