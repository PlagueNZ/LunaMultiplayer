using LmpCommon.Message.Data.Vessel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System.Vessel;
using Server.System.Vessel.Classes;
using System.IO;
using System.Linq;

namespace ServerTest
{
    /// <summary>
    /// PiMP (1 Jan 2027): what Kerbalism uses up on a craft nobody flies has to reach the server's copy of it.
    /// </summary>
    [TestClass]
    public class VesselResourcesTest
    {
        private static readonly string Files = Path.Combine(Directory.GetCurrentDirectory(), "XmlExampleFiles", "Others");

        private static VesselResourceInfo Info(uint part, string name, double amount, bool flow = true) =>
            new VesselResourceInfo { PartFlightId = part, ResourceName = name, Amount = amount, FlowState = flow };

        private static (Vessel vessel, uint part, string resource) Example()
        {
            foreach (var file in Directory.GetFiles(Files, "*.txt"))
            {
                var vessel = new Vessel(File.ReadAllText(file));
                foreach (var part in vessel.Parts.GetAll())
                    if (part.Value.Resources.GetAll().Any()) return (vessel, part.Key, part.Value.Resources.GetAll().First().Key);
            }
            throw new AssertFailedException("no example vessel with a resource");
        }

        private static string Value(Vessel vessel, uint part, string resource, string value) =>
            new Vessel(vessel.ToString()).GetPart(part).Resources.GetSingle(resource).Value.GetValue(value).Value;

        [TestMethod]
        public void AmountsAreWrittenAndReadBack()
        {
            var (vessel, part, resource) = Example();
            VesselDataUpdater.WriteResources(vessel, new[] { Info(part, resource, 12.25, false) }, 1);
            Assert.AreEqual("12.25", Value(vessel, part, resource, "amount"));
            Assert.AreEqual("False", Value(vessel, part, resource, "flowState"));
        }

        [TestMethod]
        public void AMissingPartOrResourceDoesNotStopTheRest()
        {
            var (vessel, part, resource) = Example();
            VesselDataUpdater.WriteResources(vessel, new[] { Info(1, "Food", 1), Info(part, "NoSuchThing", 1), null, Info(part, resource, double.NaN), Info(part, resource, 3.5) }, 5);
            Assert.AreEqual("3.5", Value(vessel, part, resource, "amount"));
        }

        [TestMethod]
        public void LeftoversBehindTheCountAreNotWritten()
        {
            var (vessel, part, resource) = Example();
            VesselDataUpdater.WriteResources(vessel, new[] { Info(part, resource, 7), Info(part, resource, 99) }, 1);
            Assert.AreEqual("7", Value(vessel, part, resource, "amount"));
        }
    }
}
