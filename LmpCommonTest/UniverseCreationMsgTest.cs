using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Text;

namespace LmpCommonTest
{
    // PiMP 0.31.0-pimp.41 (30 Dec 2026): the messages with which an admin creates the universe in the game.
    [TestClass]
    public class UniverseCreationMsgTest
    {
        /// <summary>What pimp.41 writes after GameParametersNode when nothing waits: two bools, an empty string, a long.</summary>
        internal const int SettingsTailBits = 1 + 1 + 8 + 64;

        private static readonly ServerMessageFactory Srv = new ServerMessageFactory();
        private static readonly ClientMessageFactory Cli = new ClientMessageFactory();
        private static readonly NetClient Client = new NetClient(new NetPeerConfiguration("TESTS"));

        private static NetIncomingMessage Wire(IMessageBase msg, int cutBits = 0)
        {
            var size = msg.GetMessageSize();
            var send = Client.CreateMessage(size);
            msg.Serialize(send);
            var recv = Client.CreateIncomingMessage(NetIncomingMessageType.Data, send.ReadBytes(send.LengthBytes));
            recv.LengthBits = send.LengthBits - cutBits;
            return recv;
        }

        [TestMethod]
        public void TestTheClaimAndTheCancelRoundTrip()
        {
            foreach (var claim in new[] { true, false })
            {
                var d = Cli.CreateNewMessageData<AdminUniverseClaimMsgData>();
                d.AdminPassword = "secret pass";
                d.Claim = claim;
                var r = (AdminUniverseClaimMsgData)Cli.Deserialize(Wire(Cli.CreateNew<AdminCliMsg>(d)), Environment.TickCount).Data;
                Assert.AreEqual("secret pass", r.AdminPassword);
                Assert.AreEqual(claim, r.Claim);
            }
        }

        [TestMethod]
        public void TestTheWholeNewUniverseRoundTrips()
        {
            var sb = new StringBuilder("PARAMETERS\n{\n");
            for (var i = 0; i < 400; i++) sb.Append("\tMod").Append(i).Append("\n\t{\n\t\tnote = Grüße ").Append(i).Append("\n\t}\n");
            var node = sb.Append("}\n").ToString();
            var names = new[] { "Juliya Ivanova", "Lew Bukin", "Søren Ærø", "Jebediah Kerman" };

            var d = Cli.CreateNewMessageData<AdminUniverseCreateMsgData>();
            d.AdminPassword = "p";
            d.GameParametersNode = node;
            d.StartingFunds = 123456.5f;
            d.StartingScience = 12.25f;
            d.StartingReputation = -3f;
            d.Kerbals = names.Select(n =>
            {
                // Longer than what LMP starts to compress, so the packed form is covered too.
                var bytes = Encoding.UTF8.GetBytes($"name = {n}\n" + string.Concat(Enumerable.Repeat("trait = Pilot\n", 200)));
                return new KerbalInfo { KerbalName = n, KerbalData = bytes, NumBytes = bytes.Length };
            }).ToArray();
            d.KerbalsCount = names.Length;
            d.GameMode = (int)GameMode.Science;

            var r = (AdminUniverseCreateMsgData)Cli.Deserialize(Wire(Cli.CreateNew<AdminCliMsg>(d)), Environment.TickCount).Data;
            Assert.AreEqual("p", r.AdminPassword);
            Assert.AreEqual(node, r.GameParametersNode);
            Assert.AreEqual(123456.5f, r.StartingFunds);
            Assert.AreEqual(12.25f, r.StartingScience);
            Assert.AreEqual(-3f, r.StartingReputation);
            Assert.AreEqual((int)GameMode.Science, r.GameMode);
            Assert.AreEqual(names.Length, r.KerbalsCount);
            for (var i = 0; i < names.Length; i++)
            {
                Assert.AreEqual(names[i], r.Kerbals[i].KerbalName);
                StringAssert.StartsWith(Encoding.UTF8.GetString(r.Kerbals[i].KerbalData, 0, r.Kerbals[i].NumBytes), $"name = {names[i]}\n");
            }
        }

