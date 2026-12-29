using LmpCommon.Message.Data.Warp;
using LmpCommon.Time;
using System;
using System.Globalization;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Server.System
{
    /// <summary>
    /// PiMP solo warp, S1 (plan Documents/plans/2026-12-05_Solo_warp.md; Jacob 5 Dec 2026): who, if
    /// anyone, is alone and leads the universe clock with KSP's own warp. Solo when WarpMode is
    /// Consensus, ConsensusSoloWarp is on, ConsensusAskWhenAlone is off (it tests the popup alone),
    /// exactly one game is authenticated (the vote's count, ConsensusVote.HandlePropose), and no group
    /// warp is running (one that is running finishes first; its landing re-checks). Re-checked at a
    /// handshake (HandshakeSystem), a disconnect (ClientConnectionHandler) and a landing (Check); every
    /// change is sent to everyone, and the state to a joining game after its warp clock (SendTo).
    /// S1 decides and tells. S2 (5 Dec 2026): the clock follows the solo game's reports (HandleSoloReport).
    /// The game's side is S3.
    /// </summary>
    public static partial class ConsensusWarp
    {
        private static ClientStructure _solo;

        // S2: the solo game's reports.
        /// <summary>How far back a report may set the clock: a game slower than real time falls behind the
        /// clock's 1x between reports (0.1 s a second at 0.9x); further back is a game still catching up.</summary>
        public const double SoloBackS = 2;
        /// <summary>Real seconds after solo ends in which its last game's final report still counts (its warp
        /// stops when a second game joins, and the report arrives after the server has ended solo).</summary>
        public const double SoloGraceS = 5;
        private static double _soloLastUt = double.NaN, _soloLastRate = 1;

        // pimp.35 (Jacob, 24 Dec 2026): a jump the game's warp cannot explain is refused; the server's Principia cannot go back.
        /// <summary>Game seconds a report may always be ahead of what the warp explains.</summary>
        public const double SoloJumpSlackS = 3600;
        /// <summary>Margin on rate x real time: late and bunched reports, rates changed between two reports.</summary>
        public const double SoloJumpMargin = 3;
        /// <summary>Real seconds of refused reports after which the game is disconnected. One odd report is only ignored.</summary>
        public const double SoloJumpKickS = 5;
        private static long _soloLastTicks, _soloRefusedSince;
        private static double _soloMaxRate = 1;

        /// <summary>
        /// The furthest a report may move the clock past <paramref name="universeNow"/>, <paramref name="elapsedS"/> real seconds
        /// after the last one taken. <paramref name="rate"/>: the fastest the game was or could be warping, held to the
        /// server's cap unless it reports a faster warp itself.
        /// </summary>
        internal static double FurthestSoloUt(double universeNow, double elapsedS, double rate) =>
            universeNow + SoloJumpSlackS + SoloJumpMargin * (Math.Max(0, elapsedS) + 1) * Math.Max(1, rate);

        private static void ResetSoloReports()
        {
            _soloLastUt = double.NaN; _soloLastRate = 1; _soloMaxRate = 1;
            _soloLastTicks = NowTicks; _soloRefusedSince = 0;
        }

        // True when the report was refused. Under Gate.
        private static bool RefuseJump(ClientStructure client, WarpReport r, double rate, double u, long now, bool late)
        {
            if (!double.IsNaN(r.MaxRate)) _soloMaxRate = Math.Max(_soloMaxRate, Math.Min(r.MaxRate, Cap));
            var elapsed = (now - _soloLastTicks) / (double)TimeSpan.TicksPerSecond;
            var furthest = FurthestSoloUt(u, elapsed, Math.Max(_soloMaxRate, Math.Max(rate, _soloLastRate)));
            if (r.Ut <= furthest) { _soloRefusedSince = 0; return false; }
            var first = _soloRefusedSince == 0;
            if (first) _soloRefusedSince = now;
            if (first || late)
                LunaLog.Warning($"[PiMP] Solo warp: report from {client.PlayerName} at t={F(r.Ut)} REFUSED: {F(r.Ut - u)} s ahead of the clock, its warp explains at most {F(furthest - u)} s");
            // A last report has no next one to put it right: its game is where it says, ahead of everyone.
            if (!late && (now - _soloRefusedSince) / (double)TimeSpan.TicksPerSecond < SoloJumpKickS) return true;
            LunaLog.Warning($"[PiMP] Solo warp: disconnecting {client.PlayerName}: its game is {F(r.Ut - u)} s ahead of the universe and cannot go back");
            _soloLastTicks = now; _soloRefusedSince = 0;
            if (late) _soloEnded = null;
            // Not under Gate: a disconnect calls the plugins (see FireLanded).
            ThreadPool.QueueUserWorkItem(_ => MessageQueuer.SendConnectionEnd(client,
                "Your game's clock jumped ahead further than its time warp can explain, so the server did not follow it. Join again to get the server's time."));
            return true;
        }
        private static ClientStructure _soloEnded;
        private static long _soloEndedTicks;
        private static DateTime _nextSoloLog, _nextIgnoredLog;

        /// <summary>The game alone that leads the clock, or null.</summary>
        public static ClientStructure SoloPlayer => _solo;

        public static bool SoloEnabled =>
            Enabled && WarpSettings.SettingsStore.ConsensusSoloWarp && !WarpSettings.SettingsStore.ConsensusAskWhenAlone;

        /// <summary>The rule, without side effects: the one authenticated game when solo applies, else null.</summary>
        internal static ClientStructure PickSolo(IReadOnlyCollection<ClientStructure> authenticated, bool enabled, bool groupWarpRunning)
        {
            if (!enabled || groupWarpRunning || authenticated == null || authenticated.Count != 1) return null;
            return authenticated.First();
        }

        /// <summary>Re-checks who is solo; on a change, logs it and tells every game.</summary>
        public static void UpdateSolo(string why)
        {
            // pimp.41: nobody leads a clock that stands still; UniverseCreation.Create calls again.
            if (UniverseCreation.Waiting) return;

            lock (Gate)
            {
                // pimp.29: games on ConsensusAutoYesPlayers (Mission Control) don't count as players here.
                var all = ClientRetriever.GetAuthenticatedClients();
                var clients = RealPlayers(all, WarpSettings.SettingsStore.ConsensusAutoYesPlayers);
                var pick = PickSolo(clients, SoloEnabled, WarpRunning);
                if (ReferenceEquals(pick, _solo)) return;
                if (_solo != null && pick == null)
                {
                    // S2: everyone gets the clock as the solo game left it (a joining game gets it after its
                    // subspace list too); the solo game's final report may still follow (SoloGraceS).
                    _soloEnded = _solo;
                    _soloEndedTicks = NowTicks;
                    var latest = WarpContext.Subspaces.IsEmpty ? null : WarpContext.LatestSubspace;
                    var c = _clock ?? (latest != null ? WarpClock.AtRest(latest.Id, NowTicks, latest.Time) : null);
                    _solo = null;
                    if (c != null) Set(c, "as solo warp left it");
                }
                _solo = pick;
                if (pick != null) ResetSoloReports();   // kept when ending: a late final report ends its warp
                LunaLog.Normal(pick != null
                    ? $"[PiMP] Solo warp on: {pick.PlayerName} is alone and leads the clock ({why})"
                    : $"[PiMP] Solo warp off: {Describe(clients, all.Length - clients.Length)} ({why})");
                MessageQueuer.SendToAllClients<WarpSrvMsg>(SoloMessage());
            }
        }

        /// <summary>Tests only: makes <paramref name="c"/> the solo game without a handshake.</summary>
        internal static void SetSoloForTest(ClientStructure c)
        {
            lock (Gate) { _solo = c; _soloEnded = null; ResetSoloReports(); }
        }

        /// <summary>The current solo state to one game (after its warp clock).</summary>
        public static void SendSoloTo(ClientStructure client)
        {
            // Only with solo warp on: a client older than this message (pimp.25 and before) cannot read it.
            if (client == null || !SoloEnabled) return;
            MessageQueuer.SendToClient<WarpSrvMsg>(client, SoloMessage());
        }

        private static WarpSoloMsgData SoloMessage()
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpSoloMsgData>();
            var s = _solo;
            msg.Solo = s != null;
            msg.Player = s?.PlayerName ?? "";
            return msg;
        }

        private static string Describe(ClientStructure[] clients, int autoYes)
        {
            if (!SoloEnabled) return "ConsensusSoloWarp off or ConsensusAskWhenAlone on";
            if (clients.Length == 0) return autoYes > 0 ? $"no player online besides {autoYes} auto-yes game(s)" : "nobody online";
            if (clients.Length > 1) return clients.Length + " players online";
            return "a group warp is running";
        }

        /// <summary>
        /// S2: a report from the solo game moves the clock to the game's time. True when it was handled
        /// as solo (the caller does nothing more); false for every other report (group warp logic).
        /// The clock jumps to each report and runs at 1x between reports, so during the game's warp the
        /// server trails it by at most one report; at 1x a slow game is up to SoloBackS behind and is
        /// followed back. Never behind the game's own previous report; never below another subspace; never
        /// further ahead than the game's warp explains (RefuseJump).
        /// When the game's rate falls back to 1 its warp ended: the end-of-warp states follow (W3).
        /// </summary>
        public static bool HandleSoloReport(ClientStructure client, WarpReport r)
        {
            if (r == null || double.IsNaN(r.Ut) || double.IsInfinity(r.Ut)) return false;
            lock (Gate)
            {
                if (WarpRunning) return false;
                var now = NowTicks;
                var solo = _solo != null && ReferenceEquals(client, _solo);
                var late = !solo && ReferenceEquals(client, _soloEnded) && (now - _soloEndedTicks) / (double)TimeSpan.TicksPerSecond <= SoloGraceS;
                if (!solo && !late)
                {
                    if (DateTime.UtcNow >= _nextIgnoredLog)
                    {
                        _nextIgnoredLog = DateTime.UtcNow.AddSeconds(10);
                        LunaLog.Normal($"[PiMP] Solo warp: report from {client.PlayerName} at t={F(r.Ut)} ignored (not solo)");
                    }
                    return true;
                }
                var rate = double.IsNaN(r.Rate) || r.Rate < 1 ? 1 : r.Rate;
                if (!double.IsNaN(_soloLastUt) && r.Ut < _soloLastUt)
                {
                    LunaLog.Normal($"[PiMP] Solo warp: report from {client.PlayerName} at t={F(r.Ut)} ignored (before its previous one, t={F(_soloLastUt)})");
                    return true;
                }
                var u = UniverseNow;
                if (r.Ut < u - SoloBackS)
                {
                    if (DateTime.UtcNow >= _nextIgnoredLog)
                    {
                        _nextIgnoredLog = DateTime.UtcNow.AddSeconds(10);
                        LunaLog.Normal($"[PiMP] Solo warp: report from {client.PlayerName} at t={F(r.Ut)} ignored ({F(u - r.Ut)} s behind the clock; the game catches up first)");
                    }
                    return true;
                }
                if (RefuseJump(client, r, rate, u, now, late)) return true;
                var latest = WarpContext.LatestSubspace;
                var offset = r.Ut - (now - StartTicks) / (double)TimeSpan.TicksPerSecond;
                foreach (var kv in WarpContext.Subspaces)
                    if (kv.Key != latest.Id && kv.Value.Time > offset) offset = kv.Value.Time;
                latest.Time = offset;
                var c = WarpClock.AtRest(latest.Id, now, offset);
                if (late) Set(c, $"set to {client.PlayerName}'s final report after solo ended");
                else { _clock = c; SendClockToWatchers(c, client); }

                if (rate > 1 && !(_soloLastRate > 1))
                    LunaLog.Normal($"[PiMP] Solo warp: {client.PlayerName} warping at {rate:G6}x from t={F(r.Ut)}");
                else if (!(rate > 1) && _soloLastRate > 1)
                {
                    LunaLog.Normal($"[PiMP] Solo warp: {client.PlayerName}'s warp ended at t={F(r.Ut)}; end-of-warp states follow");
                    FireLanded(latest.Id, r.Ut);
                }
                else if (DateTime.UtcNow >= _nextSoloLog)
                {
                    _nextSoloLog = DateTime.UtcNow.AddSeconds(10);
                    LunaLog.Normal($"[PiMP] Solo warp: clock at {client.PlayerName}'s t={F(r.Ut)}, rate {rate:G6}x (was {F(u)})");
                }
                _soloLastUt = r.Ut;
                _soloLastRate = rate;
                _soloLastTicks = now;
                if (late) { _soloEnded = null; }
                return true;
            }
        }

        private static string F(double x) => x.ToString("F1", CultureInfo.InvariantCulture);
    }
}
