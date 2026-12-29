using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;

namespace LmpCommonTest
{
    // PiMP (pimp.40, 30 Dec 2026): KerbalRenamer and KSCSwitcher from CKAN, without patched DLLs.
    [TestClass]
    public class ModCompatTest
    {
        [TestMethod]
        public void SinglePlayerIsLeftAlone()
        {
            foreach (var state in new[] { ClientState.DisconnectRequested, ClientState.Disconnected })
                foreach (var applicant in new[] { true, false })
                    Assert.IsFalse(ModCompat.KeepsKerbalName(state, false, applicant));
        }

        [TestMethod]
        public void OnAServerOnlyApplicantsMadeHereGetANewName()
        {
            foreach (ClientState state in Enum.GetValues(typeof(ClientState)))
            {
                if (state <= ClientState.Disconnected) continue;
                Assert.IsTrue(ModCompat.KeepsKerbalName(state, true, true), $"{state}: applicant from the server");
                Assert.IsTrue(ModCompat.KeepsKerbalName(state, true, false), $"{state}: crew from the server");
                Assert.IsTrue(ModCompat.KeepsKerbalName(state, false, false), $"{state}: crew made here");
                Assert.IsFalse(ModCompat.KeepsKerbalName(state, false, true), $"{state}: applicant made here");
            }
        }

        [TestMethod]
        public void EachServerKeepsItsOwnSite()
        {
            var choices = new List<LaunchSiteChoice>();
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, "a.example:8800", U1));

            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8800", U1, "us_vandenberg"));
            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8805", U1, "us_cape_canaveral"));
            Assert.AreEqual("us_vandenberg", ModCompat.GetLaunchSite(choices, "A.Example:8800", U1));
            Assert.AreEqual("us_cape_canaveral", ModCompat.GetLaunchSite(choices, "a.example:8805", U1));

            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a.example:8800", U1, "us_vandenberg"), "nothing changed, nothing to save");
            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8800", U1, "baikonur"));
            Assert.AreEqual("baikonur", ModCompat.GetLaunchSite(choices, "a.example:8800", U1));
            Assert.AreEqual(2, choices.Count);
        }

        private const string U1 = "2026-12-29T22:56:08", U2 = "2026-12-30T08:00:00";

        /// <summary>pimp.43: the site of a deleted universe came back in the new one (Jacob, 30 Dec 2026: nz_mahia).</summary>
        [TestMethod]
        public void ANewUniverseStartsAtTheDefaultSite()
        {
            var choices = new List<LaunchSiteChoice>();
            ModCompat.SetLaunchSite(choices, "a.example:8805", U1, "nz_mahia");
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, "a.example:8805", U2));

            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8805", U2, "nz_mahia"), "the same site, but the new universe has to be written down");
            Assert.AreEqual("nz_mahia", ModCompat.GetLaunchSite(choices, "a.example:8805", U2));
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, "a.example:8805", U1));
            Assert.AreEqual(1, choices.Count, "one entry for each server, however many universes it has had");
        }

        /// <summary>Settings of pimp.40 to 42 name no universe, so nobody knows which one the site belongs to.</summary>
        [TestMethod]
        public void ASiteWithoutAUniverseDoesNotCount()
        {
            var choices = new List<LaunchSiteChoice> { new LaunchSiteChoice { Server = "a:1", Site = "nz_mahia" } };
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, "a:1", U1));
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, "a:1", ""));
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a:1", "", "x"));
        }

        /// <summary>A server that has made its universe itself knows the start more exactly until its first restart.</summary>
        [TestMethod]
        public void AUniverseKeepsItsNameAfterARestart()
        {
            var start = new System.DateTime(2026, 12, 29, 22, 56, 8);
            Assert.AreEqual(U1, ModCompat.UniverseKey(start.Ticks));
            Assert.AreEqual(U1, ModCompat.UniverseKey(start.AddMilliseconds(940).Ticks));
            Assert.AreNotEqual(U1, ModCompat.UniverseKey(start.AddSeconds(1).Ticks));
            Assert.AreEqual("", ModCompat.UniverseKey(0));
            Assert.AreEqual("", ModCompat.UniverseKey(-5));
            Assert.AreEqual("", ModCompat.UniverseKey(long.MaxValue));
        }

        [TestMethod]
        public void NothingKnownChangesNothing()
        {
            var choices = new List<LaunchSiteChoice> { null, new LaunchSiteChoice { Server = "a:1", Universe = U1, Site = "x" } };
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a:1", U1, ""));
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a:1", U1, null));
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "", U1, "y"));
            Assert.IsFalse(ModCompat.SetLaunchSite(null, "a:1", U1, "y"));
            Assert.AreEqual("x", ModCompat.GetLaunchSite(choices, "a:1", U1));
            Assert.AreEqual("", ModCompat.GetLaunchSite(null, "a:1", U1));
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, null, U1));
        }

        [TestMethod]
        public void TheChoicesSurviveTheSettingsFile()
        {
            var file = System.IO.Path.GetTempFileName();
            try
            {
                LunaXmlSerializer.WriteToXmlFile(new List<LaunchSiteChoice> { new LaunchSiteChoice { Server = "a.example:8800", Universe = U1, Site = "ru_baikonur" } }, file);
                var read = LunaXmlSerializer.ReadXmlFromPath<List<LaunchSiteChoice>>(file);
                Assert.AreEqual("ru_baikonur", ModCompat.GetLaunchSite(read, "a.example:8800", U1));
            }
            finally { System.IO.File.Delete(file); }
        }

        [TestMethod]
        public void OnlyContractConfiguratorsOwnContractsGoIntoItsPreLoader()
        {
            Assert.IsTrue(ModCompat.PreLoaderReads("ConfiguredContract"));
            foreach (var type in new[] { "ExplorationContract", "TourismContract", "ConfiguredContractOther", "", null })
                Assert.IsFalse(ModCompat.PreLoaderReads(type), type);
        }

        [TestMethod]
        public void TheLaunchSiteIsNotShared()
        {
            CollectionAssert.Contains(IgnoredScenarios.IgnoreSend, "LastKSC");
            CollectionAssert.Contains(IgnoredScenarios.IgnoreReceive, "LastKSC");
        }
    }
}
