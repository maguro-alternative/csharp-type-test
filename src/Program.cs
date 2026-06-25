using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Models.Messages;
using BrandedEval.Mock;
using BrandedEval.Tasks;
using BrandedEval.Variants;

// Entry point. Three subcommands:
//   emit         — write each variant's tools/list JSON to disk (offline)
//   mock-demo    — exercise the mock backend in-process (offline)
//   count-tokens — measure each variant's tool-definition token cost (needs ANTHROPIC_API_KEY)

var command = args.Length > 0 ? args[0] : "help";

return command switch
{
    "emit" => Emit(args),
    "mock-demo" => MockDemo(),
    "count-tokens" => await CountTokens(args),
    "tasks" => TasksCmd(args),
    _ => Help(),
};

static int Help()
{
    Console.WriteLine(
        """
        BrandedEval — AI-friendly schema design eval (steps 1+2: generator + mock backend)

        Usage:
          dotnet run -- emit [--out <dir>]      Write per-variant tools/list JSON (default: out/schemas)
          dotnet run -- mock-demo               Run the mock MCP backend in-process and print recorded calls
          dotnet run -- count-tokens [--model opus|sonnet|haiku]
                                                Per-variant tool-definition token cost (needs ANTHROPIC_API_KEY)
          dotnet run -- tasks [--prompts] [--json [--out <file>]]
                                                List tasks + canonical call sequences (offline)

        Variants: V0 baseline, V1 +naming, V2 +doc, V3 +enum, V4 +branded, V5 +examples, V6 all.
        """);
    return 0;
}

static int TasksCmd(string[] args)
{
    var tasks = TaskCatalog.All;

    if (args.Contains("--json"))
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        string json = TaskOps.ToJson(tasks).ToJsonString(options);
        string? outFile = OptionValue(args, "--out");
        if (outFile is null)
        {
            Console.WriteLine(json);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
            File.WriteAllText(outFile, json);
            Console.WriteLine($"Wrote {tasks.Count} tasks to {Path.GetFullPath(outFile)}");
        }
        return 0;
    }

    if (args.Contains("--prompts"))
    {
        foreach (var task in tasks)
        {
            Console.WriteLine($"===== {task.Id} (L{task.Level}) =====");
            Console.WriteLine(TaskOps.BuildPrompt(task));
            Console.WriteLine();
        }
        return 0;
    }

    // Default: id + instruction + resolved canonical sequence (Refs -> concrete objectIds).
    int byLevel = 0;
    foreach (var task in tasks)
    {
        if (task.Level != byLevel)
        {
            byLevel = task.Level;
            Console.WriteLine($"---------- Level {byLevel} ----------");
        }
        Console.WriteLine($"{task.Id}: {task.Instruction}");
        foreach (var call in TaskOps.ResolveCanonical(task))
        {
            string ret = call.Result["objectId"] is { } oid ? $" -> objectId {oid.GetValue<int>()}" : "";
            Console.WriteLine($"    {call.Tool}({call.Arguments.ToJsonString()}){ret}");
        }
    }
    Console.WriteLine();
    Console.WriteLine($"{tasks.Count} tasks. --prompts for full prompts, --json [--out <file>] for the task-definition JSON.");
    return 0;
}

static int Emit(string[] args)
{
    string outDir = OptionValue(args, "--out") ?? Path.Combine("out", "schemas");
    Directory.CreateDirectory(outDir);

    var options = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    Console.WriteLine($"{"variant",-6} {"label",-42} {"tools",5} {"bytes",7}");
    Console.WriteLine(new string('-', 64));

    foreach (var variant in VariantCatalog.All)
    {
        JsonArray tools = SchemaGenerator.BuildVariant(variant);
        string json = tools.ToJsonString(options);
        string path = Path.Combine(outDir, $"{variant}.json");
        File.WriteAllText(path, json);

        Console.WriteLine($"{variant,-6} {VariantCatalog.Label(variant),-42} {tools.Count,5} {json.Length,7}");
    }

    Console.WriteLine();
    Console.WriteLine($"Wrote {VariantCatalog.All.Count} files to {Path.GetFullPath(outDir)}");
    Console.WriteLine("NOTE: 'bytes' is serialized size, a proxy only — use `count-tokens` for real token counts.");
    return 0;
}

