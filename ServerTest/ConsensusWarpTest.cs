using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Context;
using Server.System;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.Threading;

namespace ServerTest
{
    // PiMP consensus warp W4.1 (25 Oct 2026): the server's warp clock drives UniverseTime.
    [TestClass]
    public class ConsensusWarpTest
    {
        [TestMethod]
        public void TestWarpClockMovesUniverseTimeAndLands()
        {
            var saved = new Dictionary<int, Subspace>(WarpContext.Subspaces);
            var savedMode = WarpSettings.SettingsStore.WarpMode;
            var savedStart = TimeContext.StartTime;
            try
            {
                WarpContext.Subspaces.Clear();
                WarpContext.Subspaces.TryAdd(0, new Subspace(0, 100, "Server"));
                TimeContext.StartTime = LmpCommon.Time.LunaNetworkTime.UtcNow.AddSeconds(-1000);

                WarpSettings.SettingsStore.WarpMode = WarpMode.Subspace;
                StringAssert.StartsWith(ConsensusWarp.Start(1000, 3000), "not started");

                WarpSettings.SettingsStore.WarpMode = WarpMode.Consensus;
                var u0 = WarpContext.UniverseTime;
                StringAssert.StartsWith(ConsensusWarp.Start(1000, 3000), "started");
                StringAssert.StartsWith(ConsensusWarp.Start(1000, 3000), "not started");   // one at a time
                Thread.Sleep(1000);
                var u1 = WarpContext.UniverseTime;
                Assert.IsTrue(u1 - u0 > 900 && u1 - u0 < 1500, $"after 1 s at 1000x: {u1 - u0}");

                // Lands on u0 + 3000 about 3 s after the start, then runs at 1x with the offset frozen.
                Thread.Sleep(3000);
                var u2 = WarpContext.UniverseTime;
                Assert.IsTrue(u2 - (u0 + 3000) >= 0 && u2 - (u0 + 3000) < 3, $"landed: {u2 - (u0 + 3000)} s past the target");
                Assert.IsFalse(ConsensusWarp.Clock.IsWarping);
                Assert.AreEqual(ConsensusWarp.Clock.Offset0, WarpContext.Subspaces[0].Time, 1e-6);

                // An open warp, then a stop: lands 2 real seconds ahead.
                StringAssert.StartsWith(ConsensusWarp.Start(100, double.NaN), "started");
                StringAssert.StartsWith(ConsensusWarp.Stop(), "stopping");
                var target = ConsensusWarp.Clock.Target;
                Thread.Sleep(2600);
                Assert.IsFalse(ConsensusWarp.Clock.IsWarping);
                var u3 = WarpContext.UniverseTime;
                Assert.IsTrue(u3 >= target && u3 - target < 2, $"stop landed {u3 - target} s past its target");
            }
            finally
            {
                WarpSettings.SettingsStore.WarpMode = savedMode;
                TimeContext.StartTime = savedStart;
                WarpContext.Subspaces.Clear();
                foreach (var kv in saved) WarpContext.Subspaces.TryAdd(kv.Key, kv.Value);
            }
        }

