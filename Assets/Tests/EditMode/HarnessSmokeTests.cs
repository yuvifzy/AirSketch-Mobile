using AirSketch.Sim.Core;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    public class HarnessSmokeTests
    {
        [Test]
        public void SimInfo_ModuleName_IsExpected()
        {
            Assert.That(SimInfo.ModuleName, Is.EqualTo("AirSketch.Sim"));
        }
    }
}
