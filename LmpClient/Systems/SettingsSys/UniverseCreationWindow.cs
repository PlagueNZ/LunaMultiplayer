using LmpClient.Network;
using LmpClient.Systems.Admin;
using LmpCommon.Enums;
using UnityEngine;

namespace LmpClient.Systems.SettingsSys
{
    /// <summary>
    /// PiMP (pimp.41): what a player sees at the main menu while the server's universe waits to be created
    /// (<see cref="UniverseCreation"/>). An admin types the password here; anybody else leaves it open and joins
    /// when it is done. IMGUI for the masked password, as UniverseDifficultyPopup. Hidden while the new-game
    /// window is open, and gone when the waiting ends.
    /// </summary>
    internal class UniverseCreationWindow : MonoBehaviour
    {
        private static UniverseCreationWindow _open;
        private string _password = string.Empty;
        private Rect _rect = new Rect(Screen.width / 2f - 230f, Screen.height / 2f - 100f, 460f, 120f);

        internal static void Open()
        {
            if (_open != null) return;
            _open = new GameObject("UniverseCreationWindow").AddComponent<UniverseCreationWindow>();
            DontDestroyOnLoad(_open.gameObject);
            _open._password = AdminSystem.Singleton.AdminPassword ?? string.Empty;
        }

        private void Update()
        {
            // Also after a disconnect from any side: that ends the waiting, its input lock and KSP's window.
            if (UniverseCreation.Holding && MainSystem.NetworkState <= ClientState.Disconnected) UniverseCreation.End();
            if (UniverseCreation.Holding) return;
            _open = null;
            Destroy(gameObject);
        }

        private void OnGUI()
        {
            if (!UniverseCreation.Holding || UniverseCreation.CurrentStep == UniverseCreation.Step.Choosing) return;
            GUI.skin = HighLogic.Skin;
            _rect = GUILayout.Window(GetInstanceID(), _rect, Draw, "New universe");
        }

        private void Draw(int id)
        {
            switch (UniverseCreation.CurrentStep)
            {
                case UniverseCreation.Step.Asking:
                    GUILayout.Label("Asking the server...");
                    break;
                case UniverseCreation.Step.Creating:
                    GUILayout.Label("Creating the universe...");
                    break;
                default:
                    DrawWaiting();
                    break;
            }

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Disconnect")) NetworkConnection.Disconnect("Did not wait for the universe to be created");
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        private void DrawWaiting()
        {
            if (UniverseCreation.Creator.Length > 0)
            {
                GUILayout.Label($"{UniverseCreation.Creator} is creating this server's universe. You join as soon as it is ready.");
                return;
            }

            if (!UniverseCreation.MayCreate)
            {
                GUILayout.Label("This server's universe has not been created yet. Waiting for an admin to create it; you join as soon as it is ready.");
                return;
            }

            GUILayout.Label("This server's universe has not been created yet. With the admin password you can create it now: " +
                            "you choose the game type, the flag and every setting, mods' included, as for a new game. " +
                            "Not an admin? Leave this open; you join as soon as it is ready.");
            if (UniverseCreation.Problem.Length > 0)
            {
                var colour = GUI.contentColor;
                GUI.contentColor = new Color(1f, 0.7f, 0.2f);
                GUILayout.Label(UniverseCreation.Problem);
                GUI.contentColor = colour;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Admin password", GUILayout.Width(120f));
            _password = GUILayout.PasswordField(_password, '*', 64);
            GUI.enabled = !string.IsNullOrEmpty(_password);
            if (GUILayout.Button("Create universe", GUILayout.Width(130f))) UniverseCreation.Ask(_password);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }
    }
}
