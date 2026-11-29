using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Pimp;
using System.IO;

namespace ServerTest
{
    // PiMP universe difficulty (S1, 30 Nov 2026): the server sends Universe/GameParameters.cfg as it is, or nothing.
    [TestClass]
    public class PimpGameParametersTest
    {
        [TestMethod]
        public void TestTheFileIsReadAsItIs()
        {
            var path = Path.GetTempFileName();
            const string text = "PARAMETERS\n{\n\tpreset = Custom\n\tAnyModAtAll\n\t{\n\t\tx = 1\n\t}\n}\n";
            File.WriteAllText(path, text);
            Assert.IsTrue(PimpGameParameters.TryRead(path, out var back));
            Assert.AreEqual(text, back);
            File.Delete(path);
        }

        [TestMethod]
        public void TestNoFileOrAnEmptyOneMeansNotSet()
        {
            var path = Path.Combine(Path.GetTempPath(), "pimp-no-such-" + System.Guid.NewGuid() + ".cfg");
            Assert.IsFalse(PimpGameParameters.TryRead(path, out var none));
            Assert.AreEqual(string.Empty, none);
            File.WriteAllText(path, "  \n");
            Assert.IsFalse(PimpGameParameters.TryRead(path, out var blank));
            Assert.AreEqual(string.Empty, blank);
            File.Delete(path);
        }
    }
}
