using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgShell.Protocol.Tests
{
    public class WindowProjectionTests
    {
        [Fact]
        public void AllProjectionFieldsAreRequiredAndZeroFalseRoundTrip()
        {
            ControlWindowProjection dto = new ControlWindowProjection
            {
                SchemaVersion = 1, WindowId = Guid.NewGuid().Wire(), Open = true, OwnerHwnd = "0xFEDCBA9876543210",
                RegistryRowCount = 0, WorkspaceCount = 0, SessionCount = 0, Zoomed = false, Minimized = false, Fullscreen = false,
            };
            string wire = ControlJson.Serialize(ControlResponse.Success(new ControlResult { WindowProjection = dto }));
            Assert.Equal(dto, ControlJson.DeserializeResponse(wire).Result!.WindowProjection);
            JsonObject projection = JsonNode.Parse(wire)!["result"]!["windowProjection"]!.AsObject();
            Assert.Equal(10, projection.Count);
            foreach (string name in projection.Select(pair => pair.Key).ToArray())
            {
                JsonNode missing = JsonNode.Parse(wire)!;
                missing["result"]!["windowProjection"]!.AsObject().Remove(name);
                Assert.Throws<JsonException>(() => ControlJson.DeserializeResponse(missing.ToJsonString()));
            }
        }
    }
}
