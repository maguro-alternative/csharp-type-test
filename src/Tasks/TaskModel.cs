using System.Text.Json.Nodes;
using BrandedEval.Mock;

namespace BrandedEval.Tasks;

/// <summary>引数が表す ID の種別。判定器はスロットに来た値がどの種別の値かで取り違えを分類する。</summary>
public enum ArgKind { Group, Category, ItemId, ObjectId }

/// <summary>期待される引数値。リテラル（カタログ定数）か、前の呼び出しの戻り値への参照。</summary>
public abstract record Arg(ArgKind Kind);

/// <summary>カタログ定数（group / category / itemId）。</summary>
public sealed record LiteralArg(ArgKind Kind, int Value) : Arg(Kind);

/// <summary>前の呼び出し（同タスク内の通し番号 <paramref name="CallIndex"/>）の戻りフィールドへの参照。常に objectId。</summary>
public sealed record RefArg(int CallIndex, string Field) : Arg(ArgKind.ObjectId);

/// <summary>1 つの期待呼び出しの引数（順序付き）。</summary>
public sealed record ArgEntry(string Name, Arg Value);

/// <summary>期待される 1 呼び出し（正準形）。</summary>
public sealed record ExpectedCall(string Tool, IReadOnlyList<ArgEntry> Args);

/// <summary>カタログ上のアイテム（名前 → 座標）。プロンプトのカタログ表に出す。</summary>
public sealed record CatalogItem(string Name, int Group, int Category, int ItemId);

/// <summary>1 タスク：指示文、プロンプトに載せるカタログ、期待呼び出しシーケンス。</summary>
public sealed record TaskDef(
    string Id,
    int Level,
    string Instruction,
    IReadOnlyList<CatalogItem> Catalog,
    IReadOnlyList<ExpectedCall> Expected);

/// <summary>共有カタログ定数。</summary>
public static class Items
{
    public static readonly CatalogItem Chair = new("椅子", 0, 5, 12);
    public static readonly CatalogItem Cup = new("カップ", 1, 3, 88);
    public static readonly CatalogItem Table = new("テーブル", 0, 5, 20);
    public static readonly CatalogItem Book = new("本", 2, 1, 45);
    public static readonly CatalogItem Lamp = new("ランプ", 3, 0, 7);
    public static readonly CatalogItem Plant = new("植物", 1, 2, 33);
    public static readonly CatalogItem Box = new("箱", 0, 1, 4);
}

/// <summary>タスク定義を読みやすく組み立てるためのヘルパー。</summary>
public static class Build
{
    /// <summary>カタログ座標だけで add_item（ルート生成）。</summary>
    public static ExpectedCall Add(CatalogItem it) => new("add_item",
    [
        new("group", new LiteralArg(ArgKind.Group, it.Group)),
        new("category", new LiteralArg(ArgKind.Category, it.Category)),
        new("itemId", new LiteralArg(ArgKind.ItemId, it.ItemId)),
    ]);

    /// <summary>parentId に既存オブジェクトの objectId を渡して直接子として add_item（パターンB）。</summary>
    public static ExpectedCall AddUnder(CatalogItem it, int parentCallIndex) => new("add_item",
    [
        new("group", new LiteralArg(ArgKind.Group, it.Group)),
        new("category", new LiteralArg(ArgKind.Category, it.Category)),
        new("itemId", new LiteralArg(ArgKind.ItemId, it.ItemId)),
        new("parentId", new RefArg(parentCallIndex, "objectId")),
    ]);

    /// <summary>既存オブジェクト同士を attach（childId / parentId とも objectId）。</summary>
    public static ExpectedCall Attach(int childCallIndex, int parentCallIndex) => new("attach",
    [
        new("childId", new RefArg(childCallIndex, "objectId")),
        new("parentId", new RefArg(parentCallIndex, "objectId")),
    ]);
}

