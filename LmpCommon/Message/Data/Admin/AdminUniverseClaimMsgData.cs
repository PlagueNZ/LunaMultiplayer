using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Admin
{
    /// <summary>
    /// PiMP 0.31.0-pimp.41 (30 Dec 2026, plan Create the universe in the game): an admin asks to be the one who
    /// creates the server's universe, or gives that up. One player at a time; the server answers with the state
    /// (<see cref="AdminUniverseStateMsgData"/>).
    /// </summary>
    public class AdminUniverseClaimMsgData : AdminBaseMsgData
    {
        /// <inheritdoc />
        internal AdminUniverseClaimMsgData() { }
        public override AdminMessageType AdminMessageType => AdminMessageType.UniverseClaim;
        public override string ClassName { get; } = nameof(AdminUniverseClaimMsgData);

        /// <summary>True: I want to create it. False: I cancelled.</summary>
        public bool Claim;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Claim);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Claim = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(bool);
        }
    }
}
