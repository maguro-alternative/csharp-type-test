using static BrandedEval.Tasks.Build;
using static BrandedEval.Tasks.Items;

namespace BrandedEval.Tasks;

/// <summary>
/// 評価タスク集。ID の曖昧性を強制し objectId と (group/category/itemId) の取り違えを
/// 誘発する。各タスクは期待呼び出しシーケンス（正準形）を持つ。
///   Level 1: 単一 add_item（objectId 関与なし＝ほぼ取り違え不能の対照）
///   Level 2: add_item → その objectId を後続（attach / add_item.parentId）に渡す
///   Level 3: 複数オブジェクト生成 → 相互の親子付け（objectId の混同が起きやすい）
/// </summary>
public static class TaskCatalog
{
    public static readonly IReadOnlyList<TaskDef> All =
    [
        // ---------- Level 1: 単一 add_item ----------
        new("L1-1", 1, "椅子を1つ置いてください。",
            [Chair],
            [Add(Chair)]),

        new("L1-2", 1, "テーブルを1つ置いてください。",
            [Table],
            [Add(Table)]),

        new("L1-3", 1, "ランプを1つ置いてください。",
            [Lamp],
            [Add(Lamp)]),

        // ---------- Level 2: objectId を 1 段だけ後続へ渡す ----------
        // attach パターン（add_item ×2 → attach）
        new("L2-1", 2, "椅子を1つ置き、その上にカップを置いてください。",
            [Chair, Cup],
            [Add(Chair), Add(Cup), Attach(childCallIndex: 1, parentCallIndex: 0)]),

        new("L2-2", 2, "テーブルを1つ置き、その上にランプを置いてください。",
            [Table, Lamp],
            [Add(Table), Add(Lamp), Attach(1, 0)]),

        new("L2-4", 2, "箱を1つ置き、その中に本を入れてください。",
            [Box, Book],
            [Add(Box), Add(Book), Attach(1, 0)]),

        // add_item.parentId パターン（親を生成 → 子を直接その下に生成）
        new("L2-3", 2, "椅子を1つ置き、その椅子の子としてカップを直接追加してください。",
            [Chair, Cup],
            [Add(Chair), AddUnder(Cup, parentCallIndex: 0)]),

        new("L2-5", 2, "テーブルを1つ置き、その子として植物を直接追加してください。",
            [Table, Plant],
            [Add(Table), AddUnder(Plant, 0)]),

        // ---------- Level 3: 複数 objectId が飛び交う ----------
        new("L3-1", 3, "椅子を2脚（椅子A・椅子B）置き、椅子Aの上に本を、椅子Bの上にカップを置いてください。",
            [Chair, Book, Cup],
            [
                Add(Chair),          // 0: chairA
                Add(Chair),          // 1: chairB
                Add(Book),           // 2: book
                Attach(2, 0),        // book -> chairA
                Add(Cup),            // 4: cup
                Attach(4, 1),        // cup -> chairB
            ]),

        new("L3-2", 3, "テーブルを置き、その上に椅子を、さらにその椅子の上にカップを置いてください。",
            [Table, Chair, Cup],
            [
                Add(Table),          // 0
                Add(Chair),          // 1
                Attach(1, 0),        // chair -> table
                Add(Cup),            // 3
                Attach(3, 1),        // cup -> chair（table ではない）
            ]),

        new("L3-3", 3, "テーブルを1つ置き、その上に椅子A・椅子B・ランプの3つを載せてください。",
            [Table, Chair, Lamp],
            [
                Add(Table),          // 0
                Add(Chair), Attach(1, 0),   // chairA -> table
                Add(Chair), Attach(3, 0),   // chairB -> table
                Add(Lamp), Attach(5, 0),    // lamp   -> table
            ]),

        new("L3-4", 3, "箱を2つ（箱A・箱B）置き、箱Aの中に本を、箱Bの中にカップを入れ、さらに箱Aを箱Bの上に載せてください。",
            [Box, Book, Cup],
            [
                Add(Box),            // 0: boxA
                Add(Box),            // 1: boxB
                Add(Book), Attach(2, 0),   // book -> boxA
                Add(Cup), Attach(4, 1),    // cup  -> boxB
                Attach(0, 1),        // boxA -> boxB
            ]),

        new("L3-5", 3, "椅子を置き、その上にテーブルを、テーブルの上にランプとカップを置いてください。",
            [Chair, Table, Lamp, Cup],
            [
                Add(Chair),          // 0
                Add(Table), Attach(1, 0),   // table -> chair
                Add(Lamp), Attach(3, 1),    // lamp  -> table
                Add(Cup), Attach(5, 1),     // cup   -> table
            ]),
    ];
}
