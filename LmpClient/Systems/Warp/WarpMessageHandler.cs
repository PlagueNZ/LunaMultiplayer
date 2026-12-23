using System.Collections.Concurrent;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Events;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;

namespace LmpClient.Systems.Warp
{
    public class WarpMessageHandler : SubSystem<WarpSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is WarpBaseMsgData msgData)) return;

            switch (msgData.WarpMessageType)
            {
                case WarpMessageType.SubspacesReply:
                    {
                        var data = (WarpSubspacesReplyMsgData)msgData;
                        for (var i = 0; i < data.SubspaceCount; i++)
                        {
                            var subspaceKey = data.Subspaces[i].SubspaceKey;
                            AddSubspace(subspaceKey, data.Subspaces[i].SubspaceTime);
                            for (var j = 0; j < data.Subspaces[i].PlayerCount; j++)
                            {
                                var player = data.Subspaces[i].Players[j];
                                if (System.ClientSubspaceList.ContainsKey(player))
                                {
                                    System.ClientSubspaceList[player] = subspaceKey;
                                }
                                else
                                {
                                    System.ClientSubspaceList.TryAdd(player, subspaceKey);
                                }
                            }
                        }

                        AddSubspace(-1, 0);//Add warping subspace

                        MainSystem.NetworkState = ClientState.WarpsubspacesSynced;
                    }
                    break;
                case WarpMessageType.NewSubspace:
                    {
                        var data = (WarpNewSubspaceMsgData)msgData;
                        AddSubspace(data.SubspaceKey, data.ServerTimeDifference);
                        if (data.PlayerCreator == SettingsSystem.CurrentSettings.PlayerName)
                        {
                            //It's our subspace that we just created so set it as ours
                            System.WaitingSubspaceIdFromServer = false;
                            System.SkipSubspaceProcess = true;
                            System.CurrentSubspace = data.SubspaceKey;
                            var completed = data.SubspaceKey;
                            System.QueueWarpEvent(() => WarpEvent.onWarpCompleted.Fire(completed));
                        }
                    }
                    break;
                case WarpMessageType.ChangeSubspace:
                    {
                        var data = (WarpChangeSubspaceMsgData)msgData;
                        System.ClientSubspaceList[data.PlayerName] = data.Subspace;
                    }
                    break;
                case WarpMessageType.AuthoritativeStates:
                    {
                        // PiMP (W3): copy now; the message is recycled when this returns.
                        var states = LmpClient.Systems.Warp.EndOfWarpStates.From((WarpAuthoritativeStatesMsgData)msgData);
                        LunaLog.Log($"[LMP][PiMP] End-of-warp states from the server: {states.VesselIds.Length} vessel(s) at t={states.Ut:F1}, subspace {states.Subspace}");
                        System.QueueWarpEvent(() =>
                        {
                            states.ReceivedUt = Planetarium.GetUniversalTime();
                            WarpEvent.onAuthoritativeStates.Fire(states);
                        });
                    }
                    break;
                case WarpMessageType.Ask:
                    {
                        // PiMP (W4.3): the popup; copy now, the message is recycled when this returns.
                        var d = (WarpAskMsgData)msgData;
                        int id = d.ProposalId; string who = d.Proposer; var mode = d.Mode; double target = d.TargetUt; bool physics = d.Physics;
                        double rate = d.RequestedRate, timeout = d.TimeoutS, alarm = d.AlarmUt; string alarmName = d.AlarmName;
                        LmpClient.Systems.Warp.ConsensusUi.Post(() => LmpClient.Systems.Warp.ConsensusUi.Instance?.OnAsk(id, who, mode, target, physics, rate, timeout, alarm, alarmName));
                    }
                    break;
                case WarpMessageType.Result:
                    {
                        var d = (WarpResultMsgData)msgData;
                        int id = d.ProposalId; bool started = d.Started; string text = d.Text;
                        LmpClient.Systems.Warp.ConsensusUi.Post(() => LmpClient.Systems.Warp.ConsensusUi.Instance?.OnResult(id, started, text));
                    }
                    break;
                case WarpMessageType.Clock:
                    {
                        // PiMP (W4.1): the consensus warp clock. Stored and logged; games follow it from W4.2.
                        var clock = ((WarpClockMsgData)msgData).ToClock();
                        System.WarpClock = clock;
                        LunaLog.Log($"[LMP][PiMP] Warp clock: {clock}");
                    }
                    break;
                case WarpMessageType.Solo:
                    {
                        // PiMP solo warp S1 (Jacob, 5 Dec 2026): who is alone and leads the clock. Stored and
                        // logged; the game acts on it from S3.
                        var d = (WarpSoloMsgData)msgData;
                        System.SoloPlayer = d.Solo ? d.Player : null;
                        LunaLog.Log(d.Solo ? $"[LMP][PiMP] Solo warp on: {d.Player} is alone and leads the clock." : "[LMP][PiMP] Solo warp off: group warp.");
                    }
                    break;
                case WarpMessageType.WarpingTime:
                    {
                        var data = (WarpingTimeMsgData)msgData;
                        if (data.PlayerName != SettingsSystem.CurrentSettings.PlayerName && !System.CurrentlyWarping)
                            System.WarpingSubspaceTime = data.ServerTimeDifference;
                    }
                    break;
                default:
                    {
                        LunaLog.LogError($"[LMP]: Unhandled WARP_MESSAGE type: {msgData.WarpMessageType}");
                        break;
                    }
            }
        }

        private static void AddSubspace(int subspaceId, double subspaceTime)
        {
            if (!System.Subspaces.ContainsKey(subspaceId))
                System.Subspaces.TryAdd(subspaceId, subspaceTime);
        }
    }
}