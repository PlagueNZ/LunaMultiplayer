using LmpClient.Network;
using LmpClient.Systems.Admin;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Admin;
using System;
using System.Collections;
using UnityEngine;

namespace LmpClient.Systems.SettingsSys
{
    /// <summary>
    /// PiMP universe difficulty, game side (30 Nov 2026; Documents/plans/2026-11-30_Universe_difficulty_settings.md
    /// in the PiMP repo).
    ///
    /// S1, Apply: LMP builds a new game on every join and sets only its fixed list of stock settings, so every
    /// mod's difficulty tab started from that mod's defaults. When the server has a Universe/GameParameters.cfg
    /// (KSP's whole PARAMETERS node), it is loaded into the new game after LMP's own settings, so it wins over
    /// them. GameParameters.Load only touches the tabs the node has: a tab whose mod this game does not have is
    /// skipped by KSP (LoadCustomNode matches by class name), and a tab the node lacks keeps what LMP set. No
    /// mod is named here: any mod's tab goes through (Jacob, 30 Nov). Quick-load stays off, as LMP forces.
    ///
    /// S2, Offer: on a universe without the file, a server with an admin password offers, once per join at the
    /// space centre, to set it: admins only (Jacob, 30 Nov). The admin types the password, KSP's own difficulty
    /// window opens as for a new game (every tab, new-game-only settings included), and on accept the whole
    /// node goes to the server in an admin message; the server checks the password and saves the file. Skip
    /// leaves the universe on LMP's settings. Never stops a join: failures are logged and LMP's settings stand.
    /// </summary>
    internal static class UniverseDifficulty
    {
        // ---- S1: apply the server's file at join ----

        public static void Apply(Game game)
        {
            var settings = SettingsSystem.ServerSettings;
            if (game == null || !settings.GameParametersSet || string.IsNullOrEmpty(settings.GameParametersNode)) return;
            if (Load(game, settings.GameParametersNode, out var tabs))
                LunaLog.Log($"[LMP]: [PiMP] Universe difficulty applied from the server: {tabs} tab(s), preset {game.Parameters.preset}");
        }

        internal static bool Load(Game game, string text, out int tabs)
        {
            tabs = 0;
            try
            {
                var root = ConfigNode.Parse(text);
                // pimp.22 (1 Dec 2026): pimp.18 to 21 sent "{ PARAMETERS { ... } }" (an unnamed root around the node),
                // which parses as root > unnamed node > PARAMETERS; looking at the top level only, Load then applied
                // the wrapper and nothing changed ("1 tab(s) applied", seen on lmp-main). Files saved that way are
                // still read: PARAMETERS is looked for one level down too.
                var node = FindParameters(root, 2) ?? root;
                if (node == null || (node.CountNodes == 0 && node.CountValues == 0))
                {
                    LunaLog.LogError("[LMP]: [PiMP] Universe difficulty: no PARAMETERS in the server's file; LMP's settings stand");
                    return false;
                }

                game.Parameters.Load(node);
                game.Parameters.Flight.CanQuickLoad = false;
                tabs = node.CountNodes;
                return true;
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] Universe difficulty not applied: {e.Message}; LMP's settings stand");
                return false;
            }
        }

        private static ConfigNode FindParameters(ConfigNode node, int depth)
        {
            if (node == null) return null;
            if (node.HasNode("PARAMETERS")) return node.GetNode("PARAMETERS");
            if (depth <= 0) return null;
            foreach (ConfigNode child in node.nodes)
            {
                var found = FindParameters(child, depth - 1);
                if (found != null) return found;
            }
            return null;
        }

        // ---- S2: an admin sets it on a universe that has none ----

        private static string _pendingNode;   // sent to the server, waiting for its reply

        /// <summary>Called once per join when the game starts (NetworkSystem, ClientState.Starting).</summary>
        public static void OfferAfterJoin()
        {
            _pendingNode = null;
            var settings = SettingsSystem.ServerSettings;
            if (settings.GameParametersSet || !settings.AllowAdmin) return;
            MainSystem.Singleton.StartCoroutine(OfferAtSpaceCentre());
        }

        private static IEnumerator OfferAtSpaceCentre()
        {
            for (var waited = 0; waited < 600; waited++)
            {
                if (MainSystem.NetworkState < ClientState.Starting) yield break;   // disconnected meanwhile
                if (HighLogic.LoadedScene == GameScenes.SPACECENTER && MainSystem.NetworkState >= ClientState.Running) break;
                yield return new WaitForSeconds(1f);
            }
            if (HighLogic.LoadedScene != GameScenes.SPACECENTER) yield break;
            yield return new WaitForSeconds(2f);
            if (SettingsSystem.ServerSettings.GameParametersSet) yield break;
            UniverseDifficultyPopup.Show();
        }

        /// <summary>The admin typed the password and pressed "Set difficulty".</summary>
        internal static void OpenWindow(string password) => OpenWindow(password, true);

        /// <summary>
        /// S3: the admin window's "Universe difficulty" button, in a running universe. KSP's window opens as in a
        /// running single-player game (newGame false), which leaves out the settings mods mark new-game-only.
        /// </summary>
        internal static void OpenWindowMidway() => OpenWindow(AdminSystem.Singleton.AdminPassword, false);

        private static void OpenWindow(string password, bool newGame)
        {
            if (string.IsNullOrEmpty(password)) return;
            AdminSystem.Singleton.AdminPassword = password;
            var game = HighLogic.CurrentGame;
            if (game == null) return;
            // The window edits the object it is given, so it gets a copy: nothing changes in this game until the
            // server has saved it (OnAdminReply, OnChanged). newGame true (S2): every setting, the new-game-only
            // ones included, as when starting a career.
            DifficultyOptionsMenu.Create(game.Mode, Copy(game.Parameters), newGame, (pars, accepted) =>
            {
                if (!accepted || pars == null)
                {
                    LunaScreenMsg.PostScreenMessage("Universe difficulty not set; it stays on the server's defaults", 5f, ScreenMessageStyle.UPPER_CENTER);
                    return;
                }
                Send(pars);
            });
        }

