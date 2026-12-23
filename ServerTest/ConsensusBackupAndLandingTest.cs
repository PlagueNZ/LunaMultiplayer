using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Client;
using Server.Context;
using Server.Plugin;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace ServerTest
{
    [TestClass]
    public class ConsensusBackupAndLandingTest
    {
        private static bool _dead;   // Gate is held for ever: the cleanup must not take it

        private static void WithConsensus(double startOffset, Action test)
        {
            var saved = new Dictionary<int, Subspace>(WarpContext.Subspaces);
            var s = WarpSettings.SettingsStore;
            var savedSettings = (s.WarpMode, s.ConsensusSoloWarp, s.ConsensusAskWhenAlone);
            var savedStart = TimeContext.StartTime;
            try
            {
                WarpContext.Subspaces.Clear();
                WarpContext.Subspaces.TryAdd(21, new Subspace(21, startOffset, "Server"));
                TimeContext.StartTime = LmpCommon.Time.LunaNetworkTime.UtcNow.AddSeconds(-1000);
                s.WarpMode = WarpMode.Consensus; s.ConsensusSoloWarp = true; s.ConsensusAskWhenAlone = false;
                test();
            }
            finally
            {
                if (!_dead) ConsensusWarp.SetSoloForTest(null);
                (s.WarpMode, s.ConsensusSoloWarp, s.ConsensusAskWhenAlone) = savedSettings;
                TimeContext.StartTime = savedStart;
                WarpContext.Subspaces.Clear();
                foreach (var kv in saved) WarpContext.Subspaces.TryAdd(kv.Key, kv.Value);
            }
        }

        // A backup in the middle of a group warp must save the clock of that moment, not the warp's start.
        [TestMethod]
        public void TestSubspaceFileFollowsARunningGroupWarp() => WithConsensus(5000, () =>
        {
            Directory.CreateDirectory(ServerContext.UniverseDirectory);
            StringAssert.StartsWith(ConsensusWarp.Start(1000, double.NaN), "started");
            Thread.Sleep(1000);
            var live = WarpContext.LatestSubspaceTime;
            WarpSystem.BackupSubspaces();
            var line = File.ReadAllLines(Path.Combine(ServerContext.UniverseDirectory, "Subspace.txt")).Last(l => l.StartsWith("21:"));
            var stored = double.Parse(line.Substring(3), CultureInfo.InvariantCulture);
            ConsensusWarp.Stop();
            Thread.Sleep(1600);
            Assert.IsTrue(stored >= live - 1, $"stored offset {stored}, the running clock was at {live}");
        });

        private sealed class KickingPlugin : LmpPlugin, IConsensusWarpPlugin
        {
            public readonly ManualResetEventSlim InUpdate = new ManualResetEventSlim();
            public readonly ManualResetEventSlim Landed = new ManualResetEventSlim();
            // What the bridge does when it disconnects a player from OnUpdate or OnMessageReceived.
            public override void OnUpdate() { InUpdate.Set(); Thread.Sleep(500); ConsensusWarp.UpdateSolo("test"); }
            public void OnConsensusWarpLanded(int subspaceId, double universeTime) => Landed.Set();
        }

        [TestMethod]
        public void TestLandingAndAPluginDisconnectDoNotDeadlock() => WithConsensus(5000, () =>
        {
            var a = (ClientStructure)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ClientStructure));
            a.PlayerName = "a";
            ConsensusWarp.SetSoloForTest(a);
            var u = WarpContext.UniverseTime;
            ConsensusWarp.HandleSoloReport(a, new WarpReport { CanWarp = true, Ut = u + 1000, Rate = 1000 });
            var plugin = new KickingPlugin();
            LmpPluginHandler.AddPluginForTest(plugin);
            var update = new Thread(LmpPluginHandler.FireOnUpdate) { IsBackground = true };
            var report = new Thread(() => ConsensusWarp.HandleSoloReport(a, new WarpReport { CanWarp = true, Ut = u + 2000, Rate = 1 })) { IsBackground = true };
            update.Start();
            Assert.IsTrue(plugin.InUpdate.Wait(2000));
            report.Start();
            var ok = update.Join(5000) & report.Join(1000);
            _dead = !ok;
            Assert.IsTrue(ok, "deadlock: main loop and receive thread wait for each other");
            Assert.IsTrue(plugin.Landed.Wait(2000), "the landed hook still runs");
            LmpPluginHandler.RemovePluginForTest(plugin);
        });
    }
}
