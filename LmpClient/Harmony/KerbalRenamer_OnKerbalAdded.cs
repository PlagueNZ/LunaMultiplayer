using HarmonyLib;
using LmpClient.Systems.KerbalSys;
using LmpCommon;
using System;
using System.Collections.Generic;

namespace LmpClient.Harmony
{
    /// <summary>
    /// PiMP (pimp.40, 30 Dec 2026). KerbalRenamer gives every kerbal added to the roster a new name, and LMP
    /// adds the server's kerbals to a blank game at each join. So every game renamed them differently each
    /// time. This keeps the names the server sent; before, players needed our patched Renamer.dll for it.
    /// Applied by <see cref="LmpClient.Base.HarmonyPatcher"/> when KerbalRenamer is installed.
    /// </summary>
    public static class KerbalRenamer_OnKerbalAdded
    {
        private static bool _renamingFirstCrew;

        // __0: KerbalRenamer.OnKerbalAdded(ProtoCrewMember kerbal).
        internal static bool Prefix(ProtoCrewMember __0)
        {
            if (__0 == null || _renamingFirstCrew) return true;

            return !ModCompat.KeepsKerbalName(MainSystem.NetworkState, KerbalSystem.AddingServerKerbal,
                __0.type == ProtoCrewMember.KerbalType.Applicant);
        }

        /// <summary>
        /// PiMP (pimp.41, 30 Dec 2026): lets KerbalRenamer, if installed, name the first crew of a universe that this
        /// game creates, as it does in a new single-player game. Only here: from then on the server owns the names.
        /// The kerbals must be in HighLogic.CurrentGame's roster, and that game must have the chosen settings.
        /// </summary>
        internal static void RenameFirstCrew(IEnumerable<ProtoCrewMember> crew)
        {
            var renamerType = AccessTools.TypeByName("Renamer.KerbalRenamer");
            if (renamerType == null) return;

            var renamer = AccessTools.Property(renamerType, "Instance")?.GetValue(null, null);
            var onKerbalAdded = AccessTools.Method(renamerType, "OnKerbalAdded", new[] { typeof(ProtoCrewMember) });
            if (renamer == null || onKerbalAdded == null)
            {
                LunaLog.LogWarning("[LMP]: [PiMP] KerbalRenamer cannot be asked for names; the first crew keeps KSP's");
                return;
            }

            // Its option "Preserve Original 4": KerbalRenamer looks at it in its own new-game code, not in OnKerbalAdded.
            var keepOriginals = AccessTools.Property(AccessTools.TypeByName("Renamer.RenamerCustomParams"), "PreserveOriginal4Enabled")?.GetValue(null, null);
            if (keepOriginals is bool keep && keep) return;

            _renamingFirstCrew = true;
            try
            {
                foreach (var kerbal in crew) onKerbalAdded.Invoke(renamer, new object[] { kerbal });
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] KerbalRenamer could not name the first crew: {e}");
            }
            finally
            {
                _renamingFirstCrew = false;
            }
        }
    }
}
