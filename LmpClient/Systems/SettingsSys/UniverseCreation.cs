using LmpClient.Extensions;
using LmpClient.Harmony;
using LmpClient.Network;
using LmpClient.Systems.Admin;
using LmpClient.Systems.TimeSync;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Settings;
using System;
using System.Collections.Generic;

namespace LmpClient.Systems.SettingsSys
{
    /// <summary>
    /// PiMP 0.31.0-pimp.41 (30 Dec 2026; Documents/plans/2026-12-30_Create_the_universe_in_the_game.md, stage S3).
    /// A server's new universe may wait until an admin has created it. This game then stops joining after the
    /// settings (NetworkSystem, ClientState.SettingsSynced), still at the main menu, where nothing has loaded and
    /// every mod's setting can still be chosen. An admin types the password and gets KSP's own new-game settings
    /// window. On Accept the settings, starting values and first crew go to the server. Everybody who waits goes
    /// on joining as soon as the server says that the universe exists.
    /// </summary>
    internal static class UniverseCreation
    {
        internal enum Step
        {
            /// <summary>Not creating: the window says who does, or asks for the password.</summary>
            Waiting,
            /// <summary>The password was sent.</summary>
            Asking,
            /// <summary>KSP's settings window is open.</summary>
            Choosing,
            /// <summary>The new universe was sent.</summary>
            Creating
        }

        private const string InputLock = "LMP_UniverseCreation";

        private static bool _created;   // while this game waited, on this connection (IsOutOfDate)
        private static string _draft;   // the settings of an attempt the server could not save
        private static DifficultyOptionsMenu _menu;

        /// <summary>This game waits for the server's universe to be created.</summary>
        internal static bool Holding { get; private set; }
        internal static Step CurrentStep { get; private set; }
        internal static bool MayCreate { get; private set; }
        /// <summary>The player who is creating it now, or empty.</summary>
        internal static string Creator { get; private set; } = string.Empty;
        /// <summary>What went wrong with the last attempt, or empty.</summary>
        internal static string Problem { get; private set; } = string.Empty;

        internal static string Status => CurrentStep == Step.Creating ? "Creating the universe"
            : Creator.Length > 0 && CurrentStep == Step.Waiting ? $"Waiting: {Creator} is creating the universe"
            : "The universe has not been created yet";

        #region Joining

        /// <summary>A new connection (NetworkSystem, before the handshake).</summary>
        internal static void OnConnecting()
        {
            End();
            _created = false;
            _draft = null;
        }

        /// <summary>
        /// A settings reply that still says "not created" after the server said that it was. The request is repeated
        /// when an answer takes long, so there may be two; this one would undo the universe's settings.
        /// </summary>
        internal static bool IsOutOfDate(SettingsReplyMsgData reply) => _created && reply.UniverseWaiting;

        /// <summary>The settings reply arrived, before the game goes on (SettingsMessageHandler).</summary>
        internal static void OnSettings(SettingsReplyMsgData reply)
        {
            // 0 from a server before pimp.41: then the handshake's stands.
            if (reply.ServerStartTime > 0) TimeSyncSystem.ServerStartTime = reply.ServerStartTime;

            if (!reply.UniverseWaiting)
            {
                End();
                return;
            }

            Creator = reply.UniverseCreator ?? string.Empty;
            MayCreate = reply.UniverseMayCreate;
            if (Holding) return;

            LunaLog.Log("[LMP]: [PiMP] This server's universe has not been created yet; waiting");
            Holding = true;
            CurrentStep = Step.Waiting;
            Problem = string.Empty;
            // The admin messages are only read once their system is on, which is normally in the running game.
            AdminSystem.Singleton.Enabled = true;
            // As KSP's own dialogs there do: no other game may be started behind the window.
            InputLockManager.SetControlLock(ControlTypes.MAIN_MENU, InputLock);
            UniverseCreationWindow.Open();
        }

        /// <summary>
        /// Whether joining has to wait, asked at every frame of it. Also looks after itself: a player who left the main
        /// menu some other way cannot join any more.
        /// </summary>
        internal static bool HasToWait()
        {
            if (!Holding) return false;
            if (HighLogic.LoadedScene != GameScenes.MAINMENU)
                NetworkConnection.Disconnect("Left the main menu while waiting for the universe to be created");
            return true;
        }

