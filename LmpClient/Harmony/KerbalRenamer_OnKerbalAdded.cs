using LmpClient.Systems.KerbalSys;
using LmpCommon;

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
        // __0: KerbalRenamer.OnKerbalAdded(ProtoCrewMember kerbal).
        internal static bool Prefix(ProtoCrewMember __0)
        {
            if (__0 == null) return true;

            return !ModCompat.KeepsKerbalName(MainSystem.NetworkState, KerbalSystem.AddingServerKerbal,
                __0.type == ProtoCrewMember.KerbalType.Applicant);
        }
    }
}
