using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// PiMP (0.31.0-pimp.29, 20 Dec 2026; plan Documents/plans/2026-12-20_Mission_Control_PC.md, Jacob: option a):
    /// games named in ConsensusAutoYesPlayers, an unattended Mission Control, always count as yes.
    ///   - a group warp request does not ask them (ConsensusVote.HandlePropose); a player with only them online
    ///     warps at once, as alone. During the warp they still report their rate and alarms and follow the clock;
    ///   - solo warp does not count them (UpdateSolo): one real player plus Mission Control is solo;
    ///   - while someone leads in solo warp, the clock goes to them at each report (SendClockToWatchers), so their
    ///     games keep up; before, only the solo game was ever online, so the clock was not sent.
    /// Names are matched without case. The server goes by player name: anyone who joins under that name with
    /// the server password gets the same.
    /// </summary>
    public static partial class ConsensusWarp
    {
        /// <summary>Whether <paramref name="playerName"/> is on the comma-separated <paramref name="list"/>.</summary>
        internal static bool IsAutoYes(string playerName, string list)
        {
            if (string.IsNullOrWhiteSpace(playerName) || string.IsNullOrWhiteSpace(list)) return false;
            foreach (var n in list.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(n.Trim(), playerName.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsAutoYes(ClientStructure client) =>
            client != null && IsAutoYes(client.PlayerName, WarpSettings.SettingsStore.ConsensusAutoYesPlayers);

        /// <summary>The games that are players, without the auto-yes ones.</summary>
        internal static ClientStructure[] RealPlayers(IEnumerable<ClientStructure> clients, string list) =>
            (clients ?? Enumerable.Empty<ClientStructure>()).Where(c => c != null && !IsAutoYes(c.PlayerName, list)).ToArray();

        /// <summary>The clock to every game online but the solo one (only auto-yes games can be online then).</summary>
        private static void SendClockToWatchers(WarpClock c, ClientStructure solo)
        {
            foreach (var other in ClientRetriever.GetAuthenticatedClients())
            {
                if (ReferenceEquals(other, solo)) continue;
                var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpClockMsgData>();
                msg.From(c);
                MessageQueuer.SendToClient<WarpSrvMsg>(other, msg);
            }
        }
    }
}