static int MockDemo()
{
    var backend = new MockMcpBackend();

    // Simulate the canonical Level-2 task: place a chair, then attach a cup onto it.
    //   add_item(chair) -> objectId X1
    //   add_item(cup)   -> objectId X2
    //   attach(childId = X2, parentId = X1)
    var chair = backend.HandleCall("add_item",
        new JsonObject { ["group"] = 0, ["category"] = 5, ["itemId"] = 12 });
    int chairId = chair["objectId"]!.GetValue<int>();

    var cup = backend.HandleCall("add_item",
        new JsonObject { ["group"] = 1, ["category"] = 3, ["itemId"] = 88 });
    int cupId = cup["objectId"]!.GetValue<int>();

    backend.HandleCall("attach",
        new JsonObject { ["childId"] = cupId, ["parentId"] = chairId });

    Console.WriteLine("Recorded calls (raw material for the judge in step 4):");
    foreach (var call in backend.Calls)
        Console.WriteLine($"  [{call.Index}] {call.Tool}({call.Arguments.ToJsonString()}) -> {call.Result.ToJsonString()}");

    Console.WriteLine();
    Console.WriteLine($"chair objectId = {chairId}, cup objectId = {cupId}");
    Console.WriteLine("Correct chaining: attach used objectIds, not catalog (group/category/itemId).");
    return 0;
}

static async Task<int> CountTokens(string[] args)
{
    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
    {
        Console.Error.WriteLine("count-tokens needs ANTHROPIC_API_KEY (CountTokens is a server call). " +
                                "Use `emit` / `mock-demo` for offline work.");
        return 1;
    }

    string modelArg = OptionValue(args, "--model") ?? "opus";
    Model model = modelArg switch
    {
        "sonnet" => Model.ClaudeSonnet4_6,
        "haiku" => Model.ClaudeHaiku4_5,
        _ => Model.ClaudeOpus4_8,
    };

    var client = new AnthropicClient();

    // Baseline: token count of a minimal request with NO tools. The per-variant
    // tool-definition cost is (with-tools) - (without-tools).
    long baseline = (await client.Messages.CountTokens(new MessageCountTokensParams
    {
        Model = model,
        Messages = [new() { Role = Role.User, Content = "x" }],
    })).InputTokens;

    Console.WriteLine($"model = {modelArg}, baseline (no tools) = {baseline} tokens");
    Console.WriteLine();
    Console.WriteLine($"{"variant",-6} {"label",-42} {"tool tokens",11}");
    Console.WriteLine(new string('-', 62));

    foreach (var variant in VariantCatalog.All)
    {
        var tools = BuildSdkTools(variant);
        long withTools = (await client.Messages.CountTokens(new MessageCountTokensParams
        {
            Model = model,
            Messages = [new() { Role = Role.User, Content = "x" }],
            Tools = [.. tools],
        })).InputTokens;

        Console.WriteLine($"{variant,-6} {VariantCatalog.Label(variant),-42} {withTools - baseline,11}");
    }

    return 0;
}

// Convert the generator's JSON tool definitions into Anthropic SDK Tool objects.
static List<Tool> BuildSdkTools(string variant)
{
    var tools = new List<Tool>();
    foreach (var node in SchemaGenerator.BuildVariant(variant))
    {
        JsonObject obj = node!.AsObject();
        JsonObject schema = obj["input_schema"]!.AsObject();

        var properties = new Dictionary<string, JsonElement>();
        foreach (var kv in schema["properties"]!.AsObject())
            properties[kv.Key] = JsonSerializer.Deserialize<JsonElement>(kv.Value!.ToJsonString());

        var required = new List<string>();
        foreach (var r in schema["required"]!.AsArray())
            required.Add(r!.GetValue<string>());

        tools.Add(new Tool
        {
            Name = obj["name"]!.GetValue<string>(),
            Description = obj["description"]!.GetValue<string>(),
            InputSchema = new() { Properties = properties, Required = required },
        });
    }
    return tools;
}

static string? OptionValue(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
