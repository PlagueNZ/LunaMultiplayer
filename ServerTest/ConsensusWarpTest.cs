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
    }
}
