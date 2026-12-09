using System.CommandLine;
using AgShell.Protocol;

namespace AgShell.Ctl.Tests
{
    public class WindowProjectionTests
    {
        [Fact]
        public void ParserRequiresAnIdAndRefusesImplicitScopeWithoutInvokingActions()
        {
            RootCommand root = Commands.Build();
            Command window = root.Subcommands.Single(command => command.Name == "window");
            Command projection = window.Subcommands.Single(command => command.Name == "projection");
            Assert.Equal("agshellctl window projection <id> [--pipe <pipe>] [--json]", Commands.UsageLine(new List<Command> { root, window, projection }));
            Assert.Contains("fresh", projection.Description);
            Assert.NotEmpty(root.Parse("window projection").Errors);
            Assert.NotEmpty(root.Parse("window projection 00000000-0000-0000-0000-000000000000 --window active").Errors);
            Assert.Empty(root.Parse("window projection 00000000-0000-0000-0000-000000000000 --json").Errors);
            Assert.Equal("{\"cmd\":\"window.projection\",\"target\":\"00000000-0000-0000-0000-000000000000\"}", ControlJson.Serialize(Commands.ProjectionRequest("00000000-0000-0000-0000-000000000000")));
        }
    }
}
