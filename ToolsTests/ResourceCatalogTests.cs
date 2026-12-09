using DarkSunRE.Models;
using Xunit;

namespace ToolsTests
{
    public class ResourceCatalogTests
    {
        [Fact]
        public void Ds2MainMenuResourcesHaveRecognizableNames()
        {
            Assert.Equal("DS2 main menu window", ResourceCatalog.GetKnownDisplayName("WIND", 19500));
            Assert.Contains("START GAME", ResourceCatalog.GetKnownDisplayName("BUTN", 19300));
            Assert.Contains("START GAME", ResourceCatalog.GetKnownDisplayName("ICON", 19111));
            Assert.Equal("DS2 main menu panel", ResourceCatalog.GetKnownDisplayName("APFM", 19200));
        }
    }
}
