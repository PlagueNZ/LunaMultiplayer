using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System;
using System.IO;

namespace ServerTest
{
    // PiMP universe difficulty (S1, 30 Nov 2026): the server sends Universe/GameParameters.cfg as it is, or nothing.
    [TestClass]
    public class UniverseDifficultyTest
    {
        [TestMethod]
        public void TestTheFileIsReadAsItIs()
        {
            var path = Path.GetTempFileName();
            const string text = "PARAMETERS\n{\n\tpreset = Custom\n\tAnyModAtAll\n\t{\n\t\tx = 1\n\t}\n}\n";
            File.WriteAllText(path, text);
            Assert.IsTrue(UniverseDifficulty.TryRead(path, out var back));
            Assert.AreEqual(text, back);
            File.Delete(path);
        }

        [TestMethod]
        public void TestAnAdminsFileIsSavedAndThePreviousOneKept()
        {
            var dir = Path.Combine(Path.GetTempPath(), "lmp-difficulty-" + System.Guid.NewGuid());
            var path = Path.Combine(dir, "GameParameters.cfg");
            const string first = "PARAMETERS\n{\n\tAnyMod\n\t{\n\t\tx = 1\n\t}\n}\n";
            const string second = "PARAMETERS\n{\n\tAnyMod\n\t{\n\t\tx = 2\n\t}\n}\n";
            var t = new System.DateTime(2026, 11, 30, 1, 2, 3, System.DateTimeKind.Utc);
            Assert.IsTrue(UniverseDifficulty.Save(path, first, "Admin", t));
            Assert.IsTrue(UniverseDifficulty.TryRead(path, out var a));
            Assert.AreEqual(first, a);
            Assert.IsTrue(UniverseDifficulty.Save(path, second, "Admin", t.AddMinutes(1)));
            Assert.IsTrue(UniverseDifficulty.TryRead(path, out var b));
            Assert.AreEqual(second, b);
            Assert.AreEqual(first, File.ReadAllText(path + ".20261130-010303"));
            Assert.IsFalse(File.Exists(path + ".tmp"));
            Directory.Delete(dir, true);
        }

        [TestMethod]
        public void TestNonsenseIsRefusedAndChangesNothing()
        {
            var dir = Path.Combine(Path.GetTempPath(), "lmp-difficulty-" + System.Guid.NewGuid());
            var path = Path.Combine(dir, "GameParameters.cfg");
            var now = System.DateTime.UtcNow;
            Assert.IsFalse(UniverseDifficulty.Save(path, "", "Admin", now));
            Assert.IsFalse(UniverseDifficulty.Save(path, "not a difficulty block", "Admin", now));
            Assert.IsFalse(UniverseDifficulty.Save(path, "PARAMETERS\n{\n" + new string('x', UniverseDifficulty.MaxChars) + "\n}", "Admin", now));
            Assert.IsFalse(File.Exists(path));
        }

        [TestMethod]
        public void TestNoFileOrAnEmptyOneMeansNotSet()
        {
            var path = Path.Combine(Path.GetTempPath(), "lmp-difficulty-none-" + System.Guid.NewGuid() + ".cfg");
            Assert.IsFalse(UniverseDifficulty.TryRead(path, out var none));
            Assert.AreEqual(string.Empty, none);
            File.WriteAllText(path, "  \n");
            Assert.IsFalse(UniverseDifficulty.TryRead(path, out var blank));
            Assert.AreEqual(string.Empty, blank);
            File.Delete(path);
        }
    }
}
