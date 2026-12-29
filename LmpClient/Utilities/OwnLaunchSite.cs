using HarmonyLib;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpCommon;
using LmpCommon.Enums;
using System;
using System.Reflection;

namespace LmpClient.Utilities
{
    /// <summary>
    /// PiMP (pimp.40, 30 Dec 2026): each player's own launch site with KSCSwitcher. The mod keeps one "last
    /// launch site" in the save (scenario LastKSC). Shared through the server, everybody started at the site
    /// the last player used. It also adds an empty LastKSC to every new game, LMP's blank one too, so the
    /// server's copy came second and was not read. Now LastKSC is not shared (IgnoredScenarios): the site is
    /// kept in this install's LMP settings, per server, and the game starts with one LastKSC that holds it.
    /// It counts for one universe only (pimp.43): a new one starts at KSCSwitcher's default, with Sol Cape Canaveral.
    /// Before, players needed a KSCSwitcher made for LMP.
    /// </summary>
    internal static class OwnLaunchSite
    {
        private const string Scenario = "LastKSC";

        private static bool _looked;
        private static FieldInfo _loader;     // regexKSP.KSCLoader.instance (static)
        private static FieldInfo _sites;      // KSCLoader.Sites
        private static FieldInfo _lastSite;   // KSCSiteManager.lastSite

        private static bool Installed
        {
            get
            {
                if (_looked) return _lastSite != null;
                _looked = true;

                var loaderType = AccessTools.TypeByName("regexKSP.KSCLoader");
                if (loaderType == null) return false;

                _loader = AccessTools.Field(loaderType, "instance");
                _sites = AccessTools.Field(loaderType, "Sites");
                _lastSite = _loader == null || _sites == null ? null : AccessTools.Field(_sites.FieldType, "lastSite");
                if (_lastSite == null) LunaLog.LogWarning("[LMP]: [PiMP] KSCSwitcher looks different, launch sites are not kept.");
                return _lastSite != null;
            }
        }

        private static string Universe => ModCompat.UniverseKey(TimeSyncSystem.ServerStartTime);

        /// <summary>At a join, before the game starts: one LastKSC with this player's site for this universe.</summary>
        public static void PutIntoGame(Game game)
        {
            try
            {
                if (!Installed || game?.scenarios == null) return;

                var site = ModCompat.GetLaunchSite(SettingsSystem.CurrentSettings.LaunchSites, NetworkConnection.ServerAddress, Universe);
                var node = new ConfigNode("SCENARIO");
                node.AddValue("name", Scenario);
                node.AddValue("scene", ((int)GameScenes.TRACKSTATION).ToString());
                if (site.Length > 0) node.AddValue("LastLaunchSite", site);
                var own = new ProtoScenarioModule(node);

                game.scenarios.RemoveAll(s => s.moduleName == Scenario);
                game.scenarios.Add(own);
                LunaLog.Log($"[LMP]: [PiMP] Launch site: {(site.Length > 0 ? site : "KSCSwitcher's default")}");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] Launch site not set: {e}");
            }
        }

        /// <summary>While playing: keeps the site in use. KSCSwitcher sets lastSite each time it moves the space center.</summary>
        public static void Remember()
        {
            try
            {
                // Until a game scene has loaded, lastSite can still be that of the save or server played before.
                if (MainSystem.NetworkState < ClientState.Running || !HighLogic.LoadedSceneIsGame || !Installed) return;

                var loader = _loader.GetValue(null);
                var sites = loader == null ? null : _sites.GetValue(loader);
                if (sites == null) return;

                if (ModCompat.SetLaunchSite(SettingsSystem.CurrentSettings.LaunchSites, NetworkConnection.ServerAddress, Universe,
                    _lastSite.GetValue(sites) as string))
                    SettingsSystem.SaveSettings();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] Launch site not kept: {e.Message}");
            }
        }
    }
}
