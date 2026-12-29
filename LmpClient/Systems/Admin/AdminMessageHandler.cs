using System;
using System.Collections.Concurrent;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;

namespace LmpClient.Systems.Admin
{
    public class AdminMessageHandler : SubSystem<AdminSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is AdminBaseMsgData msgData)) return;

            switch (msgData.AdminMessageType)
            {
                case AdminMessageType.Reply:
                    // PiMP (pimp.41): creating the universe shows its own message, in its window.
                    if (SettingsSys.UniverseCreation.OnAdminReply(((AdminReplyMsgData)msgData).Response)) break;
                    // PiMP universe difficulty (S2, 30 Nov 2026): the reply to setting it shows its own message.
                    if (LmpClient.Systems.SettingsSys.UniverseDifficulty.OnAdminReply(((AdminReplyMsgData)msgData).Response)) break;
                    LunaScreenMsg.PostScreenMessage($"Admin command reply: {((AdminReplyMsgData)msgData).Response}", 5f, ScreenMessageStyle.UPPER_RIGHT);
                    break;
                case AdminMessageType.GameParametersChanged:
                    // PiMP universe difficulty (S3, 30 Nov 2026): an admin changed it; every game online applies it.
                    var changed = (AdminGameParametersChangedMsgData)msgData;
                    SettingsSys.UniverseDifficulty.OnChanged(changed.GameParametersNode, changed.SetBy);
                    break;
                case AdminMessageType.UniverseState:
                    // PiMP (pimp.41): the universe this game waits for: who is creating it, or that it exists.
                    SettingsSys.UniverseCreation.OnState((AdminUniverseStateMsgData)msgData);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }
}
