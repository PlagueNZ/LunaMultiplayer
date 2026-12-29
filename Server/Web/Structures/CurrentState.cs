using Server.Context;
using Server.System;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.Web.Structures
{
    public class CurrentState
    {
        public DateTime StartTime { get; set; }
        /// <summary>
        /// PiMP (pimp.42): the universe has not been created yet (UniverseCreation), and who is creating it now. Its
        /// clock stands at 0 then, and StartTime means nothing.
        /// </summary>
        public bool UniverseWaiting { get; set; }
        public string UniverseCreator { get; set; } = string.Empty;
        public List<string> CurrentPlayers { get; } = new List<string>();
        public List<PlayerStatusInfo> PlayerStatuses { get; } = new List<PlayerStatusInfo>();
        public List<VesselInfo> CurrentVessels { get; } = new List<VesselInfo>();
        public List<Subspace> Subspaces { get; } = new List<Subspace>();
        public long BytesUsed { get; set; }

        public void Refresh()
        {
            CurrentPlayers.Clear();
            PlayerStatuses.Clear();
            CurrentVessels.Clear();
            Subspaces.Clear();
            StartTime = TimeContext.StartTime;
            UniverseWaiting = UniverseCreation.Waiting;
            UniverseCreator = UniverseWaiting ? UniverseCreation.CreatorName : string.Empty;

            foreach (var client in ServerContext.Clients.Values)
            {
                CurrentPlayers.Add(client.PlayerName);
                PlayerStatuses.Add(new PlayerStatusInfo
                {
                    PlayerName = client.PlayerName,
                    StatusText = client.PlayerStatus.StatusText,
                    VesselText = client.PlayerStatus.VesselText
                });
            }

            CurrentVessels.AddRange(VesselStoreSystem.CurrentVessels.Values.Select(v => new VesselInfo(v)));
            Subspaces.AddRange(WarpContext.Subspaces.Values);
            BytesUsed = Environment.WorkingSet;
        }
    }
}
