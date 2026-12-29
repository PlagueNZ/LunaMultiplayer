using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Admin
{
    /// <summary>
    /// PiMP 0.31.0-pimp.41 (30 Dec 2026): the admin pressed Accept. Everything the server needs to create its
    /// universe: KSP's whole PARAMETERS node (every stock and mod tab), what the career starts with, and the
    /// first crew as this game's KSP and mods made them.
    /// </summary>
    public class AdminUniverseCreateMsgData : AdminBaseMsgData
    {
        /// <inheritdoc />
        internal AdminUniverseCreateMsgData() { }
        public override AdminMessageType AdminMessageType => AdminMessageType.UniverseCreate;
        public override string ClassName { get; } = nameof(AdminUniverseCreateMsgData);

        public string GameParametersNode = string.Empty;
        public float StartingFunds;
        public float StartingScience;
        public float StartingReputation;

        /// <summary>None: the server keeps its own four.</summary>
        public int KerbalsCount;
        public KerbalInfo[] Kerbals = new KerbalInfo[0];

        /// <summary>pimp.42: the chosen game type, a <see cref="LmpCommon.Enums.GameMode"/>. -1, or from a pimp.41 client: the type the server is set to.</summary>
        public int GameMode = -1;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(GameParametersNode ?? string.Empty);
            lidgrenMsg.Write(StartingFunds);
            lidgrenMsg.Write(StartingScience);
            lidgrenMsg.Write(StartingReputation);
            lidgrenMsg.Write(KerbalsCount);
            for (var i = 0; i < KerbalsCount; i++)
                Kerbals[i].Serialize(lidgrenMsg);
            lidgrenMsg.Write(GameMode);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            GameParametersNode = lidgrenMsg.ReadString();
            StartingFunds = lidgrenMsg.ReadFloat();
            StartingScience = lidgrenMsg.ReadFloat();
            StartingReputation = lidgrenMsg.ReadFloat();
            KerbalsCount = lidgrenMsg.ReadInt32();
            if (Kerbals.Length < KerbalsCount)
                Kerbals = new KerbalInfo[KerbalsCount];
            for (var i = 0; i < KerbalsCount; i++)
            {
                if (Kerbals[i] == null)
                    Kerbals[i] = new KerbalInfo();
                Kerbals[i].Deserialize(lidgrenMsg);
            }
            GameMode = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadInt32() : -1;
        }

        internal override int InternalGetMessageSize()
        {
            var kerbals = 0;
            for (var i = 0; i < KerbalsCount; i++)
                kerbals += Kerbals[i].GetByteCount();

            return base.InternalGetMessageSize() + (GameParametersNode ?? string.Empty).GetByteCount() + sizeof(float) * 3 + sizeof(int) * 2 + kerbals;
        }
    }
}
