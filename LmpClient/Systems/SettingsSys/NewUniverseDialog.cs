using KSP.Localization;
using KSP.UI;
using LmpClient.Systems.Flag;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Systems.SettingsSys
{
    /// <summary>
    /// PiMP 0.31.0-pimp.42 (30 Dec 2026, Jacob: "let me choose types too and flag but leave name read-only"): KSP's own
    /// "Start New Game" window for the server's new universe, between the admin password and creating it. Built from
    /// the same parts, texts and pictures as KSP's (MainMenu.CreateNewGameDialog), with the difficulty settings behind
    /// the same button. Two differences: the name cannot be changed, as LMP keeps every server's game in one save; and
    /// the settings of each game type are kept while the admin looks at another.
    ///
    /// The flag is this player's own, as everywhere in LMP: each player has one, chosen here or at the flag pole.
    /// </summary>
    internal class NewUniverseDialog
    {
        internal const string SaveName = "LunaMultiplayer";
        private const string DefaultFlag = "Squad/Flags/default";

        private readonly Func<Game.Modes, GameParameters> _startValues;
        private readonly Action _onCreate;
        private readonly Action _onCancel;
        private readonly Dictionary<Game.Modes, GameParameters> _settings = new Dictionary<Game.Modes, GameParameters>();

        private PopupDialog _dialog;
        private DifficultyOptionsMenu _menu;
        private bool _open;

        internal Game.Modes Mode { get; private set; }
        internal string FlagUrl { get; private set; }

        /// <summary>The settings of the chosen type: as the admin left them, or its start values.</summary>
        internal GameParameters Parameters
        {
            get
            {
                if (!_settings.TryGetValue(Mode, out var parameters)) _settings[Mode] = parameters = _startValues(Mode);
                return parameters;
            }
        }

        internal NewUniverseDialog(Game.Modes mode, string flagUrl, Func<Game.Modes, GameParameters> startValues, Action onCreate, Action onCancel)
        {
            Mode = mode;
            FlagUrl = !string.IsNullOrEmpty(flagUrl) && FlagSystem.Singleton.FlagExists(flagUrl) ? flagUrl : DefaultFlag;
            _startValues = startValues;
            _onCreate = onCreate;
            _onCancel = onCancel;
        }

        internal void Open()
        {
            var menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            var skin = menu != null && menu.guiSkinDef != null ? menu.guiSkinDef.SkinDef : HighLogic.UISkin;

            var name = new DialogGUITextInput(SaveName, false, 32, text => SaveName, 200f, 30f) { OptionInteractableCondition = () => false };
            var flag = new FlagBrowserGUIButton(GameDatabase.Instance.GetTexture(FlagUrl, false), Hide,
                selected => { FlagUrl = selected.textureInfo.name; Show(); }, Show) { flagURL = FlagUrl };

            var content = new List<DialogGUIBase>
            {
                new DialogGUIHorizontalLayout(false, false, 4f, new RectOffset(), TextAnchor.MiddleLeft,
                    new DialogGUIVerticalLayout(
                        new DialogGUIHorizontalLayout(new DialogGUILabel(Localizer.Format("#autoLOC_190689"), true), new DialogGUIFlexibleSpace(), name),
                        new DialogGUIHorizontalLayout(new DialogGUILabel(Localizer.Format("#autoLOC_190702"), true), new DialogGUIFlexibleSpace(),
                            new DialogGUIVerticalLayout(false, true, 0f, new RectOffset(), TextAnchor.UpperLeft,
                                new DialogGUIToggleGroup(
                                    Type(Game.Modes.SANDBOX, "#autoLOC_190706"),
                                    Type(Game.Modes.SCIENCE_SANDBOX, "#autoLOC_190714"),
                                    Type(Game.Modes.CAREER, "#autoLOC_190722"))))),
                    new DialogGUIVerticalLayout(0f, -1f, 8f, new RectOffset(4, 0, 8, 0), TextAnchor.UpperLeft,
                        new DialogGUILabel(Localizer.Format("#autoLOC_190734")), flag))
            };

            if (menu != null)
            {
                content.Add(About(Game.Modes.SANDBOX, menu.sandboxIcon, "#autoLOC_190742", "#autoLOC_190743"));
                content.Add(About(Game.Modes.SCIENCE_SANDBOX, menu.scienceSandboxIcon, "#autoLOC_190750", "#autoLOC_190751"));
                content.Add(About(Game.Modes.CAREER, menu.careerIcon, "#autoLOC_190758", "#autoLOC_190759"));
            }

            content.Add(new DialogGUIHorizontalLayout(false, false, 8f, new RectOffset(0, 0, 0, 0), TextAnchor.MiddleLeft,
                new DialogGUIButton(() => Localizer.Format("#autoLOC_190762", GameParameters.GetPresetColorHex(Parameters.preset), Parameters.preset.displayDescription()),
                    OpenSettings, 180f, -1f, false),
                new DialogGUIFlexibleSpace(),
                new DialogGUIButton(Localizer.Format("#autoLOC_190768"), Cancel, 80f, -1f, false),
                new DialogGUIButton("Create", Create, 80f, -1f, false)));

            _open = true;
            _dialog = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new MultiOptionDialog("LmpNewUniverse", "", "New universe", skin, new Rect(0.5f, 0.5f, 500f, 150f), content.ToArray()), false, skin);
            _dialog.OnDismiss = Cancel;   // Escape
        }

        /// <summary>Everything this opened goes, without telling anybody. KSP's own windows on top of it first.</summary>
        internal void Close()
        {
            _open = false;

            var menu = _menu;
            _menu = null;
            // Private in KSP. It also takes the window's input lock away, so the main menu can be used again.
            if (menu != null) Try(() => HarmonyLib.AccessTools.Method(typeof(DifficultyOptionsMenu), "Dismiss").Invoke(menu, new object[] { false }));

            foreach (var browser in UnityEngine.Object.FindObjectsOfType<FlagBrowser>())
                Try(browser.Dismiss);

            var dialog = _dialog;
            _dialog = null;
            if (dialog != null) Try(dialog.Dismiss);
        }

        private DialogGUIToggle Type(Game.Modes mode, string text) =>
            new DialogGUIToggle(Mode == mode, Localizer.Format(text), on => { if (on) Mode = mode; }, 200f, 30f);

        private DialogGUIBox About(Game.Modes mode, Texture icon, string title, string text) =>
            new DialogGUIBox("", -1f, 100f, () => Mode == mode,
                new DialogGUIHorizontalLayout(false, false, 2f, new RectOffset(8, 8, 8, 8), TextAnchor.MiddleLeft,
                    new DialogGUIImage(new Vector2(96f, 96f), Vector2.zero, Color.white, icon),
                    new DialogGUILabel(Localizer.Format(title) + "\n\n" + Localizer.Format(text), true, true)));

        private void OpenSettings()
        {
            if (!_open || _menu != null) return;
            var mode = Mode;
            try
            {
                _menu = DifficultyOptionsMenu.Create(mode, Parameters, true, (parameters, accepted) =>
                {
                    _menu = null;
                    // Cancelled: KSP hands back a copy from before it was opened.
                    if (parameters != null) _settings[mode] = parameters;
                    Show();
                });
                Hide();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] KSP's settings window did not open: {e}");
                LunaScreenMsg.PostScreenMessage("KSP's settings window did not open; KSP.log says why", 8f, ScreenMessageStyle.UPPER_CENTER);
                Show();
            }
        }

        private void Create()
        {
            if (!_open) return;
            Close();
            _onCreate();
        }

        private void Cancel()
        {
            if (!_open) return;
            Close();
            _onCancel();
        }

        private void Hide() => SetActive(false);
        private void Show() => SetActive(true);

        private void SetActive(bool active)
        {
            if (_open && _dialog != null) _dialog.gameObject.SetActive(active);
        }

        private static void Try(Action action)
        {
            try { action(); }
            catch (Exception e) { LunaLog.LogError($"[LMP]: [PiMP] A window of the new universe did not close: {e}"); }
        }
    }
}
