using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Time;
using System;
using System.Globalization;
using UnityEngine;

namespace LmpClient.Systems.Warp
{
    /// <summary>
    /// PiMP solo warp, S3 (plan Documents/plans/2026-12-05_Solo_warp.md; Jacob 5 Dec 2026: a player alone
    /// warps as in single player, and the game leads the server's clock all the time, at 1x too).
    /// When the server says this game is the one online (WarpMessageType.Solo, S1):
    ///   - KSP's own warp works: the warp keys and time gauge (WarpGuard.AllowRate), every warp-to
    ///     (TimeWarp_WarpTo: the map, Principia, Kerbal Alarm Clock, MechJeb); no request window;
    ///   - once the game is within SoloClock.LeadWithinS of the server's clock (LMP's sync brings a game
    ///     that is further behind up first), it leads: LMP's clock sync stands aside (ClockPolicy) and the
    ///     group-warp follower does nothing (ConsensusFollower), and this game reports its universe time
    ///     and KSP's rate every <see cref="ReportIntervalS"/> real seconds and at each rate change, which
    ///     the server's clock follows (S2, ConsensusWarp.HandleSoloReport); a report at 1x after a warp
    ///     ends it (the end-of-warp states follow);
    ///   - it never leads before the join has put it in a subspace (pimp.33: WarpSystem.JoinedSubspace);
    ///   - a game that falls more than SoloClock.DropBehindS behind while it leads (a long scene load) stops
    ///     leading until LMP's sync has brought it up (pimp.32: before, nothing did, and the server ignored
    ///     its reports; 23 Dec 2026, 40 to 66 s behind until it left). The server does not send its clock to
    ///     the game that leads, so the game keeps its own copy (SoloClock.AfterReport);
    ///   - when solo ends (a second game joined), a running warp stops at once and a final report goes
    ///     out (the server takes it for 5 s after solo ended); then group warp applies as before.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class SoloWarp : MonoBehaviour
    {
        private const string LogPrefix = "[LMP][PiMP] ";
        private const float ReportIntervalS = 1f;
        private const float MinGapS = 0.2f;
        private const float LogIntervalS = 10f;

        private static bool _leading;
        private bool _wasSolo;
        private double _lastRate = 1;
        private float _nextReport, _lastSent, _nextLog;

        /// <summary>The server says this game is alone (whether or not it leads yet).</summary>
        internal static bool Solo
        {
            get
            {
                if (!ConsensusFollower.Active || WarpSystem.Singleton == null) return false;
                var p = WarpSystem.Singleton.SoloPlayer;
                return !string.IsNullOrEmpty(p) && p == SettingsSystem.CurrentSettings.PlayerName;
            }
        }

        /// <summary>This game leads the server's clock now: LMP's clock sync and the follower stand aside.</summary>
        internal static bool Leading => _leading && Solo;

        public void Awake() => DontDestroyOnLoad(this);

        public void Update()
        {
            try { Tick(); }
            catch (Exception e) { LunaLog.LogError(LogPrefix + "Solo warp: " + e); }
        }

        private void Tick()
        {
            if (!Solo)
            {
                if (_wasSolo) End();
                return;
            }
            if (!_wasSolo)
            {
                _wasSolo = true;
                LunaLog.Log(LogPrefix + "Solo warp: this game is alone; KSP's own time warp works and the server's clock follows this game.");
                ScreenMessages.PostScreenMessage("You are the only player online: normal time warp", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            if (!HighLogic.LoadedSceneIsGame || Planetarium.fetch == null || TimeWarp.fetch == null) return;

            var err = TimeSyncSystem.CurrentErrorSec;   // < 0: behind the server
            if (!SoloClock.Leads(_leading, WarpSystem.Singleton.JoinedSubspace, err))
            {
                if (_leading)
                {
                    _leading = false;
                    LunaLog.Log(LogPrefix + "Solo warp: " + (-err).ToString("F1", CultureInfo.InvariantCulture) + " s behind the server's clock at UT " +
                                F(Planetarium.GetUniversalTime()) + "; LMP's clock sync brings this game up, then it leads again.");
                }
                return;
            }
            if (!_leading)
            {
                _leading = true;
                LunaLog.Log(LogPrefix + "Solo warp: leading the server's clock from UT " + F(Planetarium.GetUniversalTime()) +
                            " (" + err.ToString("F2", CultureInfo.InvariantCulture) + " s from it).");
            }

            var rate = (double)TimeWarp.CurrentRate;
            var now = Time.realtimeSinceStartup;
            var changed = Math.Abs(rate - _lastRate) > 1e-3 * Math.Max(1, rate);
            var ended = rate <= 1.0001 && _lastRate > 1.0001;
            if (ended || now >= _nextReport || (changed && now - _lastSent >= MinGapS)) Send(rate);
        }

        private void Send(double rate)
        {
            var physics = TimeWarp.WarpMode == TimeWarp.Modes.LOW;
            var msg = LmpClient.Network.NetworkMain.CliMsgFactory.CreateNewMessageData<WarpReportMsgData>();
            msg.Report.CopyFrom(WarpReporter.Local(physics));
            var ut = Planetarium.GetUniversalTime();
            msg.Report.Ut = ut;
            msg.Report.Rate = rate < 1 ? 1 : rate;
            WarpSystem.Singleton.MessageSender.SendMessage(msg);
            // Our copy of the clock this report sets. Not for the final report: the server sends its clock then.
            if (Leading)
                WarpSystem.Singleton.WarpClock = SoloClock.AfterReport(WarpSystem.Singleton.LatestSubspace, LunaNetworkTime.UtcNow.Ticks, TimeSyncSystem.ServerStartTime, ut);

            var now = Time.realtimeSinceStartup;
            _lastSent = now;
            _nextReport = now + ReportIntervalS;
            if (rate > 1.0001 && !(_lastRate > 1.0001))
                LunaLog.Log(LogPrefix + "Solo warp: warping at " + rate.ToString("G6", CultureInfo.InvariantCulture) + "x from UT " + F(ut) + ".");
            else if (rate <= 1.0001 && _lastRate > 1.0001)
                LunaLog.Log(LogPrefix + "Solo warp: warp ended at UT " + F(ut) + ".");
            else if (now >= _nextLog)
            {
                _nextLog = now + LogIntervalS;
                LunaLog.Log(LogPrefix + "Solo warp: reported UT " + F(ut) + ", rate " + rate.ToString("G6", CultureInfo.InvariantCulture) + "x.");
            }
            _lastRate = rate;
        }

        // Solo ended (a second game joined, or this game left the server).
        private void End()
        {
            _wasSolo = false;
            if (!_leading) { _lastRate = 1; return; }
            _leading = false;
            var connected = ConsensusFollower.Active && WarpSystem.Singleton != null;
            if (TimeWarp.fetch != null && (TimeWarp.CurrentRateIndex > 0 || TimeWarp.CurrentRate > 1.01f))
            {
                try { TimeWarp.fetch.CancelAutoWarp(); } catch (Exception e) { LunaLog.LogError(LogPrefix + "Solo warp: cancelling KSP's warp-to: " + e); }
                ConsensusFollower.Driving = true;
                try { TimeWarp.SetRate(0, true, false); }
                finally { ConsensusFollower.Driving = false; }
                if (connected) ScreenMessages.PostScreenMessage("Another player joined: your warp stopped; time warp is a group warp now", 6f, ScreenMessageStyle.UPPER_CENTER);
            }
            // The final report: the server takes it for a few seconds after solo ended.
            if (connected && Planetarium.fetch != null && HighLogic.LoadedSceneIsGame) Send(1);
            LunaLog.Log(LogPrefix + "Solo warp: over (" + (connected ? "another player is online; group warp applies" : "disconnected") + ").");
            _lastRate = 1;
        }

        private static string F(double x) => x.ToString("F1", CultureInfo.InvariantCulture);
    }
}