        /// <summary>Waiting is over: the universe exists, or this game is no longer connected.</summary>
        internal static void End()
        {
            if (!Holding) return;
            Holding = false;
            CurrentStep = Step.Waiting;
            Creator = string.Empty;
            Problem = string.Empty;
            InputLockManager.RemoveControlLock(InputLock);
            CloseMenu();
        }

        #endregion

        #region From the server

        /// <summary>Who is creating it, or that it exists now (AdminMessageHandler).</summary>
        internal static void OnState(AdminUniverseStateMsgData state)
        {
            if (!Holding) return;

            if (!state.Waiting)
            {
                LunaLog.Log($"[LMP]: [PiMP] {state.Creator} created the universe; joining it");
                TimeSyncSystem.ServerStartTime = state.ServerStartTime;
                SettingsSystem.ServerSettings.GameParametersSet = !string.IsNullOrEmpty(state.GameParametersNode);
                SettingsSystem.ServerSettings.GameParametersNode = state.GameParametersNode;
                _created = true;
                End();
                if (state.Creator != SettingsSystem.CurrentSettings.PlayerName)
                    LunaScreenMsg.PostScreenMessage($"{state.Creator} created the universe", 6f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            Creator = state.Creator ?? string.Empty;
            // Nobody has it: news about somebody else. The answer to this game's question names a player.
            if (CurrentStep != Step.Asking || Creator.Length == 0) return;

            if (Creator == SettingsSystem.CurrentSettings.PlayerName) OpenMenu();
            else CurrentStep = Step.Waiting;
        }

        /// <summary>An admin reply arrived. True when it was about this: then something could not be done.</summary>
        internal static bool OnAdminReply(AdminResponse response)
        {
            if (!Holding || CurrentStep == Step.Waiting || response == AdminResponse.Ok) return false;

            var wasCreating = CurrentStep == Step.Creating;
            CurrentStep = Step.Waiting;
            if (response == AdminResponse.InvalidPassword)
            {
                AdminSystem.Singleton.AdminPassword = string.Empty;
                Problem = "Wrong admin password.";
            }
            else if (wasCreating)
            {
                Problem = "The server could not create the universe; its log says why. Your settings are kept: try again.";
                SendClaim(false);
            }
            else
            {
                Problem = "The server does not let this player create the universe.";
            }
            return true;
        }

        #endregion

        #region From the player

        /// <summary>The admin typed the password and pressed Create.</summary>
        internal static void Ask(string password)
        {
            if (!Holding || CurrentStep != Step.Waiting || string.IsNullOrEmpty(password)) return;
            AdminSystem.Singleton.AdminPassword = password;
            Problem = string.Empty;
            CurrentStep = Step.Asking;
            SendClaim(true);
        }

        private static void OpenMenu()
        {
            CurrentStep = Step.Choosing;
            try
            {
                var mode = MainSystem.Singleton.ConvertGameMode(SettingsSystem.ServerSettings.GameMode);
                _menu = DifficultyOptionsMenu.Create(mode, StartValues(mode), true, OnMenuClosed);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] KSP's settings window did not open: {e}");
                CancelChoosing("KSP's settings window did not open; KSP.log says why.");
            }
        }

        // The server's own settings, or those of the last attempt. A copy: the window changes what it is given.
        private static GameParameters StartValues(Game.Modes mode)
        {
            var game = NewGame(mode, UniverseDifficulty.Copy(SettingsSystem.ServerSettings.ServerParameters));
            MainSystem.Singleton.SetAdvancedParams(game);
            MainSystem.Singleton.SetCommNetParams(game);
            UniverseDifficulty.Apply(game);
            if (_draft != null) UniverseDifficulty.Load(game, _draft, out _);
            return game.Parameters;
        }

        private static Game NewGame(Game.Modes mode, GameParameters parameters) =>
            new Game { Mode = mode, Parameters = parameters, additionalSystems = new ConfigNode(), flightState = new FlightState() };

        private static void OnMenuClosed(GameParameters parameters, bool accepted)
        {
            _menu = null;
            if (!Holding || CurrentStep != Step.Choosing) return;   // disconnected meanwhile

            if (!accepted || parameters == null)
            {
                CancelChoosing(string.Empty);
                return;
            }

            try
            {
                Send(parameters);
                CurrentStep = Step.Creating;
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] The new universe was not sent: {e}");
                CancelChoosing("The new universe could not be sent; KSP.log says why.");
            }
        }

