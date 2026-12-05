using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System.Collections.Generic;
using System.Linq;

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
    /// S1 only decides and tells; the clock following the solo game is S2, the game's side S3.
    /// </summary>
    public static partial class ConsensusWarp
    {
        private static ClientStructure _solo;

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
            lock (Gate)
            {
                var clients = ClientRetriever.GetAuthenticatedClients();
                var pick = PickSolo(clients, SoloEnabled, WarpRunning);
                if (ReferenceEquals(pick, _solo)) return;
                _solo = pick;
                LunaLog.Normal(pick != null
                    ? $"[PiMP] Solo warp on: {pick.PlayerName} is alone and leads the clock ({why})"
                    : $"[PiMP] Solo warp off: {Describe(clients)} ({why})");
                MessageQueuer.SendToAllClients<WarpSrvMsg>(SoloMessage());
            }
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

        private static string Describe(ClientStructure[] clients)
        {
            if (!SoloEnabled) return "ConsensusSoloWarp off or ConsensusAskWhenAlone on";
            if (clients.Length == 0) return "nobody online";
            if (clients.Length > 1) return clients.Length + " players online";
            return "a group warp is running";
        }
    }
}
