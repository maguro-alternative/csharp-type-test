using System.Text.Json.Nodes;

namespace BrandedEval.Variants;

/// <summary>
/// Renders JSON Schema tool definitions for a given variant (set of levers).
/// This is the "tools/list" payload a variant would expose. KKMCP itself is not
/// touched — this is a standalone generator (see docs/ai-friendly-schema-eval.md).
/// </summary>
public static class SchemaGenerator
{
    /// <summary>Builds the JSON Schema <c>input_schema</c> object for one tool under one variant.</summary>
    public static JsonObject BuildInputSchema(ToolSpec tool, IReadOnlySet<Lever> levers)
    {
        var properties = new JsonObject();
        var required = new JsonArray();

        foreach (var slot in tool.Slots)
        {
            string name = levers.Contains(Lever.Naming) ? slot.SemanticName : slot.PositionalName;

            var prop = new JsonObject { ["type"] = "integer" };

            bool enumApplied = levers.Contains(Lever.Enum) && slot.EnumValues is not null;
            if (enumApplied)
            {
                var values = new JsonArray();
                foreach (var v in slot.EnumValues!) values.Add(v);
                prop["enum"] = values;
            }
            else
            {
                prop["minimum"] = 0;
            }

            if (levers.Contains(Lever.Doc))
                prop["description"] = slot.Description;

            if (levers.Contains(Lever.Branded))
                prop["title"] = $"{slot.TypeTitle} ({slot.BrandedNote})";

            if (levers.Contains(Lever.Examples))
            {
                var examples = new JsonArray();
                foreach (var v in slot.Examples) examples.Add(v);
                prop["examples"] = examples;
            }

            properties[name] = prop;
            if (slot.Required) required.Add(name);
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = required,
        };
    }

    /// <summary>Builds a full tool definition object: name, (constant) description, input_schema.</summary>
    public static JsonObject BuildTool(ToolSpec tool, IReadOnlySet<Lever> levers) => new()
    {
        ["name"] = tool.Name,
        ["description"] = tool.BaseDescription,
        ["input_schema"] = BuildInputSchema(tool, levers),
    };

    /// <summary>Builds the array of all tool definitions for a named variant (the tools/list payload).</summary>
    public static JsonArray BuildVariant(string variant)
    {
        var levers = VariantCatalog.Levers(variant);
        var array = new JsonArray();
        foreach (var tool in ToolCatalog.Tools)
            array.Add(BuildTool(tool, levers));
        return array;
    }
}
