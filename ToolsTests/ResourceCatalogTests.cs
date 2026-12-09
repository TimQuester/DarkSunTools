using DarkSunRE.Models;
using Xunit;

namespace ToolsTests
{
    public class ResourceCatalogTests
    {
        [Fact]
        public void Ds2MainMenuResourcesHaveRecognizableNames()
        {
            Assert.Equal("DS2 main menu window", ResourceCatalog.GetKnownDisplayName("WIND", 3020));
            Assert.Contains("DS2 main menu button", ResourceCatalog.GetKnownDisplayName("BUTN", 15306));
            Assert.Contains("DS2 main menu icon", ResourceCatalog.GetKnownDisplayName("ICON", 15105));
            Assert.Equal("DS2 main menu panel", ResourceCatalog.GetKnownDisplayName("APFM", 15200));
        }
    }
}
