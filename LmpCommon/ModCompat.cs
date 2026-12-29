using LmpCommon.Enums;
using System;
using System.Collections.Generic;

namespace LmpCommon
{
    /// <summary>PiMP (pimp.40): the launch site a player last used on one server. Kept in the player's own settings.</summary>
    [Serializable]
    public class LaunchSiteChoice
    {
        public string Server { get; set; } = "";
        public string Site { get; set; } = "";
    }

    /// <summary>
    /// PiMP (pimp.40, 30 Dec 2026): the rules LMP applies to KerbalRenamer and KSCSwitcher, so that the
    /// versions on CKAN work and nobody needs a patched DLL. No KSP types here, so they can be tested.
    /// </summary>
    public static class ModCompat
    {
        /// <summary>
        /// Whether KerbalRenamer has to leave a kerbal alone. The server owns the names: a kerbal it sent
        /// keeps its name in every game. Applicants this game makes itself are renamed before they are first sent.
        /// </summary>
        public static bool KeepsKerbalName(ClientState state, bool sentByServer, bool isApplicant)
        {
            return state > ClientState.Disconnected && (sentByServer || !isApplicant);
        }

        /// <summary>The site last used on this server, or an empty string.</summary>
        public static string GetLaunchSite(List<LaunchSiteChoice> choices, string server)
        {
            var choice = Find(choices, server);
            return choice?.Site ?? "";
        }

        /// <summary>Keeps the site for this server. True when that changed anything, so the settings must be saved.</summary>
        public static bool SetLaunchSite(List<LaunchSiteChoice> choices, string server, string site)
        {
            if (choices == null || string.IsNullOrEmpty(server) || string.IsNullOrEmpty(site)) return false;

            var choice = Find(choices, server);
            if (choice == null)
            {
                choices.Add(new LaunchSiteChoice { Server = server, Site = site });
                return true;
            }

            if (choice.Site == site) return false;
            choice.Site = site;
            return true;
        }

        private static LaunchSiteChoice Find(List<LaunchSiteChoice> choices, string server)
        {
            if (choices == null || string.IsNullOrEmpty(server)) return null;
            return choices.Find(c => c != null && string.Equals(c.Server, server, StringComparison.OrdinalIgnoreCase));
        }
    }
}
