using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Admin
{
    /// <summary>
    /// PiMP 0.31.0-pimp.18 (30 Nov 2026, the universe difficulty plan S3): server to every game online. An admin
    /// changed the universe's difficulty; this is the new file (KSP's whole PARAMETERS node) and who set it. The
    /// inherited AdminPassword is always sent empty.
    /// </summary>
    public class AdminGameParametersChangedMsgData : AdminBaseMsgData
    {
        /// <inheritdoc />
        internal AdminGameParametersChangedMsgData() { }
        public override AdminMessageType AdminMessageType => AdminMessageType.GameParametersChanged;
        public override string ClassName { get; } = nameof(AdminGameParametersChangedMsgData);

        public string GameParametersNode = string.Empty;
        public string SetBy = string.Empty;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(GameParametersNode ?? string.Empty);
            lidgrenMsg.Write(SetBy ?? string.Empty);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            GameParametersNode = lidgrenMsg.ReadString();
            SetBy = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + (GameParametersNode ?? string.Empty).GetByteCount() + (SetBy ?? string.Empty).GetByteCount();
        }
    }
}
