using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using BurstImage.Core;

namespace BurstImage.McpServer;

/// <summary>The probe_sequence contract: name, schema, argument parsing. It has no protocol code, so it survives the move to the SDK.</summary>
public sealed class ProbeSequenceTool(AllowedRoots roots)
{
    public const string Name = "probe_sequence";

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static JsonObject Describe() => JsonNode.Parse("""
        {
          "name": "probe_sequence",
          "title": "Probe an image sequence",
          "description": "Lists the JPEG files of one folder in natural file name order. Reports pixel size, whether each file is complete (ends with FF D9), capture time with subseconds, gaps between frames, exposure and focal length. Reads only; call it first, and check 'ready' before processing.",
          "inputSchema": {
            "type": "object",
            "properties": {
              "folder": { "type": "string", "description": "Absolute path of a folder inside one of the server's allowed roots." },
              "pattern": { "type": "string", "description": "File name patterns separated by ';'. Default: *.jpg;*.jpeg" },
              "expected_count": { "type": "integer", "minimum": 1, "description": "Number of files that should be there. 'ready' is false until it matches." }
            },
            "required": ["folder"],
            "additionalProperties": false
          },
          "annotations": { "readOnlyHint": true, "openWorldHint": false }
        }
        """)!.AsObject();

    public JsonNode Call(JsonObject args)
    {
        foreach (var (key, _) in args)
            if (key is not ("folder" or "pattern" or "expected_count")) throw new ToolInputException($"Unknown argument: {key}");
        var result = new SequenceProbe(roots).Probe(
            Get<string>(args, "folder") ?? throw new ToolInputException("folder is required."),
            Get<string>(args, "pattern"),
            args["expected_count"] is null ? null : Get<int>(args, "expected_count"));
        return JsonSerializer.SerializeToNode(result, Json)!;
    }

    private static T? Get<T>(JsonObject args, string key)
    {
        if (args[key] is not { } node) return default;
        return node is JsonValue v && v.TryGetValue(out T? value) ? value : throw new ToolInputException($"{key} has the wrong type.");
    }
}
