namespace BrandedEval.Variants;

/// <summary>
/// A single schema-design lever — the independent variable of the experiment.
/// Each lever maps to one C# language feature (see <c>docs/ai-friendly-schema-eval.md</c>):
///   Naming   → meaningful parameter names
///   Doc      → XML doc comment (///) → JSON Schema "description"
///   Enum     → enum-able axis → JSON Schema "enum"
///   Branded  → readonly struct (nominal typing) → JSON Schema "title" (type name + relation note)
///   Examples → [Example] attribute → JSON Schema "examples"
/// </summary>
public enum Lever
{
    Naming,
    Doc,
    Enum,
    Branded,
    Examples,
}

/// <summary>
/// One argument slot of a tool. Holds every per-lever variant of the slot so the
/// generator can render baseline → fully-decorated forms from a single definition.
/// </summary>
public sealed record Slot(
    string PositionalName, // V0 generic name: p1, p2, ...
    string SemanticName,   // Naming lever: group, category, itemId, parentId, childId
    string TypeTitle,      // Branded lever: GroupId, CategoryId, ItemId, ObjectId
    string Description,    // Doc lever: meaning + relationship between ID kinds
    string BrandedNote,    // Branded lever: short relational note appended to the title
    int[]? EnumValues,     // Enum lever: non-null only for enum-able axes (group)
    int[] Examples,        // Examples lever
    bool Required);

/// <summary>A tool definition: its name, a constant minimal description, and its ordered slots.</summary>
public sealed record ToolSpec(string Name, string BaseDescription, IReadOnlyList<Slot> Slots);

/// <summary>
/// The tools exposed to the model. Kept deliberately minimal at the tool level
/// (the tool-level description is CONSTANT across all variants) so the only thing
/// that changes between variants is the per-property schema richness.
///
/// add_item returns an objectId; attach takes objectId-typed slots. This is what
/// induces the "pass objectId, not catalog group/category/itemId" confusion the
/// eval measures.
/// </summary>
public static class ToolCatalog
{
    private const string ObjectNote = "an add_item return value, not a catalog id";
    private const string CatalogNote = "a catalog id, not an object id";

    public static readonly ToolSpec AddItem = new(
        Name: "add_item",
        // Constant, minimal: names the tool's purpose and that it returns an id,
        // but adds NO disambiguation between the id kinds — that is what the levers do.
        BaseDescription: "Add an item to the scene by catalog reference. Returns an identifier for the newly created object.",
        Slots:
        [
            new Slot("p1", "group", "GroupId",
                "Catalog group id — the top-level grouping of the item in the catalog. Not the identifier of the spawned object.",
                CatalogNote, EnumValues: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], Examples: [0, 1], Required: true),
            new Slot("p2", "category", "CategoryId",
                "Catalog category id within the group. Not the identifier of the spawned object.",
                CatalogNote, EnumValues: null, Examples: [0, 5], Required: true),
            new Slot("p3", "itemId", "ItemId",
                "Catalog item id within the category — which asset to spawn. This is NOT the identifier of the spawned object.",
                CatalogNote, EnumValues: null, Examples: [12, 103], Required: true),
            new Slot("p4", "parentId", "ObjectId",
                "Optional. The objectId of an EXISTING object to attach the new item under. Use a value returned by a previous add_item call — not a group/category/itemId.",
                ObjectNote, EnumValues: null, Examples: [12345], Required: false),
        ]);

    public static readonly ToolSpec Attach = new(
        Name: "attach",
        BaseDescription: "Attach one existing object underneath another existing object.",
        Slots:
        [
            new Slot("p1", "childId", "ObjectId",
                "The objectId of the object to move. Use an objectId returned by add_item — not a catalog group/category/itemId.",
                ObjectNote, EnumValues: null, Examples: [12345], Required: true),
            new Slot("p2", "parentId", "ObjectId",
                "The objectId of the object to attach the child under. Use an objectId returned by add_item — not a catalog group/category/itemId.",
                ObjectNote, EnumValues: null, Examples: [12346], Required: true),
        ]);

    public static readonly IReadOnlyList<ToolSpec> Tools = [AddItem, Attach];
}

/// <summary>
/// The seven variants V0–V6. This is strict OFAT: each of V1–V5 isolates ONE lever
/// against the V0 baseline, and V6 enables all levers (the combined ceiling).
///
/// If you instead want cumulative layering (V2 = naming+doc, V3 = naming+doc+enum, ...)
/// change the sets below — the generator is purely lever-set driven.
/// </summary>
public static class VariantCatalog
{
    public static readonly IReadOnlyList<string> All = ["V0", "V1", "V2", "V3", "V4", "V5", "V6"];

    public static IReadOnlySet<Lever> Levers(string variant) => variant switch
    {
        "V0" => new HashSet<Lever>(),
        "V1" => new HashSet<Lever> { Lever.Naming },
        "V2" => new HashSet<Lever> { Lever.Doc },
        "V3" => new HashSet<Lever> { Lever.Enum },
        "V4" => new HashSet<Lever> { Lever.Branded },
        "V5" => new HashSet<Lever> { Lever.Examples },
        "V6" => new HashSet<Lever> { Lever.Naming, Lever.Doc, Lever.Enum, Lever.Branded, Lever.Examples },
        _ => throw new ArgumentException($"unknown variant '{variant}'"),
    };

    public static string Label(string variant) => variant switch
    {
        "V0" => "baseline (generic names, no descriptions)",
        "V1" => "+naming",
        "V2" => "+doc",
        "V3" => "+enum",
        "V4" => "+branded",
        "V5" => "+examples",
        "V6" => "all levers",
        _ => variant,
    };
}