        internal static GameParameters Copy(GameParameters pars)
        {
            var node = new ConfigNode();
            pars.Save(node);
            return new GameParameters(node);
        }

        /// <summary>
        /// S3: the server says an admin changed the universe's difficulty (AdminGameParametersChangedMsgData, sent to
        /// every game online). Applied to the running game as KSP's own pause-menu settings do: the parameters
        /// change and OnGameSettingsApplied fires. A mod that reads a setting only when a game loads sees it at the
        /// next join, hence the note.
        /// </summary>
        internal static void OnChanged(string node, string setBy)
        {
            if (string.IsNullOrEmpty(node)) return;
            SettingsSystem.ServerSettings.GameParametersSet = true;
            SettingsSystem.ServerSettings.GameParametersNode = node;
            if (HighLogic.CurrentGame != null && Load(HighLogic.CurrentGame, node, out var tabs))
            {
                GameEvents.OnGameSettingsApplied.Fire();
                LunaLog.Log($"[LMP]: [PiMP] Universe difficulty changed by {setBy}: {tabs} tab(s) applied");
            }
            LunaScreenMsg.PostScreenMessage($"{setBy} changed the universe difficulty. Some mods only read their settings when a game loads: rejoin if a change does not show.", 8f, ScreenMessageStyle.UPPER_CENTER);
        }

        private static void Send(GameParameters pars)
        {
            try
            {
                var node = new ConfigNode("PARAMETERS");
                pars.Save(node);
                // pimp.22: the node itself ("PARAMETERS { ... }"), as the server's tests have it; it was wrapped in an
                // unnamed root before, which Load did not see through (see Load).
                _pendingNode = node.ToString();

                var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<AdminSetGameParametersMsgData>();
                msgData.AdminPassword = AdminSystem.Singleton.AdminPassword;
                msgData.GameParametersNode = _pendingNode;
                AdminSystem.Singleton.MessageSender.SendMessage(msgData);
                LunaLog.Log($"[LMP]: [PiMP] Universe difficulty sent to the server: {node.CountNodes} tab(s), {_pendingNode.Length} chars");
            }
            catch (Exception e)
            {
                _pendingNode = null;
                LunaLog.LogError($"[LMP]: [PiMP] Universe difficulty not sent: {e.Message}");
            }
        }

        /// <summary>
        /// An admin reply arrived (AdminMessageHandler). Returns true when it answered our difficulty message.
        /// </summary>
        internal static bool OnAdminReply(AdminResponse response)
        {
            if (_pendingNode == null) return false;
            var node = _pendingNode;
            _pendingNode = null;
            switch (response)
            {
                case AdminResponse.Ok:
                    SettingsSystem.ServerSettings.GameParametersSet = true;
                    SettingsSystem.ServerSettings.GameParametersNode = node;
                    if (HighLogic.CurrentGame != null && Load(HighLogic.CurrentGame, node, out _))
                        GameEvents.OnGameSettingsApplied.Fire();
                    LunaScreenMsg.PostScreenMessage("Universe difficulty saved on the server; everyone who joins gets it", 6f, ScreenMessageStyle.UPPER_CENTER);
                    break;
                case AdminResponse.InvalidPassword:
                    AdminSystem.Singleton.AdminPassword = string.Empty;
                    LunaScreenMsg.PostScreenMessage("Wrong admin password: universe difficulty not saved", 6f, ScreenMessageStyle.UPPER_CENTER);
                    UniverseDifficultyPopup.Show();
                    break;
                default:
                    LunaScreenMsg.PostScreenMessage("The server could not save the universe difficulty (see its log)", 6f, ScreenMessageStyle.UPPER_CENTER);
                    break;
            }
            return true;
        }
    }

    /// <summary>
    /// The S2 popup: a small IMGUI window (Unity's GUI.PasswordField masks the password; KSP's own dialog text
    /// input needs TextMeshPro, which this project does not reference). One at a time; closes itself.
    /// </summary>
    internal class UniverseDifficultyPopup : MonoBehaviour
    {
        private static UniverseDifficultyPopup _open;
        private string _password = string.Empty;
        private Rect _rect = new Rect(Screen.width / 2f - 210f, Screen.height / 2f - 90f, 420f, 180f);

        public static void Show()
        {
            if (_open != null) return;
            _open = new GameObject("UniverseDifficultyPopup").AddComponent<UniverseDifficultyPopup>();
            _open._password = AdminSystem.Singleton.AdminPassword ?? string.Empty;
        }

        private void Close()
        {
            _open = null;
            Destroy(gameObject);
        }

        private void OnGUI()
        {
            GUI.skin = HighLogic.Skin;
            _rect = GUILayout.Window(GetInstanceID(), _rect, Draw, "Universe difficulty");
        }

        private void Draw(int id)
        {
            GUILayout.Label("This universe's difficulty has not been set yet. An admin can set it now, " +
                            "every tab including mods' (it is saved on the server for everyone who joins). " +
                            "Anyone else: Skip, and the server's defaults stand.");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Admin password", GUILayout.Width(120f));
            _password = GUILayout.PasswordField(_password, '*', 64);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUI.enabled = !string.IsNullOrEmpty(_password);
            if (GUILayout.Button("Set difficulty"))
            {
                var password = _password;
                Close();
                UniverseDifficulty.OpenWindow(password);
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Skip")) Close();
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }
    }
}