        // PiMP solo warp S1 (plan 2026-12-05_Solo_warp.md, Jacob 5 Dec 2026): who leads the clock alone.
        // Clients made without their constructor (it starts a send thread on a live connection).
        private static Server.Client.ClientStructure FakeClient() =>
            (Server.Client.ClientStructure)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Server.Client.ClientStructure));

        [TestMethod]
        public void TestPickSolo()
        {
            var a = FakeClient();
            var b = FakeClient();
            Assert.AreSame(a, ConsensusWarp.PickSolo(new[] { a }, true, false), "one game, solo on: it leads");
            Assert.IsNull(ConsensusWarp.PickSolo(new[] { a, b }, true, false), "a second game ends solo");
            Assert.IsNull(ConsensusWarp.PickSolo(new Server.Client.ClientStructure[0], true, false), "nobody online");
            Assert.IsNull(ConsensusWarp.PickSolo(new[] { a }, false, false), "ConsensusSoloWarp off");
            Assert.IsNull(ConsensusWarp.PickSolo(new[] { a }, true, true), "a group warp runs: it finishes first");
        }

        // pimp.29 (plan 2026-12-20_Mission_Control_PC.md, Jacob 20 Dec: option a): Mission Control counts as yes.
        [TestMethod]
        public void TestIsAutoYes()
        {
            Assert.IsTrue(ConsensusWarp.IsAutoYes("MissionControl", "MissionControl"));
            Assert.IsTrue(ConsensusWarp.IsAutoYes("missioncontrol", " Other , MissionControl ;x"), "any case, spaces, commas or semicolons");
            Assert.IsFalse(ConsensusWarp.IsAutoYes("Mission", "MissionControl"), "whole names only");
            Assert.IsFalse(ConsensusWarp.IsAutoYes("Jacob", ""), "empty list: nobody");
            Assert.IsFalse(ConsensusWarp.IsAutoYes(null, "MissionControl"));
        }

        [TestMethod]
        public void TestSoloCountsOnlyRealPlayers()
        {
            var jacob = FakeClient(); jacob.PlayerName = "Jacob";
            var mc = FakeClient(); mc.PlayerName = "MissionControl";
            var terrence = FakeClient(); terrence.PlayerName = "Terrence";
            const string list = "MissionControl";
            Assert.AreSame(jacob, ConsensusWarp.PickSolo(ConsensusWarp.RealPlayers(new[] { jacob, mc }, list), true, false), "one player plus MC: the player leads");
            Assert.IsNull(ConsensusWarp.PickSolo(ConsensusWarp.RealPlayers(new[] { mc }, list), true, false), "MC alone is not solo");
            Assert.IsNull(ConsensusWarp.PickSolo(ConsensusWarp.RealPlayers(new[] { jacob, mc, terrence }, list), true, false), "two players plus MC: group warp");
            Assert.IsNull(ConsensusWarp.PickSolo(ConsensusWarp.RealPlayers(new[] { jacob, mc }, ""), true, false), "no list: MC counts as a player, as before");
        }

        [TestMethod]
        public void TestCommandLineServer()
        {
            Assert.IsTrue(LmpCommon.LmpCommandLine.TryParseServer(new[] { "KSP", "-lmp", "lmp://192.168.1.10:8802", "-lmpPassword", "pw" }, out var a, out var port, out var pw, out _));
            Assert.AreEqual("192.168.1.10", a); Assert.AreEqual(8802, port); Assert.AreEqual("pw", pw);
            Assert.IsTrue(LmpCommon.LmpCommandLine.TryParseServer(new[] { "-lmp", "lmp://pimp.example" }, out a, out port, out pw, out _));
            Assert.AreEqual("pimp.example", a); Assert.AreEqual(8800, port, "no port: 8800"); Assert.IsNull(pw);
            Assert.IsFalse(LmpCommon.LmpCommandLine.TryParseServer(new[] { "-lmp", "lmp://host:abc" }, out _, out _, out _, out var err)); Assert.IsNotNull(err);
            Assert.IsFalse(LmpCommon.LmpCommandLine.TryParseServer(new[] { "-lmp", "host:8802" }, out _, out _, out _, out err)); Assert.IsNotNull(err);
            Assert.IsFalse(LmpCommon.LmpCommandLine.TryParseServer(new[] { "KSP" }, out _, out _, out _, out err)); Assert.IsNull(err, "no -lmp: nothing to report");
        }

        [TestMethod]
        public void TestSoloEnabledNeedsConsensusAndNotAskWhenAlone()
        {
            var s = WarpSettings.SettingsStore;
            var saved = (s.WarpMode, s.ConsensusSoloWarp, s.ConsensusAskWhenAlone);
            try
            {
                s.WarpMode = WarpMode.Consensus; s.ConsensusSoloWarp = true; s.ConsensusAskWhenAlone = false;
                Assert.IsTrue(ConsensusWarp.SoloEnabled);
                s.ConsensusAskWhenAlone = true;
                Assert.IsFalse(ConsensusWarp.SoloEnabled, "ConsensusAskWhenAlone tests the popup alone: no solo");
                s.ConsensusAskWhenAlone = false; s.ConsensusSoloWarp = false;
                Assert.IsFalse(ConsensusWarp.SoloEnabled, "the switch off");
                s.ConsensusSoloWarp = true; s.WarpMode = WarpMode.Subspace;
                Assert.IsFalse(ConsensusWarp.SoloEnabled, "only under Consensus");
            }
            finally { (s.WarpMode, s.ConsensusSoloWarp, s.ConsensusAskWhenAlone) = saved; }
        }

        [TestMethod]
        public void TestSoloMessageIsWarpType14()
        {
            var msg = new LmpCommon.Message.ServerMessageFactory().CreateNewMessageData<LmpCommon.Message.Data.Warp.WarpSoloMsgData>();
            msg.Solo = true; msg.Player = "Plague";
            Assert.AreEqual(14, (int)msg.WarpMessageType);
        }

        // pimp.35 (24 Dec 2026): a player in a loading screen is waited for, asked again once loaded, or left out.
        [TestMethod]
        public void TestLoadingPlayersAreWaitedFor()
        {
            const long limit = 1000, never = long.MaxValue;
            Assert.AreEqual(ConsensusWarp.AskStep.StartWaiting, ConsensusWarp.NextStep(true, false, 10, 300, limit), "began to load after being asked");
            Assert.AreEqual(ConsensusWarp.AskStep.StartWaiting, ConsensusWarp.NextStep(true, false, 300, 300, limit), "loading at the deadline is not a no");
            Assert.AreEqual(ConsensusWarp.AskStep.Wait, ConsensusWarp.NextStep(true, true, 999, never, limit), "still loading");
            Assert.AreEqual(ConsensusWarp.AskStep.LeaveOut, ConsensusWarp.NextStep(true, true, 1000, never, limit), "loading too long");
            Assert.AreEqual(ConsensusWarp.AskStep.LeaveOut, ConsensusWarp.NextStep(true, false, 1001, 1200, limit), "loading again after the limit");
            Assert.AreEqual(ConsensusWarp.AskStep.AskAgain, ConsensusWarp.NextStep(false, true, 500, never, limit), "loaded: the popup is new");
            Assert.AreEqual(ConsensusWarp.AskStep.Wait, ConsensusWarp.NextStep(false, false, 299, 300, limit), "thinking");
            Assert.AreEqual(ConsensusWarp.AskStep.NoAnswer, ConsensusWarp.NextStep(false, false, 300, 300, limit), "no answer is still a no");
            var s = new LmpCommon.PlayerStatus();
            Assert.IsFalse(s.IsLoading, "no status yet");
            s.StatusText = "Syncing"; Assert.IsTrue(s.IsLoading);
            s.StatusText = "Loading"; Assert.IsTrue(s.IsLoading);
            s.StatusText = "Orbiting Earth"; Assert.IsFalse(s.IsLoading);
        }

        // pimp.35: how far a solo game's report may move the clock.
        [TestMethod]
        public void TestSoloJumpLimit()
        {
            const double year = 365.25 * 86400;
            Assert.IsTrue(ConsensusWarp.FurthestSoloUt(0, 1, 100000) > 200000, "100,000x with a report a second late is taken");
            Assert.IsTrue(ConsensusWarp.FurthestSoloUt(0, 1, 100000) < year, "a year in a second is not");
            Assert.IsTrue(ConsensusWarp.FurthestSoloUt(0, 60, 1) < 86400, "nor a day in a minute at 1x");
            Assert.IsTrue(ConsensusWarp.FurthestSoloUt(0, 1, 10e6) > 10e6, "a faster warp the game reports itself is taken");
        }

        // Solo warp S2 (5 Dec 2026): the clock follows the solo game's reports.
        [TestMethod]
        public void TestSoloReportsMoveTheClock()
        {
            var saved = new Dictionary<int, Subspace>(WarpContext.Subspaces);
            var s = WarpSettings.SettingsStore;
            var savedSettings = (s.WarpMode, s.ConsensusSoloWarp, s.ConsensusAskWhenAlone);
            var savedStart = TimeContext.StartTime;
            try
            {
                WarpContext.Subspaces.Clear();
                WarpContext.Subspaces.TryAdd(10, new Subspace(10, 5000, "Server"));
                TimeContext.StartTime = LmpCommon.Time.LunaNetworkTime.UtcNow.AddSeconds(-1000);
                s.WarpMode = WarpMode.Consensus; s.ConsensusSoloWarp = true; s.ConsensusAskWhenAlone = false;
                var a = FakeClient();
                var b = FakeClient();
                ConsensusWarp.SetSoloForTest(a);
                LmpCommon.Message.Data.Warp.WarpReport R(double ut, double rate) => new LmpCommon.Message.Data.Warp.WarpReport { CanWarp = true, Ut = ut, Rate = rate };

                var u0 = WarpContext.UniverseTime;
                Assert.IsFalse(ConsensusWarp.HandleSoloReport(a, new LmpCommon.Message.Data.Warp.WarpReport()), "a report with no time (pimp.25 and before) is not solo");
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(a, R(u0 + 1000, 1000)));
                Assert.AreEqual(u0 + 1000, WarpContext.UniverseTime, 0.5, "the clock jumps to the solo game's time");
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(a, R(u0 + 900, 1000)));
                Assert.AreEqual(u0 + 1000, WarpContext.UniverseTime, 0.5, "never before the game's previous report");
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(b, R(u0 + 5000, 1000)));
                Assert.AreEqual(u0 + 1000, WarpContext.UniverseTime, 0.5, "a game that is not solo does not move it");
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(a, R(u0 + 2000.5, 1)));
                Assert.AreEqual(u0 + 2000.5, WarpContext.UniverseTime, 0.5, "the final report at 1x");
                // A game at 0.9x real time: one real second later it reports 0.9 s on, the clock ran 1 s.
                Thread.Sleep(1000);
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(a, R(u0 + 2001.4, 1)));
                Assert.AreEqual(u0 + 2001.4, WarpContext.UniverseTime, 0.05, "a slow game a fraction of a second behind the clock's 1x is followed back");
                var u2 = WarpContext.UniverseTime;
                ConsensusWarp.HandleSoloReport(a, R(u2 - 10, 1));
                Assert.IsTrue(WarpContext.UniverseTime >= u2 - 0.1, "10 s behind: the game catches up first, the clock stays");
                Assert.IsFalse(ConsensusWarp.Clock.IsWarping, "the solo clock is never a group warp");
                var u3 = WarpContext.UniverseTime;
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(a, R(u3 + 3e8, 1)));
                Assert.AreEqual(u3, WarpContext.UniverseTime, 0.5, "a jump of ten years is refused");
                Assert.IsTrue(ConsensusWarp.HandleSoloReport(a, R(u3 + 5000, 1000)));
                Assert.AreEqual(u3 + 5000, WarpContext.UniverseTime, 0.5, "one odd report: the next good one is taken");
            }
            finally
            {
                ConsensusWarp.SetSoloForTest(null);
                (s.WarpMode, s.ConsensusSoloWarp, s.ConsensusAskWhenAlone) = savedSettings;
                TimeContext.StartTime = savedStart;
                WarpContext.Subspaces.Clear();
                foreach (var kv in saved) WarpContext.Subspaces.TryAdd(kv.Key, kv.Value);
            }
        }
    }
}