        [TestMethod]
        public void TestTheStateRoundTrips()
        {
            var d = Srv.CreateNewMessageData<AdminUniverseStateMsgData>();
            d.AdminPassword = string.Empty;
            d.Waiting = false;
            d.Creator = "Jacob";
            d.ServerStartTime = new DateTime(2026, 12, 30, 1, 2, 3, DateTimeKind.Utc).Ticks;
            d.GameParametersNode = "PARAMETERS\n{\n}\n";
            d.GameMode = (int)GameMode.Sandbox;
            var r = (AdminUniverseStateMsgData)Srv.Deserialize(Wire(Srv.CreateNew<AdminSrvMsg>(d)), Environment.TickCount).Data;
            Assert.AreEqual((int)GameMode.Sandbox, r.GameMode);
            Assert.IsFalse(r.Waiting);
            Assert.AreEqual("Jacob", r.Creator);
            Assert.AreEqual(d.ServerStartTime, r.ServerStartTime);
            Assert.AreEqual("PARAMETERS\n{\n}\n", r.GameParametersNode);
            Assert.AreEqual(string.Empty, r.AdminPassword);
        }

        [TestMethod]
        public void TestAGameOrServerOfPimp41SaysNothingAboutTheType()
        {
            // The type is the last thing written. Read twice: the data objects are pooled, and the first says Career.
            foreach (var cut in new[] { 0, 32 })
            {
                var c = Cli.CreateNewMessageData<AdminUniverseCreateMsgData>();
                c.AdminPassword = "p"; c.GameParametersNode = "PARAMETERS\n{\n}\n"; c.KerbalsCount = 0; c.GameMode = (int)GameMode.Career;
                Assert.AreEqual(cut == 0 ? (int)GameMode.Career : -1, ((AdminUniverseCreateMsgData)Cli.Deserialize(Wire(Cli.CreateNew<AdminCliMsg>(c), cut), Environment.TickCount).Data).GameMode);

                var s = Srv.CreateNewMessageData<AdminUniverseStateMsgData>();
                s.AdminPassword = ""; s.Creator = "A"; s.GameParametersNode = "x"; s.GameMode = (int)GameMode.Career;
                Assert.AreEqual(cut == 0 ? (int)GameMode.Career : -1, ((AdminUniverseStateMsgData)Srv.Deserialize(Wire(Srv.CreateNew<AdminSrvMsg>(s), cut), Environment.TickCount).Data).GameMode);
            }
        }

        [TestMethod]
        public void TestTheSettingsReplySaysThatTheUniverseWaits()
        {
            var r = (SettingsReplyMsgData)Srv.Deserialize(Wire(Srv.CreateNew<SetingsSrvMsg>(Settings())), Environment.TickCount).Data;
            Assert.IsTrue(r.UniverseWaiting);
            Assert.IsTrue(r.UniverseMayCreate);
            Assert.AreEqual(string.Empty, r.UniverseCreator);
            Assert.AreEqual(638000000000000000L, r.ServerStartTime);
            Assert.AreEqual("PARAMETERS\n{\n}\n", r.GameParametersNode);
        }

        [TestMethod]
        public void TestAServerBeforePimp41NeverMakesTheGameWait()
        {
            // Read into a data object that last said "waiting": they are pooled.
            var r = (SettingsReplyMsgData)Srv.Deserialize(Wire(Srv.CreateNew<SetingsSrvMsg>(Settings()), SettingsTailBits), Environment.TickCount).Data;
            Assert.IsFalse(r.UniverseWaiting);
            Assert.IsFalse(r.UniverseMayCreate);
            Assert.AreEqual(0L, r.ServerStartTime);
            Assert.IsTrue(r.GameParametersSet);
            Assert.AreEqual("PARAMETERS\n{\n}\n", r.GameParametersNode);
        }

        private static SettingsReplyMsgData Settings()
        {
            var d = Srv.CreateNewMessageData<SettingsReplyMsgData>();
            d.ConsoleIdentifier = "Server";
            d.GameParametersSet = true;
            d.GameParametersNode = "PARAMETERS\n{\n}\n";
            d.UniverseWaiting = true;
            d.UniverseMayCreate = true;
            d.UniverseCreator = string.Empty;
            d.ServerStartTime = 638000000000000000L;
            return d;
        }
    }
}
