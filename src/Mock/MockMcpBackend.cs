using System.Text.Json.Nodes;

namespace BrandedEval.Mock;

/// <summary>One recorded tool invocation: the tool name, the arguments the model produced, and the canned result returned.</summary>
public sealed record RecordedCall(int Index, string Tool, JsonObject Arguments, JsonObject Result);

/// <summary>
/// In-process mock of the KKMCP backend. The game/Studio is NOT launched — we only
/// care whether the model produces the correct arguments, not whether they execute.
///
/// This is the "mock MCP backend" from the plan, minus any transport: the eval
/// harness talks to the Anthropic Messages API directly (manual tool-use loop), so
/// there is no MCP socket. The backend's two responsibilities are:
///   * tools/list  → supplied by <see cref="BrandedEval.Variants.SchemaGenerator"/>.
///   * tools/call  → <see cref="HandleCall"/>: record the arguments, return a fixed
///                   success payload. add_item returns an incrementing objectId so
///                   later calls (attach/move/delete) can be made to reference it,
///                   which is what surfaces objectId-vs-(group/category/itemId) confusion.
/// </summary>
public sealed class MockMcpBackend
{
    private int _nextObjectId;
    private readonly List<RecordedCall> _calls = new();

    public MockMcpBackend(int firstObjectId = 12345) => _nextObjectId = firstObjectId;

    /// <summary>Every call the model made, in order — the raw material for the judge (step 4).</summary>
    public IReadOnlyList<RecordedCall> Calls => _calls;

    /// <summary>tools/call: record the arguments and return a deterministic success result.</summary>
    public JsonObject HandleCall(string toolName, JsonObject arguments)
    {
        JsonObject result = toolName switch
        {
            "add_item" => new JsonObject { ["objectId"] = _nextObjectId++ },
            "attach" => new JsonObject { ["ok"] = true },
            _ => new JsonObject { ["ok"] = true },
        };

        _calls.Add(new RecordedCall(
            _calls.Count,
            toolName,
            (JsonObject)arguments.DeepClone(),
            (JsonObject)result.DeepClone()));

        return result;
    }

    /// <summary>Convenience overload taking/returning JSON strings (the shape the tool-use loop will use).</summary>
    public string HandleCallJson(string toolName, string argumentsJson)
    {
        var args = JsonNode.Parse(argumentsJson)?.AsObject() ?? new JsonObject();
        return HandleCall(toolName, args).ToJsonString();
    }

    public void Reset()
    {
        _calls.Clear();
        _nextObjectId = 12345;
    }
}
