using LmpCommon.Message.Data;
using LmpCommon.Message.Server;
using LunaConfigNode.CfgNode;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.System.Scenario;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Server.System
{
    /// <summary>
    /// PiMP (28 Dec 2026): joins a game's Kerbalism scenario with the server's (KerbalismJoin) and tells the other games, so
    /// that whoever takes over a craft has its science data and crew doses. Message (mod name "PiMPKerbalism", server to games):
    ///   kerbalism|1|(whose news)\n(config node text: answers, and for the other games vessels2, kerbals, bodies, landmarks)
    /// A game that joins gets the answers at once, from nobody ("-"). Read by PiMP's bridge client. A game without it ignores the message and only misses the hand-over.
    /// </summary>
    public static class KerbalismSystem
    {
        public const string ModName = "PiMPKerbalism";

        private static readonly KerbalismJoin Rules = new KerbalismJoin
        {
            LockOwner = id => Guid.TryParse(id, out var craft)
                ? LockSystem.LockQuery.GetUpdateLock(craft)?.PlayerName ?? LockSystem.LockQuery.GetUnloadedUpdateLock(craft)?.PlayerName
                : null,
            Online = player => ClientRetriever.GetAuthenticatedClients().Any(c => c.PlayerName == player),
            CraftExists = id => Guid.TryParse(id, out var craft) && VesselStoreSystem.VesselExists(craft),
            CrewAboard = CrewAboard,
        };

        /// <summary>Changes <paramref name="incoming"/> to what is to be stored; the result is sent on by <see cref="Tell"/>.</summary>
        public static string Join(ConfigNode existing, ConfigNode incoming, string sender)
        {
            lock (Rules) return Rules.Join(existing, incoming, sender, DateTime.UtcNow);
        }

        /// <summary>After the scenario is stored. Under the scenario's lock too: messages leave in the order of the copies.</summary>
        public static void Tell(string sender, string news)
        {
            var clients = ClientRetriever.GetAuthenticatedClients();
            if (clients.Length < 2) return;
            string answers;
            lock (Rules) answers = Rules.Answers();
            foreach (var client in clients)
                Send(client, sender, client.PlayerName == sender ? answers : answers + news);
            LunaLog.Debug($"[PiMP] Kerbalism from {sender} joined; news of {news.Length} characters sent to {clients.Length - 1} other game(s)");
        }

        /// <summary>A craft's supplies in the background, and while it is flown (PiMP, 1 Jan 2027).</summary>
        public static bool MaySendSupplies(string sender, Guid craft)
        {
            lock (Rules) return Rules.MaySendSupplies(craft.ToString(), sender);
        }

        /// <summary>To a game that joins, with the scenarios: until it knows who answers, it would pay for others' data too.</summary>
        public static void Welcome(ClientStructure client)
        {
            if (!ScenarioStoreSystem.CurrentScenarios.ContainsKey(KerbalismJoin.Module)) return;
            string answers;
            lock (Rules) answers = Rules.Answers();
            Send(client, "-", answers);
        }

        private static void Send(ClientStructure client, string from, string text)
        {
            var bytes = Encoding.UTF8.GetBytes($"kerbalism|1|{from}\n{text}");
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ModMsgData>();
            msg.ModName = ModName;
            msg.Relay = false;
            msg.Reliable = true;
            msg.Data = bytes;
            msg.NumBytes = bytes.Length;
            MessageQueuer.SendToClient<ModSrvMsg>(client, msg);
        }

        private static Dictionary<string, string> CrewAboard()
        {
            var crew = new Dictionary<string, string>();
            foreach (var craft in VesselStoreSystem.CurrentVessels)
                foreach (var part in craft.Value.Parts.GetAllValues())
                    foreach (var name in part.Fields.GetSeveral("crew"))
                        if (!string.IsNullOrEmpty(name.Value)) crew[name.Value] = craft.Key.ToString();
            return crew;
        }
    }
}
