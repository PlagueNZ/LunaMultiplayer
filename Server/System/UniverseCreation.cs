using LmpCommon.Enums;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using Server.System.Scenario;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// PiMP 0.31.0-pimp.41 (30 Dec 2026; Documents/plans/2026-12-30_Create_the_universe_in_the_game.md, stage S1).
    /// With CreateUniverseInGame on, a new universe does not start by itself. It waits: its clock stands at 0 and
    /// nothing of it is saved, until an admin has chosen its settings in KSP's own new-game window. Then it starts
    /// at 0 with those settings, starting values and crew.
    ///
    /// The file Universe/NotCreated.txt says that it waits. It is written when the server first starts on a new
    /// universe and deleted last, after everything else was saved. So a server that stops half-way starts again
    /// with a universe that waits, or with a created one, never with half of one.
    /// </summary>
    public static class UniverseCreation
    {
        public const string MarkName = "NotCreated.txt";

        /// <summary>More than any real first crew. KSP makes four.</summary>
        public const int MaxKerbals = 100;

        /// <summary>What a client without this feature is told; such a client goes on joining and cannot wait.</summary>
        public const string ClientTooOldText = "This server's universe has not been created yet. Waiting for it, or creating it, needs the PiMP LMP client 0.31.0-pimp.42 or newer.";

        private static readonly object Gate = new object();
        private static volatile bool _waiting;
        private static ClientStructure _creator;

        private static string MarkPath => Path.Combine(ServerContext.UniverseDirectory, MarkName);
        private static string StartTimePath => Path.Combine(ServerContext.UniverseDirectory, "StartTime.txt");
        private static string SubspacePath => Path.Combine(ServerContext.UniverseDirectory, "Subspace.txt");

        /// <summary>The universe was not created yet: the clock stands at 0 and nothing is saved.</summary>
        public static bool Waiting => _waiting;

        /// <summary>The name of the player who has the window open, or empty.</summary>
        public static string CreatorName
        {
            get { lock (Gate) return _creator?.PlayerName ?? string.Empty; }
        }

        #region Start of the server

        /// <summary>The rule: whether the universe waits for an admin.</summary>
        internal static bool HasToWait(bool createInGame, bool hasAdminPassword, bool marked, bool isNew) =>
            createInGame && hasAdminPassword && (marked || isNew);

        /// <summary>A universe in which nothing has happened: no start time, no settings file and no vessels.</summary>
        internal static bool IsNew(string universeDirectory, string vesselsPath) =>
            !File.Exists(Path.Combine(universeDirectory, "StartTime.txt")) &&
            !File.Exists(Path.Combine(universeDirectory, UniverseDifficulty.FileName)) &&
            !(Directory.Exists(vesselsPath) && Directory.EnumerateFiles(vesselsPath).Any());

        /// <summary>Called at each start, after the settings and before anything reads the universe.</summary>
        public static void CheckAtStart()
        {
            var createInGame = GeneralSettings.SettingsStore.CreateUniverseInGame;
            var hasAdminPassword = !string.IsNullOrEmpty(GeneralSettings.SettingsStore.AdminPassword);
            var marked = File.Exists(MarkPath);
            var isNew = marked || IsNew(ServerContext.UniverseDirectory, VesselStoreSystem.VesselsPath);
            var wait = HasToWait(createInGame, hasAdminPassword, marked, isNew);

            lock (Gate)
            {
                _creator = null;
                _waiting = wait;
            }

            if (marked)
            {
                // Left by a server that stopped while it was creating: this universe never ran.
                FileHandler.FileDelete(StartTimePath);
                FileHandler.FileDelete(SubspacePath);
            }

            if (wait)
            {
                FileHandler.WriteToFile(MarkPath,
                    "This universe has not been created yet. An admin creates it in KSP, on joining this server." + Environment.NewLine +
                    "The server deletes this file when that is done. To start without it, set CreateUniverseInGame to false." + Environment.NewLine);
                LunaLog.Normal("[PiMP] This universe has not been created yet: it waits, with its clock at 0, until an admin joins and creates it");
                return;
            }

            if (createInGame && isNew)
                LunaLog.Warning("[PiMP] CreateUniverseInGame is on, but there is no admin password, so nobody could create the universe. It starts now, with the server's settings");
            if (marked)
            {
                FileHandler.FileDelete(MarkPath);
                LunaLog.Normal("[PiMP] The universe no longer waits for an admin to create it. It starts now, with the server's settings");
            }
        }

        #endregion

        #region While it waits

        /// <summary>The only messages a waiting universe answers. A client that knows how to wait sends no others.</summary>
        internal static bool Answers(ClientMessageType type) =>
            type == ClientMessageType.Handshake || type == ClientMessageType.Settings || type == ClientMessageType.Admin || type == ClientMessageType.Mod;

        /// <summary>Whether this player is offered to create it. An unattended Mission Control never is.</summary>
        public static bool MayCreate(ClientStructure client) =>
            !string.IsNullOrEmpty(GeneralSettings.SettingsStore.AdminPassword) && !ConsensusWarp.IsAutoYes(client);

        /// <summary>
        /// An admin wants to create the universe, or gives that up. One at a time. The answer is the state, to
        /// everybody when it changed and otherwise to this player. False when this player may never create it.
        /// </summary>
        public static bool Claim(ClientStructure client, bool claim)
        {
            if (!claim)
            {
                Release(client, "cancelled");
                return true;
            }

            if (!MayCreate(client)) return false;

            var changed = false;
            lock (Gate)
            {
                if (_waiting && _creator == null)
                {
                    _creator = client;
                    changed = true;
                }
            }

            if (changed)
            {
                LunaLog.Normal($"[PiMP] {client.PlayerName} is creating the universe");
                SendStateToAll();
            }
            else
            {
                MessageQueuer.SendToClient<AdminSrvMsg>(client, State());
            }

            return true;
        }

        /// <summary>The player who has the window open cancelled or left: the next admin may.</summary>
        public static void Release(ClientStructure client, string why)
        {
            lock (Gate)
            {
                if (client == null || !ReferenceEquals(_creator, client)) return;
                _creator = null;
            }

            LunaLog.Normal($"[PiMP] {client.PlayerName} {why} without creating the universe; it still waits");
            SendStateToAll();
        }

        #endregion

        #region Creating it

        /// <summary>
        /// The admin pressed Accept. True when the universe now exists and runs; everybody who waits was told. On
        /// false nothing has started: it waits as before, and the same player may try again.
        /// </summary>
        public static bool Create(ClientStructure client, AdminUniverseCreateMsgData data)
        {
            lock (Gate)
            {
                if (!_waiting || !ReferenceEquals(_creator, client))
                {
                    LunaLog.Warning($"[PiMP] {client.PlayerName} sent a new universe, refused: {(_waiting ? "someone else is creating it, or nobody" : "it already exists")}");
                    return false;
                }

                var problem = Check(data);
                if (problem != null)
                {
                    LunaLog.Warning($"[PiMP] The new universe from {client.PlayerName} is refused: {problem}");
                    return false;
                }

                try
                {
                    if (!UniverseDifficulty.Save(data.GameParametersNode, client.PlayerName)) return false;

                    // Before the starting values: which of those exist depends on it.
                    if (data.GameMode >= 0) SetGameMode((GameMode)data.GameMode);
                    ScenarioDataUpdater.SetStartingValues(data.StartingFunds, data.StartingScience, data.StartingReputation);
                    KerbalSystem.ReplaceKerbals(KerbalSystem.KerbalsPath, data.Kerbals.Take(data.KerbalsCount).ToArray());

                    // To the whole second, as StartTime.txt keeps it: a restart then finds the same start time.
                    var now = LunaNetworkTime.UtcNow;
                    var start = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
                    TimeContext.StartTime = start;

                    BackupSystem.SaveNow();
                    if (!TimeSystem.TryReadStartTime(out var saved) || saved != start)
                        throw new IOException("StartTime.txt was not saved");

                    // Last: from here on it exists, also after a restart.
                    FileHandler.FileDelete(MarkPath);
                }
                catch (Exception e)
                {
                    LunaLog.Error($"[PiMP] The universe could not be created, it still waits: {e}");
                    return false;
                }

                _creator = null;
                _waiting = false;
            }

            LunaLog.Normal($"[PiMP] Universe created by {client.PlayerName}: {GeneralSettings.SettingsStore.GameMode}, funds {data.StartingFunds}, science {data.StartingScience}, reputation {data.StartingReputation}, " +
                           $"{(data.KerbalsCount > 0 ? data.KerbalsCount + " kerbals" : "the server's own four kerbals")}; it starts now, {TimeContext.StartTime:s}");
            ConsensusWarp.UpdateSolo("the universe was created");
            SendStateToAll(client.PlayerName);
            return true;
        }

        /// <summary>
        /// pimp.42: the admin chose the game type. It goes into GeneralSettings.xml, where everything reads it, so the
        /// universe has the same type after a restart. The scenarios of the other types go and those of this one come.
        /// </summary>
        private static void SetGameMode(GameMode mode)
        {
            var before = GeneralSettings.SettingsStore.GameMode;
            if (mode != before)
            {
                GeneralSettings.SettingsStore.GameMode = mode;
                try
                {
                    new GeneralSettings().Save();
                }
                catch
                {
                    GeneralSettings.SettingsStore.GameMode = before;
                    throw;
                }
                LunaLog.Normal($"[PiMP] Game type: {mode} (GeneralSettings.xml said {before})");
            }

            bool OnDisk(string name) => File.Exists(Path.Combine(ScenarioSystem.ScenariosPath, name + ScenarioSystem.ScenarioFileFormat));
            var had = ScenarioStoreSystem.CurrentScenarios.Keys.Where(OnDisk).ToArray();
            ScenarioSystem.GenerateDefaultScenarios();
            foreach (var name in had.Where(n => !OnDisk(n)))
                ScenarioStoreSystem.CurrentScenarios.TryRemove(name, out _);
            ScenarioStoreSystem.LoadExistingScenarios(false);
        }

        /// <summary>What is wrong with a new universe a client sent, or null.</summary>
        internal static string Check(AdminUniverseCreateMsgData data)
        {
            foreach (var value in new[] { data.StartingFunds, data.StartingScience, data.StartingReputation })
                if (float.IsNaN(value) || float.IsInfinity(value)) return "a starting value is not a number";

            if (data.GameMode != -1 && !Enum.IsDefined(typeof(GameMode), data.GameMode)) return $"game type {data.GameMode}";

            if (data.KerbalsCount < 0 || data.KerbalsCount > MaxKerbals || data.KerbalsCount > data.Kerbals.Length)
                return $"{data.KerbalsCount} kerbals";

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kerbal in data.Kerbals.Take(data.KerbalsCount))
            {
                if (!IsFileName(kerbal?.KerbalName)) return "a kerbal's name cannot be a file name";
                if (!names.Add(kerbal.KerbalName)) return $"two kerbals are called {kerbal.KerbalName}";
                if (kerbal.NumBytes <= 0 || kerbal.NumBytes > kerbal.KerbalData.Length) return $"{kerbal.KerbalName} has no data";
            }

            return null;
        }

        // A kerbal is stored as <name>.txt, and the name comes from the network: it may not lead out of the folder.
        private static bool IsFileName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 100 && !name.StartsWith(".") &&
            name.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) < 0 && !name.Any(char.IsControl);

        #endregion

        #region Telling the games

        private static AdminUniverseStateMsgData State(string createdBy = null)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<AdminUniverseStateMsgData>();
            msg.AdminPassword = string.Empty;
            msg.Waiting = _waiting;
            msg.Creator = createdBy ?? CreatorName;
            msg.ServerStartTime = _waiting ? 0 : TimeContext.StartTime.Ticks;
            msg.GameMode = _waiting ? -1 : (int)GeneralSettings.SettingsStore.GameMode;
            msg.GameParametersNode = !_waiting && UniverseDifficulty.TryRead(out var text) ? text : string.Empty;
            return msg;
        }

        private static void SendStateToAll(string createdBy = null) => MessageQueuer.SendToAllClients<AdminSrvMsg>(State(createdBy));

        #endregion

        /// <summary>Tests only.</summary>
        internal static void SetForTest(bool waiting, ClientStructure creator = null)
        {
            lock (Gate)
            {
                _waiting = waiting;
                _creator = creator;
            }
        }
    }
}
