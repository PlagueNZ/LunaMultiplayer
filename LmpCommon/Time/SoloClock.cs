using System.Collections.Generic;

namespace LmpCommon.Time
{
    /// <summary>
    /// PiMP solo warp: the rules a game that leads the server's clock uses to know where that clock is
    /// (pimp.32, 23 Dec 2026). The server does not send its clock back to the game that leads it, so the
    /// game keeps its own copy: each report sets it, and it runs at 1x in between, as the server's does.
    /// </summary>
    public static class SoloClock
    {
        /// <summary>This far behind the clock the game stops leading, so that LMP's clock sync brings it up.
        /// The server ignores a report more than 2 s behind (ConsensusWarp.SoloBackS); this is well inside
        /// that, so a report that is late on the network is still taken.</summary>
        public const double DropBehindS = 1.0;

        /// <summary>The game starts leading once it is within this of the clock (or ahead of it).</summary>
        public const double LeadWithinS = 0.5;

        /// <summary>
        /// Whether the game leads now. <paramref name="errorS"/>: its time minus the clock's, below 0 when behind.
        /// <paramref name="joined"/>: the join has put the game in a subspace. Before that the clock's time reads
        /// as 0 and so does the game's, so the error means nothing: in pimp.32 the game led from there, set its
        /// copy of the clock to 0 and stayed at 1 Jan 1951 (Jacob, 23 Dec 2026, 4 of 4 joins).
        /// </summary>
        public static bool Leads(bool leading, bool joined, double errorS) => joined && errorS > (leading ? -DropBehindS : -LeadWithinS);

        /// <summary>The server's clock once it has taken a report of <paramref name="ut"/> sent at <paramref name="nowTicks"/>.</summary>
        public static WarpClock AfterReport(int subspaceKey, long nowTicks, long startTicks, double ut)
        {
            var atZero = WarpClock.AtRest(subspaceKey, nowTicks, 0);
            return WarpClock.AtRest(subspaceKey, nowTicks, ut - atZero.UniverseTime(nowTicks, startTicks));
        }

        /// <summary>
        /// The subspace furthest ahead; 0 when there is none. The key -1 is LMP's "warping" placeholder, kept
        /// at offset 0, and is never the answer: a universe whose games ran slower than real time has an offset
        /// below 0, and on 23 Dec 2026 (-8.9 s) the placeholder won and held Jacob's game in "warping".
        /// </summary>
        public static int LatestSubspace(IEnumerable<KeyValuePair<int, double>> subspaces)
        {
            var latest = 0;
            var offset = double.NegativeInfinity;
            foreach (var s in subspaces)
            {
                if (s.Key < 0 || !(s.Value > offset)) continue;
                latest = s.Key;
                offset = s.Value;
            }
            return latest;
        }
    }
}
