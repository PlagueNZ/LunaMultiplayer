using HarmonyLib;
using LmpClient.Systems.Warp;
using LmpClient.Systems.ModApi;
using LmpClient.Systems.ManeuverNodeSys;
using LmpClient.Systems.PartCatalogSys;
using LmpClient.Systems.Scenario;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// PiMP (14 Nov 2026): KSP deletes every manoeuvre node when flight ends. See <see cref="NodeTeardown"/>.
    /// </summary>
    [HarmonyPatch(typeof(PatchedConicRenderer))]
    [HarmonyPatch("OnSceneSwitch")]
    public class PatchedConicRenderer_OnSceneSwitch
    {
        [HarmonyPrefix]
        private static void PrefixOnSceneSwitch(PatchedConicRenderer __instance) => NodeTeardown.Begin(__instance);
    }

    [HarmonyPatch(typeof(PatchedConicRenderer))]
    [HarmonyPatch("OnDestroy")]
    public class PatchedConicRenderer_OnDestroy
    {
        // KSP also destroys the renderer when the player switches vessel: then the guard ends with this call.
        [HarmonyPrefix]
        private static void PrefixOnDestroy(PatchedConicRenderer __instance, out bool __state)
        {
            __state = !NodeTeardown.Active;
            NodeTeardown.Begin(__instance);
        }

        [HarmonyFinalizer]
        private static void FinalizerOnDestroy(bool __state)
        {
            if (__state) NodeTeardown.End();
        }
    }
}
