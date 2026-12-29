using Lidgren.Network;
using LmpCommon.Message;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Text;

namespace LmpCommonTest
{
    // PiMP universe difficulty (S1, 30 Nov 2026): the settings reply carries the universe's GameParameters.cfg,
    // appended after LMP's own fields so older clients and older servers still understand each other.
    [TestClass]
    public class UniverseDifficultyMsgTest
    {
        private static readonly ServerMessageFactory Factory = new ServerMessageFactory();
        private static readonly NetClient Client = new NetClient(new NetPeerConfiguration("TESTS"));

        // A PARAMETERS node as KSP saves it: stock tabs, then one per mod tab named by its class.
        private const string Node = "PARAMETERS\n{\n\tpreset = Custom\n\tFLIGHT\n\t{\n\t\tCanQuickLoad = True\n\t}\n" +
                                    "\tkOSCustomParameters\n\t{\n\t\tstartOnArchive = False\n\t}\n" +
                                    "\tSomeModsSettings\n\t{\n\t\tdifficulty = 0.75\n\t\tnote = Grüße | tabs\n\t}\n}\n";

        private static SettingsReplyMsgData Reply(bool set, string node)
        {
            var d = Factory.CreateNewMessageData<SettingsReplyMsgData>();
            d.ConsoleIdentifier = "Server";
            d.StartingFunds = 25000;
            d.PrintMotdInChat = true;
            d.GameParametersSet = set;
            d.GameParametersNode = node;
            return d;
        }

        private static byte[] Wire(SettingsReplyMsgData d, out int bits)
        {
            var msg = Factory.CreateNew<SetingsSrvMsg>(d);
            var expected = msg.GetMessageSize();
            var send = Client.CreateMessage(expected);
            msg.Serialize(send);
            Assert.IsTrue(expected >= send.LengthBytes, $"size {expected} < {send.LengthBytes}");
            bits = send.LengthBits;
            return send.ReadBytes(send.LengthBytes);
        }

        private static SettingsReplyMsgData Read(byte[] wire, int bits)
        {
            var recv = Client.CreateIncomingMessage(NetIncomingMessageType.Data, wire);
            recv.LengthBits = bits;
            var back = Factory.Deserialize(recv, Environment.TickCount);
            Assert.IsInstanceOfType(back.Data, typeof(SettingsReplyMsgData));
            return (SettingsReplyMsgData)back.Data;
        }

        [TestMethod]
        public void TestTheUniverseDifficultyRoundTrips()
        {
            var r = Read(Wire(Reply(true, Node), out var n), n);
            Assert.IsTrue(r.GameParametersSet);
            Assert.AreEqual(Node, r.GameParametersNode);
            Assert.AreEqual("Server", r.ConsoleIdentifier);
            Assert.AreEqual(25000f, r.StartingFunds);
            Assert.IsTrue(r.PrintMotdInChat);
        }

        [TestMethod]
        public void TestNoFileSendsNothing()
        {
            var r = Read(Wire(Reply(false, string.Empty), out var n), n);
            Assert.IsFalse(r.GameParametersSet);
            Assert.AreEqual(string.Empty, r.GameParametersNode);
        }

        [TestMethod]
        public void TestALargeFileRoundTrips()
        {
            var sb = new StringBuilder("PARAMETERS\n{\n");
            for (var i = 0; i < 400; i++) sb.Append("\tMod").Append(i).Append("Settings\n\t{\n\t\tvalue = ").Append(i).Append("\n\t}\n");
            sb.Append("}\n");
            var r = Read(Wire(Reply(true, sb.ToString()), out var n), n);
            Assert.AreEqual(sb.ToString(), r.GameParametersNode);
        }

        [TestMethod]
        public void TestAReplyFromAnOlderServerStillReads()
        {
            // An older server's reply ends at PrintMotdInChat: cut the new fields off the wire
            // (Lidgren writes a bool as one bit, a string as its length prefix and bytes).
            var full = Wire(Reply(true, Node), out var n);
            var tail = 1 + 8 * (LengthPrefix(Node) + Encoding.UTF8.GetByteCount(Node)) + UniverseCreationMsgTest.SettingsTailBits;
            var r = Read(full, n - tail);
            Assert.IsFalse(r.GameParametersSet);
            Assert.AreEqual(string.Empty, r.GameParametersNode);
            Assert.IsTrue(r.PrintMotdInChat);
        }

        [TestMethod]
        public void TestTheAdminMessageRoundTrips()
        {
            var cli = new ClientMessageFactory();
            var d = cli.CreateNewMessageData<LmpCommon.Message.Data.Admin.AdminSetGameParametersMsgData>();
            d.AdminPassword = "secret pass";
            d.GameParametersNode = Node;
            var msg = cli.CreateNew<LmpCommon.Message.Client.AdminCliMsg>(d);
            var send = Client.CreateMessage(msg.GetMessageSize());
            msg.Serialize(send);
            var bytes = send.ReadBytes(send.LengthBytes);
            var recv = Client.CreateIncomingMessage(NetIncomingMessageType.Data, bytes);
            recv.LengthBits = send.LengthBits;
            var back = cli.Deserialize(recv, Environment.TickCount);
            Assert.IsInstanceOfType(back.Data, typeof(LmpCommon.Message.Data.Admin.AdminSetGameParametersMsgData));
            var r = (LmpCommon.Message.Data.Admin.AdminSetGameParametersMsgData)back.Data;
            Assert.AreEqual("secret pass", r.AdminPassword);
            Assert.AreEqual(Node, r.GameParametersNode);
        }

        [TestMethod]
        public void TestTheChangeSentToEveryGameRoundTrips()
        {
            var d = Factory.CreateNewMessageData<LmpCommon.Message.Data.Admin.AdminGameParametersChangedMsgData>();
            d.AdminPassword = string.Empty;
            d.GameParametersNode = Node;
            d.SetBy = "Jacob";
            var msg = Factory.CreateNew<AdminSrvMsg>(d);
            var send = Client.CreateMessage(msg.GetMessageSize());
            msg.Serialize(send);
            var bytes = send.ReadBytes(send.LengthBytes);
            var recv = Client.CreateIncomingMessage(NetIncomingMessageType.Data, bytes);
            recv.LengthBits = send.LengthBits;
            var back = Factory.Deserialize(recv, Environment.TickCount);
            Assert.IsInstanceOfType(back.Data, typeof(LmpCommon.Message.Data.Admin.AdminGameParametersChangedMsgData));
            var r = (LmpCommon.Message.Data.Admin.AdminGameParametersChangedMsgData)back.Data;
            Assert.AreEqual(Node, r.GameParametersNode);
            Assert.AreEqual("Jacob", r.SetBy);
            Assert.AreEqual(string.Empty, r.AdminPassword);
        }

        // Lidgren writes a string's byte count as a 7-bit variable-length integer.
        private static int LengthPrefix(string s)
        {
            var v = (uint)Encoding.UTF8.GetByteCount(s);
            var n = 1;
            while (v >= 0x80) { v >>= 7; n++; }
            return n;
        }
    }
}
