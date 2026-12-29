using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Admin
{
    /// <summary>
    /// PiMP 0.31.0-pimp.41 (30 Dec 2026): server to every game that waits for the universe. Either it still waits,
    /// and who is creating it now (nobody: empty), or it was created: by whom, its start time and its settings, so
    /// the game can go on joining. The inherited AdminPassword is always sent empty.
    /// </summary>
    public class AdminUniverseStateMsgData : AdminBaseMsgData
    {
        /// <inheritdoc />
        internal AdminUniverseStateMsgData() { }
        public override AdminMessageType AdminMessageType => AdminMessageType.UniverseState;
        public override string ClassName { get; } = nameof(AdminUniverseStateMsgData);

        public bool Waiting;

        /// <summary>While waiting: who has the window open. Once created: who created it.</summary>
        public string Creator = string.Empty;

        /// <summary>Once created: the universe's start (UTC ticks), as in the handshake reply.</summary>
        public long ServerStartTime;

        /// <summary>Once created: the universe's settings, as in the settings reply.</summary>
        public string GameParametersNode = string.Empty;

        /// <summary>pimp.42, once created: its game type, a <see cref="LmpCommon.Enums.GameMode"/>. -1 while it waits, and from a pimp.41 server.</summary>
        public int GameMode = -1;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Waiting);
            lidgrenMsg.Write(Creator ?? string.Empty);
            lidgrenMsg.Write(ServerStartTime);
            lidgrenMsg.Write(GameParametersNode ?? string.Empty);
            lidgrenMsg.Write(GameMode);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Waiting = lidgrenMsg.ReadBoolean();
            Creator = lidgrenMsg.ReadString();
            ServerStartTime = lidgrenMsg.ReadInt64();
            GameParametersNode = lidgrenMsg.ReadString();
            GameMode = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadInt32() : -1;
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(bool) + (Creator ?? string.Empty).GetByteCount() + sizeof(long) + (GameParametersNode ?? string.Empty).GetByteCount() + sizeof(int);
        }
    }
}
