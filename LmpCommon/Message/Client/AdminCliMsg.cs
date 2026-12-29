using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class AdminCliMsg : CliMsgBase<AdminBaseMsgData>
    {
        /// <inheritdoc />
        internal AdminCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(AdminCliMsg);

        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)AdminMessageType.Ban] = typeof(AdminBanMsgData),
            [(ushort)AdminMessageType.Kick] = typeof(AdminKickMsgData),
            [(ushort)AdminMessageType.Dekessler] = typeof(AdminDekesslerMsgData),
            [(ushort)AdminMessageType.Nuke] = typeof(AdminNukeMsgData),
            [(ushort)AdminMessageType.RestartServer] = typeof(AdminRestartServerMsgData),
            [(ushort)AdminMessageType.SetGameParameters] = typeof(AdminSetGameParametersMsgData),
            [(ushort)AdminMessageType.UniverseClaim] = typeof(AdminUniverseClaimMsgData),
            [(ushort)AdminMessageType.UniverseCreate] = typeof(AdminUniverseCreateMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Admin;
        protected override int DefaultChannel => 16;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