        private static void CancelChoosing(string problem)
        {
            CurrentStep = Step.Waiting;
            Creator = string.Empty;
            Problem = problem;
            SendClaim(false);
        }

        private static void CloseMenu()
        {
            var menu = _menu;
            _menu = null;
            if (menu == null) return;
            try
            {
                // Private in KSP. It also takes the window's input lock away, so the main menu can be used again.
                HarmonyLib.AccessTools.Method(typeof(DifficultyOptionsMenu), "Dismiss").Invoke(menu, new object[] { false });
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] KSP's settings window did not close: {e}");
            }
        }

        #endregion

        #region Sending

        private static void SendClaim(bool claim)
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<AdminUniverseClaimMsgData>();
            msgData.AdminPassword = AdminSystem.Singleton.AdminPassword;
            msgData.Claim = claim;
            AdminSystem.Singleton.MessageSender.SendMessage(msgData);
        }

        private static void Send(GameParameters parameters)
        {
            var node = new ConfigNode("PARAMETERS");
            parameters.Save(node);
            _draft = node.ToString();

            var crew = FirstCrew(MainSystem.Singleton.ConvertGameMode(SettingsSystem.ServerSettings.GameMode), parameters);
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<AdminUniverseCreateMsgData>();
            msgData.AdminPassword = AdminSystem.Singleton.AdminPassword;
            msgData.GameParametersNode = _draft;
            msgData.StartingFunds = parameters.Career.StartingFunds;
            msgData.StartingScience = parameters.Career.StartingScience;
            msgData.StartingReputation = parameters.Career.StartingReputation;
            msgData.Kerbals = crew;
            msgData.KerbalsCount = crew.Length;
            AdminSystem.Singleton.MessageSender.SendMessage(msgData);
            LunaLog.Log($"[LMP]: [PiMP] New universe sent to the server: {node.CountNodes} settings tab(s), funds {msgData.StartingFunds}, {crew.Length} kerbals");
        }

        /// <summary>
        /// The four kerbals KSP gives a new game, with KerbalRenamer's names if it is installed. They need a current
        /// game with the chosen settings: KerbalRenamer reads its options there, and KSP renames a kerbal only in
        /// that game's roster. On any trouble none are sent, and the server keeps its own four.
        /// </summary>
        private static KerbalInfo[] FirstCrew(Game.Modes mode, GameParameters parameters)
        {
            var before = HighLogic.CurrentGame;
            try
            {
                var game = NewGame(mode, parameters);
                HighLogic.CurrentGame = game;
                game.CrewRoster = KerbalRoster.GenerateInitialCrewRoster(mode);

                var crew = new List<ProtoCrewMember>();
                for (var i = 0; i < game.CrewRoster.Count; i++) crew.Add(game.CrewRoster[i]);
                KerbalRenamer_OnKerbalAdded.RenameFirstCrew(crew);

                var result = new List<KerbalInfo>();
                foreach (var kerbal in crew)
                {
                    var node = new ConfigNode();
                    kerbal.Save(node);
                    var bytes = node.Serialize();
                    result.Add(new KerbalInfo { KerbalName = kerbal.name, KerbalData = bytes, NumBytes = bytes.Length });
                    LunaLog.Log($"[LMP]: [PiMP] First crew: {kerbal.name}, {kerbal.trait}");
                }
                return result.ToArray();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] Could not make the first crew, the server's own four stay: {e}");
                return new KerbalInfo[0];
            }
            finally
            {
                HighLogic.CurrentGame = before;
            }
        }

        #endregion
    }
}
