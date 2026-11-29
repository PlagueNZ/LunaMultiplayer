using LmpClient.Systems.SettingsSys;
using System;

namespace LmpClient.Pimp
{
    /// <summary>
    /// PiMP universe difficulty, game side (30 Nov 2026; Documents/plans/2026-11-30_Universe_difficulty_settings.md
    /// in the PiMP repo, stage S1). LMP builds a new game on every join and sets only its fixed list of stock
    /// settings, so every mod's difficulty tab started from that mod's defaults. When the server has a
    /// Universe/GameParameters.cfg (KSP's whole PARAMETERS node), it is loaded into the new game here, after
    /// LMP's own settings, so it wins over them.
    ///
    /// GameParameters.Load only touches the tabs the node has: a tab whose mod this game does not have is
    /// skipped by KSP (LoadCustomNode matches by class name), and a tab the node lacks keeps what LMP set.
    /// No mod is named here: any mod's tab goes through. Quick-load stays off, as LMP forces
    /// (SettingsMessageHandler). Never stops a join: a bad file is logged and LMP's settings stand.
    /// </summary>
    internal static class PimpGameParameters
    {
        public static void Apply(Game game)
        {
            var settings = SettingsSystem.ServerSettings;
            if (game == null || !settings.GameParametersSet || string.IsNullOrEmpty(settings.GameParametersNode)) return;
            try
            {
                var root = ConfigNode.Parse(settings.GameParametersNode);
                var node = root != null && root.HasNode("PARAMETERS") ? root.GetNode("PARAMETERS") : root;
                if (node == null || (node.CountNodes == 0 && node.CountValues == 0))
                {
                    LunaLog.LogError("[LMP]: [PiMP] Universe difficulty: the server's file has no PARAMETERS; LMP's settings stand");
                    return;
                }

                game.Parameters.Load(node);
                game.Parameters.Flight.CanQuickLoad = false;
                LunaLog.Log($"[LMP]: [PiMP] Universe difficulty applied from the server: {node.CountNodes} tab(s), preset {game.Parameters.preset}");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: [PiMP] Universe difficulty not applied: {e.Message}; LMP's settings stand");
            }
        }
    }
}
