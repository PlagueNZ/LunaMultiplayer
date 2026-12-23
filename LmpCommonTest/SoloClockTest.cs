using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;

namespace LmpCommonTest
{
    // PiMP solo warp (pimp.32, 23 Dec 2026): the two clock faults Jacob met on PiMP Test.
    [TestClass]
    public class SoloClockTest
    {
        private const long S = TimeSpan.TicksPerSecond;
        private const long Start = 1000 * S;
        private const double ServerTakesBackS = 2;   // Server ConsensusWarp.SoloBackS

        [TestMethod]
        public void TestWarpingPlaceholderIsNeverTheLatestSubspace()
        {
            // As at Jacob's join on 23 Dec: the only subspace 8.934 s behind real time, the placeholder at 0.
            Assert.AreEqual(0, SoloClock.LatestSubspace(new Dictionary<int, double> { [0] = -8.934, [-1] = 0 }));
            Assert.AreEqual(0, SoloClock.LatestSubspace(new Dictionary<int, double> { [-1] = 0, [0] = 0 }));
            Assert.AreEqual(10, SoloClock.LatestSubspace(new Dictionary<int, double> { [-1] = 0, [10] = -5, [3] = -20 }));
            Assert.AreEqual(4, SoloClock.LatestSubspace(new Dictionary<int, double> { [-1] = 0, [0] = 0, [4] = 7000 }));
            Assert.AreEqual(0, SoloClock.LatestSubspace(new Dictionary<int, double> { [-1] = 0 }));
            Assert.AreEqual(0, SoloClock.LatestSubspace(new Dictionary<int, double>()));
        }

        [TestMethod]
        public void TestClockAfterAReportIsTheGamesTimeAndRunsAt1x()
        {
            var c = SoloClock.AfterReport(0, Start + 100 * S, Start, 91.5);
            Assert.AreEqual(-8.5, c.Offset0, 1e-9);
            Assert.AreEqual(91.5, c.UniverseTime(Start + 100 * S, Start), 1e-9);
            Assert.AreEqual(101.5, c.UniverseTime(Start + 110 * S, Start), 1e-9);
        }

        [TestMethod]
        public void TestAJoinTakesTheServersTimeBeforeItLeads()
        {
            // As at Jacob's joins on 23 Dec with pimp.32: the server 867,706.886 s ahead, the game at 0. The
            // subspace is picked half a second in; until then the clock's time reads as 0, like GetSubspaceTime.
            const double ServerOffset = 867706.886;
            var own = WarpClock.AtRest(0, Start, ServerOffset);
            double ut = 0;
            bool joined = false, leading = false;
            for (var i = 1; i <= 500; i++)
            {
                var now = Start + 100 * S + i * S / 50;
                ut += 0.02;
                if (i == 25) { joined = true; ut = own.UniverseTime(now, Start); }   // OnSceneChanged
                leading = SoloClock.Leads(leading, joined, ut - (joined ? own.UniverseTime(now, Start) : 0));
                if (i < 25) Assert.IsFalse(leading, "led before the join at step " + i);
                if (leading) own = SoloClock.AfterReport(0, now, Start, ut);
            }
            Assert.IsTrue(leading);
            Assert.AreEqual(ServerOffset, own.Offset0, 0.01);
            Assert.AreEqual(ServerOffset + 110, ut, 0.01);
        }

        [TestMethod]
        public void TestAGameLeftAtZeroAfterTheJoinDoesNotLead()
        {
            // If setting the time fails at the join, LMP's clock sync has to be the one to bring the game up.
            Assert.IsFalse(SoloClock.Leads(false, true, 0.04 - 867706.886));
            Assert.IsFalse(SoloClock.Leads(true, true, 0.04 - 867706.886));
        }

        [TestMethod]
        public void TestASlowGameKeepsLeading()
        {
            // 0.6x of real time for ten minutes: each report takes the clock back a little; it never stops leading.
            Assert.AreEqual(0, Run(600, t => 0.6, out _, out var ignored));
            Assert.AreEqual(0, ignored);
        }

        [TestMethod]
        public void TestAStalledGameStopsLeadingCatchesUpAndLeadsAgain()
        {
            // A 40 s load at t=60 s, as on 23 Dec, when the game then stayed 40 to 66 s behind until it left.
            var drops = Run(300, t => t >= 60 && t < 100 ? 0 : 1, out var endError, out var ignored);
            Assert.AreEqual(1, drops);
            Assert.AreEqual(0, ignored);
            Assert.AreEqual(0, endError, 0.6);
        }

        // A game and the server's clock at 50 steps a second, a report each second while leading. Not leading,
        // LMP's sync brings the game to the clock once it runs again. Returns how often it stopped leading.
        private static int Run(int seconds, Func<double, double> gameRate, out double endError, out int ignored)
        {
            const int Steps = 50;
            double ut = 0, serverOffset = 0;
            var own = WarpClock.AtRest(0, Start, 0);
            var leading = true;
            var drops = 0;
            ignored = 0;
            for (var i = 1; i <= seconds * Steps; i++)
            {
                var t = i / (double)Steps;
                var now = Start + i * S / Steps;
                var rate = gameRate(t);
                ut += rate / Steps;
                if (rate <= 0) continue;   // loading: the game runs nothing

                var was = leading;
                leading = SoloClock.Leads(leading, true, ut - own.UniverseTime(now, Start));
                if (was && !leading) drops++;
                if (!leading) { ut = own.UniverseTime(now, Start); continue; }
                if (i % Steps != 0) continue;
                if (ut < t + serverOffset - ServerTakesBackS) { ignored++; continue; }
                serverOffset = ut - t;
                own = SoloClock.AfterReport(0, now, Start, ut);
            }
            endError = ut - (seconds + serverOffset);
            return drops;
        }
    }
}
