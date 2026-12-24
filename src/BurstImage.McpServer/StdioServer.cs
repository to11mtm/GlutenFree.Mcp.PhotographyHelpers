using System.Text.Json;
using System.Text.Json.Nodes;
using BurstImage.Core;

namespace BurstImage.McpServer;

/// <summary>
/// TEMPORARY protocol layer: newline-delimited JSON-RPC with the initialize handshake of MCP 2025-11-25 and
/// earlier, and only the methods this server needs. It exists because NuGet was not reachable when the repo was
/// created. Milestone 1 in docs/roadmap.md replaces it with the official ModelContextProtocol package.
/// </summary>
public sealed class StdioServer(ProbeSequenceTool probe, TextReader input, TextWriter output, TextWriter log)
{
    private static readonly string[] Versions = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];

    public void Run()
    {
        while (input.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (Handle(line) is { } reply)
            {
                output.Write(reply.ToJsonString(ProbeSequenceTool.Json) + "\n");
                output.Flush();
            }
        }
    }

    public JsonObject? Handle(string line)
    {
        JsonNode? id = null;
        try
        {
            if (JsonNode.Parse(line) is not JsonObject message) return Error(null, -32600, "Expected one JSON-RPC object.");
            bool isRequest = message.ContainsKey("id");
            id = message["id"]?.DeepClone();
            if (message["method"] is not JsonValue m || !m.TryGetValue(out string? method))
                return isRequest ? Error(id, -32600, "method is missing.") : null;
            if (!isRequest) return null;  // notifications never get a reply
            var p = message["params"] as JsonObject ?? [];
            return method switch
            {
                "initialize" => Result(id, Initialize(p)),
                "ping" => Result(id, []),
                "tools/list" => Result(id, new JsonObject { ["tools"] = new JsonArray(ProbeSequenceTool.Describe()) }),
                "tools/call" => CallTool(id, p),
                _ => Error(id, -32601, "Method not found."),
            };
        }
        catch (JsonException)
        {
            return Error(null, -32700, "Invalid JSON.");
        }
        catch (Exception e)
        {
            log.WriteLine(e);
            return Error(id, -32603, "Internal error; see the server's stderr.");
        }
    }

    private static JsonObject Initialize(JsonObject p)
    {
        string? asked = p["protocolVersion"] is JsonValue v && v.TryGetValue(out string? s) ? s : null;
        return new JsonObject
        {
            ["protocolVersion"] = Versions.Contains(asked) ? asked : Versions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "burst-image-mcp",
                ["version"] = typeof(StdioServer).Assembly.GetName().Version!.ToString(3),
            },
        };
    }

    private JsonObject CallTool(JsonNode? id, JsonObject p)
    {
        if (p["name"] is not JsonValue n || !n.TryGetValue(out string? name) || name != ProbeSequenceTool.Name)
            return Error(id, -32602, "Unknown tool.");
        try
        {
            JsonNode data = probe.Call(p["arguments"] as JsonObject ?? []);
            return Result(id, new JsonObject
            {
                ["content"] = Text(data.ToJsonString(ProbeSequenceTool.Json)),
                ["structuredContent"] = data,
            });
        }
        catch (ToolInputException e)
        {
            return Result(id, new JsonObject { ["content"] = Text(e.Message), ["isError"] = true });
        }
    }

    private static JsonArray Text(string text) => [new JsonObject { ["type"] = "text", ["text"] = text }];

    private static JsonObject Result(JsonNode? id, JsonObject result) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    private static JsonObject Error(JsonNode? id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
