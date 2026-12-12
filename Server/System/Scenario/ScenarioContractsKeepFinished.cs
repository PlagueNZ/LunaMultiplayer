using LunaConfigNode.CfgNode;
using System.Collections.Generic;
using System.Linq;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// PiMP (12 Dec 2026): a game's whole ContractSystem scenario never erases the server's finished contracts.
        ///
        /// Games send the whole ContractSystem scenario when a contract changes
        /// (ShareContractsSystem.ScheduleContractSystemScenarioSend -> SendScenarioModuleImmediate, which does not
        /// consult IgnoredScenarios.IgnoreSend), and <see cref="RawConfigNodeInsertOrUpdate"/> stored it as is. A game
        /// whose own list lacked finished contracts therefore wiped the archive: up to client pimp.27 the join-time
        /// part check (ScenarioSystem.StripContractSectionWithMissingParts) dropped every CONTRACT_FINISHED child of
        /// CONTRACTS, so on lmp-hardcore the first contract completed after a join replaced the server's four finished
        /// contracts with one (Jacob, 12 Dec).
        ///
        /// Finished contracts are terminal, so the merge keeps every finished contract the server already has: one the
        /// incoming scenario lacks is added, and one the incoming scenario holds as still active or offered is replaced
        /// by the finished copy. Everything else comes from the incoming scenario (it is the newer view of offered and
        /// active contracts). The incoming CONTRACTS parent is normalised first, as on load
        /// (<see cref="MigrateContractsScenario"/>). Returns how many finished contracts were kept.
        /// </summary>
        internal static int KeepFinishedContracts(ConfigNode existingScenario, ConfigNode incomingScenario)
        {
            if (existingScenario == null || incomingScenario == null) return 0;

            var existingParent = existingScenario.GetNode(ContractsParentNodeName)?.Value;
            if (existingParent == null) return 0;
            var existingFinished = existingParent.GetAllNodes()
                .Where(n => n.Name == FinishedContractNodeName && !string.IsNullOrEmpty(n.GetValue("guid")?.Value))
                .ToList();
            if (existingFinished.Count == 0) return 0;

            MigrateContractsScenario(incomingScenario);
            var incomingParent = incomingScenario.GetNode(ContractsParentNodeName)?.Value;
            if (incomingParent == null) return 0;

            var incomingContracts = incomingParent.GetAllNodes().Where(IsContractChild).ToList();
            var finishedInIncoming = new HashSet<string>(incomingContracts
                .Where(n => n.Name == FinishedContractNodeName)
                .Select(n => n.GetValue("guid")?.Value)
                .Where(g => !string.IsNullOrEmpty(g)));
            var kept = existingFinished.Count(n => !finishedInIncoming.Contains(n.GetValue("guid").Value));
            if (kept == 0) return 0;

            // Incoming first so it wins between two finished copies; SelectWinnersByGuid prefers finished over active.
            var candidates = new List<ConfigNode>(incomingContracts);
            candidates.AddRange(existingFinished);
            var nonContractChildren = CollectNonContractChildren(incomingParent);
            RebuildContractsParent(incomingParent, nonContractChildren, SelectWinnersByGuid(candidates));
            return kept;
        }
    }
}
