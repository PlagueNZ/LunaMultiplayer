using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Warp
{
    /// <summary>
    /// PiMP solo warp (plan 2026-12-05_Solo_warp.md, S1; Jacob 5 Dec 2026): server to client. Under
    /// WarpMode.Consensus with ConsensusSoloWarp on, the one player online leads the universe clock
    /// with KSP's own warp. Sent to everyone whenever that changes (a player joins or leaves, a group
    /// warp lands), and to a joining game after its subspace list and warp clock.
    /// </summary>
    public class WarpSoloMsgData : WarpBaseMsgData
    {
        /// <inheritdoc />
        internal WarpSoloMsgData() { }
        public override WarpMessageType WarpMessageType => WarpMessageType.Solo;
        public override string ClassName { get; } = nameof(WarpSoloMsgData);

        /// <summary>True: <see cref="Player"/> is alone and leads the clock. False: nobody does (group warp).</summary>
        public bool Solo;
        public string Player = "";

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Solo);
            lidgrenMsg.Write(Player ?? "");
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Solo = lidgrenMsg.ReadBoolean();
            Player = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + 1 + (Player ?? "").GetByteCount();
        }
    }
}
