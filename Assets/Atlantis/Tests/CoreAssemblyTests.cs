using Atlantis.Core;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public class CoreAssemblyTests
    {
        [Test]
        public void CoreMarkerIsDefinedInCoreAssembly()
        {
            Assert.That(typeof(CoreAssemblyMarker).Assembly.GetName().Name, Is.EqualTo("Atlantis.Core"));
        }
    }
}
