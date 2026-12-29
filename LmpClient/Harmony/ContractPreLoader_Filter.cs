using Contracts;
using LmpCommon;
using LmpCommon.Enums;
using System;
using System.Collections.Generic;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Pre-validates CONTRACT nodes inside the ContractPreLoader scenario before
    /// ContractConfigurator's <c>ContractPreLoader.OnLoad</c> iterates them.
    ///
    /// The problem: LMP injects the server's Offered contract nodes into the
    /// ContractPreLoader scenario so KSPCF can preserve them across GenerateContracts.
    /// Some of those contracts reference parameter types from mods the client does not
    /// have installed. <c>Contract.Load</c> calls <c>ContractSystem.GetParameterType</c>
    /// for each PARAM, which returns null for unknown types. The calling code in
    /// <c>Contract.Load</c> then dereferences that null, throwing a
    /// <c>NullReferenceException</c>.
    ///
    /// ContractConfigurator's ContractPreLoader catches the exception but then
    /// <em>deliberately</em> re-logs it as [EXC] via <c>LoggingUtil.LogException</c>.
    /// That means a finalizer on <c>Contract.Load</c> cannot prevent the [EXC] —
    /// ContractPreLoader's catch block has already run by the time a Harmony finalizer
    /// would see the exception inside the method frame.
    ///
    /// The only reliable fix is to remove the bad CONTRACT nodes from the
    /// ContractPreLoader scenario <em>before</em> <c>ContractPreLoader.OnLoad</c> is
    /// called.  <c>ContractSystem.Instance</c> is available at this point because
    /// ContractSystem (stock KSP) is always instantiated before ContractConfigurator's
    /// ContractPreLoader in the scenario module loading order.
    ///
    /// This class is NOT applied via <c>[HarmonyPatch]</c> attributes because
    /// <c>ContractPreLoader.OnLoad</c> is a virtual override: attribute-driven patches
    /// target the <c>ScenarioModule.OnLoad</c> base-class body, which is never
    /// dispatched through when the instance is a ContractPreLoader.  Instead,
    /// <see cref="HarmonyPatcher.PatchContractPreLoader"/> looks up the type at runtime
    /// and applies <see cref="Prefix"/> imperatively against the concrete override.
    ///
    /// Contracts removed here still go through the normal ContractSystem loading path,
    /// where <see cref="ContractSystem_LoadContract"/> suppresses the resulting
    /// exception, and <see cref="LmpClient.Systems.ShareContracts.ShareContractsEvents"/>
    /// later creates an <see cref="LmpClient.Systems.ShareContracts.LmpUnavailableContract"/>
    /// stub so the player can see which server contracts they are missing.
    /// </summary>
    public static class ContractPreLoader_Filter
    {
        /// <summary>
        /// Harmony prefix applied imperatively to <c>ContractPreLoader.OnLoad(ConfigNode)</c>
        /// by <see cref="HarmonyPatcher.PatchContractPreLoader"/>.
        /// </summary>
        internal static void Prefix(object __instance, ConfigNode node)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            // Guard: ensure ContractSystem has been initialised (it loads before ContractPreLoader).
            var checkParams = ContractSystem.Instance != null;
            if (!checkParams)
                LunaLog.LogWarning("[ContractPreLoader_Filter]: ContractSystem.Instance is null — skipping pre-validation of parameters.");

            FilterContracts(node, checkParams);
        }

        /// <summary>
        /// Removes CONTRACT child nodes from <paramref name="scenarioNode"/> that would
        /// cause <c>Contract.Load</c> to throw (not a CC contract, unknown parameter type or malformed
        /// CC parameter data). All other child nodes are preserved unchanged.
        /// </summary>
        private static void FilterContracts(ConfigNode scenarioNode, bool checkParams)
        {
            // Snapshot child nodes before we modify the parent.
            var snapshot = new List<ConfigNode>(scenarioNode.nodes.Count);
            foreach (ConfigNode child in scenarioNode.nodes)
                snapshot.Add(child);

            var toKeep = new List<ConfigNode>(snapshot.Count);
            var removedCount = 0;

            foreach (var child in snapshot)
            {
                if (string.Equals(child.name, "CONTRACT", StringComparison.OrdinalIgnoreCase))
                {
                    var isCC = ModCompat.PreLoaderReads(child.GetValue("type"));

                    // PiMP (pimp.44): older clients put KSP's own contracts in here as well. Those stay in ContractSystem.
                    if (!isCC)
                    {
                        LunaLog.Log($"[LMP]: ContractPreLoader — contract {child.GetValue("guid")} ({child.GetValue("type")}) isn't one of Contract Configurator's, left out.");
                        removedCount++;
                        continue;
                    }

                    var reason = checkParams ? FindFirstInvalidParam(child, true) : null;
                    if (reason != null)
                    {
                        var guid = child.GetValue("guid") ?? "unknown";
                        var type = child.GetValue("type") ?? "unknown";
                        LunaLog.LogWarning(
                            $"[LMP]: ContractPreLoader — skipping contract {guid} (type: {type}): {reason}. " +
                            $"An unavailability stub will be shown in Mission Control.");
                        removedCount++;
                        continue;
                    }
                }

                toKeep.Add(child);
            }

            if (removedCount == 0) return;

            scenarioNode.ClearNodes();
            foreach (var keep in toKeep)
                scenarioNode.AddNode(keep);

            LunaLog.Log($"[ContractPreLoader_Filter]: Removed {removedCount} contract(s) it cannot read from ContractPreLoader scenario.");
        }

        /// <summary>
        /// Recursively searches PARAM sub-nodes for the first parameter that would cause
        /// <c>Contract.Load</c> to throw. Returns a human-readable reason string, or
        /// <c>null</c> if all parameters look valid.
        ///
        /// Detects two failure modes:
        /// <list type="bullet">
        ///   <item>Unknown type — <c>ContractSystem.GetParameterType</c> returns null,
        ///         causing a <c>NullReferenceException</c>.</item>
        ///   <item>Missing required body field — a CC PARAM has body-context keys
        ///         (e.g. <c>coverage</c>, <c>scanType</c>) but no body-target key
        ///         (e.g. <c>targetBody</c>), which causes CC's
        ///         <c>ConfigNodeUtil.ParseValue&lt;CelestialBody&gt;</c> to throw
        ///         <c>ArgumentException</c> and show an in-game popup.</item>
        /// </list>
        /// </summary>
        private static string FindFirstInvalidParam(ConfigNode node, bool isCC)
        {
            foreach (ConfigNode child in node.nodes)
            {
                if (!string.Equals(child.name, "PARAM", StringComparison.OrdinalIgnoreCase))
                    continue;

                var typeName = child.GetValue("name");

                // Check 1: unknown parameter type (ContractSystem.GetParameterType is static).
                if (!string.IsNullOrEmpty(typeName) && ContractSystem.GetParameterType(typeName) == null)
                    return $"parameter type '{typeName}' is not installed on this client";

                // Check 2: CC PARAM with body-context field but no body-target field.
                if (isCC && LmpClient.Systems.Scenario.ScenarioSystem.LacksRequiredBody(child))
                    return $"CC parameter '{typeName}' is missing its required body target (targetBody)";

                // Recurse into nested PARAM nodes.
                var nested = FindFirstInvalidParam(child, isCC);
                if (nested != null) return nested;
            }

            return null;
        }
    }
}
