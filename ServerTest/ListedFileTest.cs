using LmpCommon;
using LmpCommon.ModFile;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace ServerTest
{
    [TestClass]
    public class ListedFileTest
    {
        private string _root;
        private string GameData => Path.Combine(_root, "GameData");

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "listedfile-" + Guid.NewGuid());
            Directory.CreateDirectory(Path.Combine(GameData, "pimpcareer"));
            File.WriteAllText(Path.Combine(GameData, "pimpcareer", "pimpcareer.cfg"), "researchDays = 25");
            File.WriteAllText(Path.Combine(_root, "settings.cfg"), "not a mod's");
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_root, true);

        [TestMethod]
        public void HashFollowsTheContent()
        {
            var file = Path.Combine(GameData, "pimpcareer", "pimpcareer.cfg");
            var before = ListedFile.Sha(GameData, "pimpcareer/pimpcareer.cfg");
            Assert.AreEqual(Common.CalculateSha256FileHash(file), before);
            Assert.AreEqual(before, ListedFile.Sha(GameData, "pimpcareer\\pimpcareer.cfg"));
            File.WriteAllText(file, "researchDays = 24");
            Assert.AreNotEqual(before, ListedFile.Sha(GameData, "pimpcareer/pimpcareer.cfg"));
        }

        [TestMethod]
        public void CaseOfTheNameDoesNotMatter()
        {
            Directory.CreateDirectory(Path.Combine(GameData, "Principia"));
            var file = Path.Combine(GameData, "Principia", "PrincipiaOverride.cfg");
            File.WriteAllText(file, "version = 1.13.0");
            Assert.AreEqual(Common.CalculateSha256FileHash(file), ListedFile.Sha(GameData, "principia/principiaoverride.cfg"));
        }

        [TestMethod]
        public void MissingFileHasNoHash()
        {
            Assert.IsNull(ListedFile.Sha(GameData, "pimpcareer/other.cfg"));
            Assert.IsNull(ListedFile.Sha(GameData, "pimpcareer"));
        }

        [TestMethod]
        public void NothingOutsideGameDataIsRead()
        {
            foreach (var path in new[] { "../settings.cfg", "pimpcareer/../../settings.cfg", "..\\settings.cfg", "/etc/hostname", "", null, "." })
            {
                Assert.IsNull(ListedFile.FullPath(GameData, path), path);
                Assert.IsNull(ListedFile.Sha(GameData, path), path);
            }
            Assert.IsNull(ListedFile.FullPath(GameData, Path.Combine("..", "GameData2", "x.cfg")));
        }

        [TestMethod]
        public void PluginsAreToldApart()
        {
            Assert.IsTrue(ListedFile.IsPlugin("a/B.DLL"));
            Assert.IsFalse(ListedFile.IsPlugin("a/b.cfg"));
        }
    }
}
