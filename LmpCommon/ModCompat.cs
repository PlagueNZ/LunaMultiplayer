using LmpCommon.Enums;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace LmpCommon
{
    /// <summary>
    /// PiMP (pimp.40): the launch site a player last used on one server, and in which of its universes (pimp.43).
    /// Kept in the player's own settings.
    /// </summary>
    [Serializable]
    public class LaunchSiteChoice
    {
        public string Server { get; set; } = "";
        public string Universe { get; set; } = "";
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

        /// <summary>
        /// Whether Contract Configurator's ContractPreLoader can read a contract of this type (pimp.44). It reads
        /// every one as its own ConfiguredContract; any other type fails there, and KSP then takes that contract's
        /// failure penalty from the player at each join.
        /// </summary>
        public static bool PreLoaderReads(string contractType)
        {
            return string.Equals(contractType, "ConfiguredContract", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// A universe's name for the player's settings: when it started, to the whole second, because the server's
        /// StartTime.txt keeps no more than that. Empty while the start is not known.
        /// </summary>
        public static string UniverseKey(long startTimeTicks)
        {
            return startTimeTicks <= 0 || startTimeTicks > DateTime.MaxValue.Ticks
                ? "" : new DateTime(startTimeTicks).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The site last used in this universe of this server, or an empty string: a new universe starts at
        /// KSCSwitcher's default (pimp.43), not where the player was in the one before.
        /// </summary>
        public static string GetLaunchSite(List<LaunchSiteChoice> choices, string server, string universe)
        {
            var choice = Find(choices, server);
            return choice == null || string.IsNullOrEmpty(universe) || choice.Universe != universe ? "" : choice.Site ?? "";
        }

        /// <summary>
        /// Keeps the site for this server's universe; one entry for each server. True when that changed anything, so
        /// the settings must be saved.
        /// </summary>
        public static bool SetLaunchSite(List<LaunchSiteChoice> choices, string server, string universe, string site)
        {
            if (choices == null || string.IsNullOrEmpty(server) || string.IsNullOrEmpty(universe) || string.IsNullOrEmpty(site)) return false;

            var choice = Find(choices, server);
            if (choice == null)
            {
                choices.Add(new LaunchSiteChoice { Server = server, Universe = universe, Site = site });
                return true;
            }

            if (choice.Site == site && choice.Universe == universe) return false;
            choice.Site = site;
            choice.Universe = universe;
            return true;
        }

        private static LaunchSiteChoice Find(List<LaunchSiteChoice> choices, string server)
        {
            if (choices == null || string.IsNullOrEmpty(server)) return null;
            return choices.Find(c => c != null && string.Equals(c.Server, server, StringComparison.OrdinalIgnoreCase));
        }
    }
}
