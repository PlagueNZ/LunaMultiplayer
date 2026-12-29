using Contracts;
using HarmonyLib;
using LmpCommon.Enums;
using System;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// PiMP (pimp.44): reading a contract from a save never costs the player anything.
    ///
    /// Contract Configurator catches what goes wrong in <c>ConfiguredContract.OnLoad</c> and sets the contract to
    /// Failed. KSP then takes the contract's failure penalty, funds and reputation, although nobody failed anything:
    /// a contract whose definition or mod is gone would cost that at every join.
    /// </summary>
    [HarmonyPatch(typeof(Contract))]
    [HarmonyPatch("Load")]
    [HarmonyPatch(new[] { typeof(Contract), typeof(ConfigNode) })]
    public class Contract_Load
    {
        /// <summary>How many contracts are being read right now. KSP reads them on its main thread only.</summary>
        internal static int Reading { get; private set; }

        [HarmonyPrefix]
        private static void Prefix() => Reading++;

        /// <summary>A finalizer runs also when the contract could not be read at all.</summary>
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            Reading--;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Contract))]
    [HarmonyPatch("PenalizeFailure")]
    public class Contract_PenalizeFailure
    {
        [HarmonyPrefix]
        private static bool Prefix(Contract __instance)
        {
            if (Contract_Load.Reading <= 0 || MainSystem.NetworkState < ClientState.Connected) return true;

            LunaLog.LogWarning($"[LMP]: [PiMP] Contract {__instance.ContractGuid} could not be read. Its failure penalty " +
                               $"({__instance.FundsFailure} funds, {__instance.ReputationFailure} reputation) is not taken.");
            return false;
        }
    }
}
