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
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, "a.example:8800"));

            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8800", "us_vandenberg"));
            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8805", "us_cape_canaveral"));
            Assert.AreEqual("us_vandenberg", ModCompat.GetLaunchSite(choices, "A.Example:8800"));
            Assert.AreEqual("us_cape_canaveral", ModCompat.GetLaunchSite(choices, "a.example:8805"));

            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a.example:8800", "us_vandenberg"), "nothing changed, nothing to save");
            Assert.IsTrue(ModCompat.SetLaunchSite(choices, "a.example:8800", "baikonur"));
            Assert.AreEqual("baikonur", ModCompat.GetLaunchSite(choices, "a.example:8800"));
            Assert.AreEqual(2, choices.Count);
        }

        [TestMethod]
        public void NothingKnownChangesNothing()
        {
            var choices = new List<LaunchSiteChoice> { null, new LaunchSiteChoice { Server = "a:1", Site = "x" } };
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a:1", ""));
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "a:1", null));
            Assert.IsFalse(ModCompat.SetLaunchSite(choices, "", "y"));
            Assert.IsFalse(ModCompat.SetLaunchSite(null, "a:1", "y"));
            Assert.AreEqual("x", ModCompat.GetLaunchSite(choices, "a:1"));
            Assert.AreEqual("", ModCompat.GetLaunchSite(null, "a:1"));
            Assert.AreEqual("", ModCompat.GetLaunchSite(choices, null));
        }

        [TestMethod]
        public void TheChoicesSurviveTheSettingsFile()
        {
            var file = System.IO.Path.GetTempFileName();
            try
            {
                LunaXmlSerializer.WriteToXmlFile(new List<LaunchSiteChoice> { new LaunchSiteChoice { Server = "a.example:8800", Site = "ru_baikonur" } }, file);
                var read = LunaXmlSerializer.ReadXmlFromPath<List<LaunchSiteChoice>>(file);
                Assert.AreEqual("ru_baikonur", ModCompat.GetLaunchSite(read, "a.example:8800"));
            }
            finally { System.IO.File.Delete(file); }
        }

        [TestMethod]
        public void TheLaunchSiteIsNotShared()
        {
            CollectionAssert.Contains(IgnoredScenarios.IgnoreSend, "LastKSC");
            CollectionAssert.Contains(IgnoredScenarios.IgnoreReceive, "LastKSC");
        }
    }
}
