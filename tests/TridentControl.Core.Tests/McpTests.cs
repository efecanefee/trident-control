using System.Text.Json.Nodes;
using Xunit;
using Server = TridentControl.Mcp.Program;

namespace TridentControl.Core.Tests;

public class McpTests
{
    private static JsonNode Call(string json) => JsonNode.Parse(Server.Handle(json)!)!;

    [Fact]
    public void Initialize_echoes_protocol_version() =>
        Assert.Equal("2025-06-18", (string?)Call("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""")["result"]!["protocolVersion"]);

    [Fact]
    public void Every_tool_is_marked_read_only() =>
        Assert.All(Call("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""")["result"]!["tools"]!.AsArray(),
            t => Assert.True((bool)t!["annotations"]!["readOnlyHint"]!));

    [Fact]
    public void Notifications_get_no_reply() => Assert.Null(Server.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));

    [Fact]
    public void Unknown_tool_is_an_error() =>
        Assert.Equal(-32602, (int)Call("""{"jsonrpc":"2.0","id":"a","method":"tools/call","params":{"name":"sil"}}""")["error"]!["code"]!);
}
