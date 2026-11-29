using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Admin
{
    /// <summary>
    /// PiMP 0.31.0-pimp.18 (30 Nov 2026, the universe difficulty plan S2): an admin sets the universe's difficulty,
    /// KSP's whole PARAMETERS node (every stock tab and every mod's tab). The server checks the admin password as
    /// for every admin message and saves the text as Universe/GameParameters.cfg.
    /// </summary>
    public class AdminSetGameParametersMsgData : AdminBaseMsgData
    {
        /// <inheritdoc />
        internal AdminSetGameParametersMsgData() { }
        public override AdminMessageType AdminMessageType => AdminMessageType.SetGameParameters;
        public override string ClassName { get; } = nameof(AdminSetGameParametersMsgData);

        public string GameParametersNode = string.Empty;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(GameParametersNode ?? string.Empty);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            GameParametersNode = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + (GameParametersNode ?? string.Empty).GetByteCount();
        }
    }
}
