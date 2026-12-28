using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Concurrent;
using System.Text;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        #region Semaphore

        /// <summary>
        /// To not overwrite our own data we use a lock
        /// </summary>
        private static readonly ConcurrentDictionary<string, object> Semaphore = new ConcurrentDictionary<string, object>();

        #endregion

        /// <summary>
        /// Creates a ConfigNode from raw bytes, stripping the outer { } braces that KSP's
        /// ConfigNode.WriteNode() adds. LunaConfigNode's parser wraps braced content in an
        /// unnamed child node, which causes GetValue() on the root to return null.
        /// </summary>
        private static ConfigNode ParseClientConfigNode(byte[] data, int numBytes, string nodeName)
        {
            var raw = Encoding.UTF8.GetString(data, 0, numBytes);
            var trimmed = raw.Trim();

            // KSP serializes unnamed ConfigNodes as "{\n\tkey = val\n}" — strip the wrapper
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                trimmed = trimmed.Substring(1, trimmed.Length - 2);

            return new ConfigNode(trimmed) { Name = nodeName };
        }

        /// <summary>
        /// Raw updates a scenario in the dictionary, stripping outer { } braces
        /// that KSP's ConfigNode serializer adds (same fix as ParseClientConfigNode).
        /// </summary>
        public static void RawConfigNodeInsertOrUpdate(string scenarioModule, string scenarioAsConfigNode, string sender = null)
        {
            _ = Task.Run(() =>
            {
                var trimmed = scenarioAsConfigNode.Trim();
                if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                    trimmed = trimmed.Substring(1, trimmed.Length - 2);

                var scenario = new ConfigNode(trimmed) { Name = scenarioModule };
                lock (Semaphore.GetOrAdd(scenarioModule, new object()))
                {
                    // PiMP (12 Dec 2026): a whole ContractSystem from a game never erases finished contracts.
                    if (scenarioModule == "ContractSystem" && ScenarioStoreSystem.CurrentScenarios.TryGetValue(scenarioModule, out var existing))
                    {
                        try
                        {
                            var kept = KeepFinishedContracts(existing, scenario);
                            if (kept > 0)
                                LunaLog.Warning($"[PiMP] ContractSystem from a game lacked {kept} finished contract(s) the server has; kept them");
                        }
                        catch (Exception e)
                        {
                            // Nobody awaits this task: without this the game's update is dropped with no trace.
                            LunaLog.Error($"[PiMP] ContractSystem from a game not stored, merging the finished contracts failed: {e}");
                            return;
                        }
                    }
                    string kerbalismNews = null;
                    // PiMP (28 Dec 2026): nor what another player discovered or scanned.
                    if (ScenarioStoreSystem.CurrentScenarios.TryGetValue(scenarioModule, out var stored))
                    {
                        try
                        {
                            var kept = KeepDiscoveries(scenarioModule, stored, scenario);
                            if (scenarioModule == KerbalismJoin.Module && sender != null)
                                kerbalismNews = KerbalismSystem.Join(stored, scenario, sender);
                            if (kept != null)
                                LunaLog.Normal($"[PiMP] {scenarioModule} from a game lacked what the server has; kept it for: {kept}");
                        }
                        catch (Exception e)
                        {
                            LunaLog.Error($"[PiMP] {scenarioModule} from a game not stored, joining it with the server's failed: {e}");
                            return;
                        }
                    }
                    ScenarioStoreSystem.CurrentScenarios.AddOrUpdate(scenarioModule, scenario, (key, existingVal) => scenario);
                    if (kerbalismNews != null) KerbalismSystem.Tell(sender, kerbalismNews);
                }
            });
        }
    }
}
