using LmpCommon.Message.Data.Vessel;
using System;
using System.Collections.Concurrent;
using System.Globalization;

namespace Server.System.Vessel
{
    /// <summary>
    /// We try to avoid working with protovessels as much as possible as they can be huge files.
    /// This class patches the vessel file with the information messages we receive about a position and other vessel properties.
    /// This way we send the whole vessel definition only when there are parts that have changed 
    /// </summary>
    public partial class VesselDataUpdater
    {
        /// <summary>
        /// Update the vessel files with resource data max at a 2,5 seconds interval
        /// </summary>
        private const int FileResourcesUpdateIntervalMs = 2500;

        /// <summary>
        /// Avoid updating the vessel files so often as otherwise the server will lag a lot!
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, DateTime> LastResourcesUpdateDictionary = new ConcurrentDictionary<Guid, DateTime>();


        /// <summary>
        /// We received a resource information from a player
        /// Then we rewrite the vesselproto with that last information so players that connect later received an update vesselproto
        /// </summary>
        public static void WriteResourceDataToFile(VesselBaseMsgData message, string sender)
        {
            if (!(message is VesselResourceMsgData msgData)) return;
            if (VesselContext.RemovedVessels.ContainsKey(msgData.VesselId)) return;

            // PiMP (1 Jan 2027): the craft being flown sends every 2,5 s, so one may be skipped. A craft in the background
            // (PiMP's bridge, SupplyKeeper) sends about once a minute and once more as its game leaves: each of those counts.
            if (LockSystem.LockQuery.ControlLockBelongsToPlayer(msgData.VesselId, sender))
            {
                if (LastResourcesUpdateDictionary.TryGetValue(msgData.VesselId, out var lastUpdated) && (DateTime.Now - lastUpdated).TotalMilliseconds <= FileResourcesUpdateIntervalMs) return;
                LastResourcesUpdateDictionary.AddOrUpdate(msgData.VesselId, DateTime.Now, (key, existingVal) => DateTime.Now);
            }

            lock (Semaphore.GetOrAdd(msgData.VesselId, new object()))
            {
                if (VesselStoreSystem.CurrentVessels.TryGetValue(msgData.VesselId, out var vessel))
                    WriteResources(vessel, msgData.Resources, msgData.ResourcesCount);
            }
        }

        /// <summary>
        /// PiMP: only the first <paramref name="count"/> entries belong to the message, the array can be longer. A part or a resource
        /// the server does not have is passed over; before, it threw and the rest of the craft was lost with it.
        /// </summary>
        internal static void WriteResources(Classes.Vessel vessel, VesselResourceInfo[] resources, int count)
        {
            for (var i = 0; i < count && i < resources.Length; i++)
            {
                var resource = resources[i];
                if (resource?.ResourceName == null || double.IsNaN(resource.Amount) || double.IsInfinity(resource.Amount)) continue;

                var node = vessel.Parts.GetSingle(resource.PartFlightId)?.Value?.Resources.GetSingle(resource.ResourceName)?.Value;
                if (node == null) continue;

                node.UpdateValue("amount", resource.Amount.ToString(CultureInfo.InvariantCulture));
                node.UpdateValue("flowState", resource.FlowState.ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}
