using DarkSunRE.Services;
using Xunit;

namespace ToolsTests
{
    public class StatusServiceTests
    {
        [Fact]
        public void ClearCommandDismissesCurrentMessage()
        {
            var status = new StatusService();
            status.ShowSuccess("done");

            Assert.True(status.IsVisible);
            Assert.Equal("done", status.CurrentMessage.Message);

            status.ClearCommand.Execute(null);

            Assert.False(status.IsVisible);
            Assert.Null(status.CurrentMessage);
        }

        [Fact]
        public void CopyCommandIsAvailableAndSafeWithoutMessage()
        {
            var status = new StatusService();

            Assert.NotNull(status.CopyCommand);
            status.CopyCommand.Execute(null);
            Assert.Null(status.CurrentMessage);
        }
    }
}