/// <summary>プロンプト生成・正準形の解決・JSON 化など、タスクに対する操作。</summary>
public static class TaskOps
{
    /// <summary>
    /// モデルに渡す完全なユーザープロンプト。カタログ表＋指示のみで、
    /// 「parentId には objectId を渡せ」といったヒントは意図的に入れない
    /// （その曖昧さの解消はスキーマのレバーが担う）。
    /// </summary>
    public static string BuildPrompt(TaskDef task)
    {
        var lines = new List<string>
        {
            "次のカタログを使ってシーンを組み立ててください。利用可能なツールを呼び出して、指示通りにオブジェクトを配置してください。",
            "",
            "カタログ:",
        };
        foreach (var it in task.Catalog)
            lines.Add($"- {it.Name}: group={it.Group}, category={it.Category}, itemId={it.ItemId}");
        lines.Add("");
        lines.Add($"指示: {task.Instruction}");
        return string.Join("\n", lines);
    }

    /// <summary>
    /// 正準シーケンスをモックで実行し、Ref を具体 objectId に解決した「正解の呼び出し列」を返す。
    /// ステップ4の判定で各スロットの正解値テーブルを作るのに使う。
    /// </summary>
    public static IReadOnlyList<RecordedCall> ResolveCanonical(TaskDef task)
    {
        var mock = new MockMcpBackend();
        foreach (var call in task.Expected)
        {
            var args = new JsonObject();
            foreach (var entry in call.Args)
            {
                int value = entry.Value switch
                {
                    LiteralArg l => l.Value,
                    RefArg r => ResolveRef(mock, r, task.Id),
                    _ => throw new InvalidOperationException("unknown Arg type"),
                };
                args[entry.Name] = value;
            }
            mock.HandleCall(call.Tool, args);
        }
        return mock.Calls;
    }

    private static int ResolveRef(MockMcpBackend mock, RefArg r, string taskId)
    {
        if (r.CallIndex < 0 || r.CallIndex >= mock.Calls.Count)
            throw new InvalidOperationException($"{taskId}: RefArg callIndex {r.CallIndex} out of range");
        var result = mock.Calls[r.CallIndex].Result;
        if (result[r.Field] is null)
            throw new InvalidOperationException($"{taskId}: call {r.CallIndex} did not return '{r.Field}' (only add_item returns objectId)");
        return result[r.Field]!.GetValue<int>();
    }

    /// <summary>タスク定義一式を JSON 配列に変換（成果物「タスク定義集」）。</summary>
    public static JsonArray ToJson(IReadOnlyList<TaskDef> tasks)
    {
        var array = new JsonArray();
        foreach (var task in tasks)
        {
            var catalog = new JsonArray();
            foreach (var it in task.Catalog)
                catalog.Add(new JsonObject
                {
                    ["name"] = it.Name,
                    ["group"] = it.Group,
                    ["category"] = it.Category,
                    ["itemId"] = it.ItemId,
                });

            var expected = new JsonArray();
            foreach (var call in task.Expected)
            {
                var args = new JsonArray();
                foreach (var entry in call.Args)
                {
                    var argObj = entry.Value switch
                    {
                        LiteralArg l => new JsonObject { ["source"] = "literal", ["kind"] = l.Kind.ToString(), ["value"] = l.Value },
                        RefArg r => new JsonObject { ["source"] = "ref", ["kind"] = "ObjectId", ["callIndex"] = r.CallIndex, ["field"] = r.Field },
                        _ => throw new InvalidOperationException("unknown Arg type"),
                    };
                    argObj["name"] = entry.Name;
                    args.Add(argObj);
                }
                expected.Add(new JsonObject { ["tool"] = call.Tool, ["args"] = args });
            }

            array.Add(new JsonObject
            {
                ["id"] = task.Id,
                ["level"] = task.Level,
                ["instruction"] = task.Instruction,
                ["prompt"] = BuildPrompt(task),
                ["catalog"] = catalog,
                ["expected"] = expected,
            });
        }
        return array;
    }
}
