# BrandedEval — AI-friendly schema design eval

does the way a C# MCP tool schema is *expressed* (naming / doc comments / enum /
branded types / examples) change how reliably an AI agent fills in ID arguments?

This repo currently implements **steps 1–3** of that plan:

1. **Variant schema generator** — emits the `add_item` / `attach` tool schemas in 7 variants.
2. **Mock MCP backend** — in-process; records the model's arguments and returns canned results.
3. **Task set** — 13 tasks (Level 1×3 / 2×5 / 3×5) each with a canonical expected call sequence.

Steps 4–6 (manual tool-use loop + Batch, pilot, analysis) are not built yet — see *Next steps*.

## Requirements

.NET 8 SDK. Installed locally to `~/.dotnet` during setup; if it is not on your `PATH`:

```sh
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
```

## Run

```sh
dotnet run -- emit                       # write per-variant tools/list JSON to out/schemas/
dotnet run -- mock-demo                  # exercise the mock backend, print recorded calls
dotnet run -- count-tokens               # per-variant tool-definition token cost (needs ANTHROPIC_API_KEY)
dotnet run -- count-tokens --model haiku # …for a different model (opus | sonnet | haiku)
dotnet run -- tasks                      # list tasks + canonical (objectId-resolved) call sequences
dotnet run -- tasks --prompts            # the full user prompt sent for each task
dotnet run -- tasks --json --out out/tasks.json  # task-definition JSON (deliverable)
```

`emit` and `mock-demo` are fully offline. `count-tokens` calls the Anthropic
`CountTokens` endpoint (needs a key; the count-tokens endpoint itself is not billed).

## The independent variable: levers → C# features

The experiment varies one thing — **how the schema is expressed** — across five levers,
each mapping to a C# language feature (`src/Variants/Levers.cs`):

| Lever | C# feature | JSON Schema effect |
|---|---|---|
| Naming | meaningful parameter names | `p1…` → `group` / `category` / `itemId` / `parentId` |
| Doc | XML doc comment (`///`) | property `description` (meaning + which id is which) |
| Enum | enum-able axis → `enum` | `enum` constraint on `group` |
| Branded | `readonly struct` (nominal typing) | property `title` = type name + relation note (`ObjectId (…)`) |
| Examples | `[Example]` attribute | property `examples` |

### Variants (V0–V6)

Strict **OFAT** (one factor at a time): V1–V5 each isolate a single lever against the
V0 baseline; V6 enables all of them.

| Variant | Levers |
|---|---|
| V0 | baseline — generic names `p1…p4`, no descriptions |
| V1 | +naming |
| V2 | +doc |
| V3 | +enum |
| V4 | +branded |
| V5 | +examples |
| V6 | all |

> If you'd rather have **cumulative** layering (V2 = naming+doc, V3 = naming+doc+enum, …),
> edit the lever sets in `VariantCatalog.Levers` — the generator is purely lever-set driven.

## Design decisions worth knowing

- **The tool-level `description` is held constant across all variants.** It names the
  tool's purpose and that `add_item` returns an identifier, but adds *no* disambiguation
  between the id kinds. That disambiguation is exactly what the property-level levers
  add — so V0 is a usable-but-confusable control, not a broken one.
- **The mock backend has no MCP transport.** The eval harness will call the Messages API
  directly (manual tool-use loop), so "tools/list" is just the generated schema and
  "tools/call" is an in-process recorder that returns `{objectId: <incrementing>}`. The
  game/Studio is never launched. KKMCP itself is not modified.
- **`add_item` returns an objectId; `attach` consumes objectId-typed slots.** This is what
  induces the target error — passing a catalog `group`/`category`/`itemId` where an
  `objectId` belongs.
- **`emit`'s `bytes` column is a proxy.** Real token cost (and the V0→V6 token-growth
  table the talk needs) comes from `count-tokens`.

## Layout

```
src/Variants/Levers.cs            Lever enum, Slot/ToolSpec model, tool catalog, V0–V6 definitions
src/Variants/SchemaGenerator.cs   Lever set → JSON Schema tool definitions
src/Mock/MockMcpBackend.cs        In-process tools/call recorder + canned responses
src/Tasks/TaskModel.cs            Arg/ExpectedCall/TaskDef model, prompt builder, canonical resolver, JSON export
src/Tasks/TaskCatalog.cs          The 13 tasks (Level 1–3)
src/Program.cs                    CLI: emit | mock-demo | count-tokens | tasks
out/schemas/                      Generated tools/list JSON, one file per variant
out/tasks.json                    Exported task definitions
```

### Task set design (step 3)

- **Expected sequences are symbolic.** `objectId` is assigned at runtime, so an expected
  argument is either a `LiteralArg` (a catalog `group`/`category`/`itemId` value, with its
  `ArgKind`) or a `RefArg` (the `objectId` returned by an earlier call). `tasks` resolves
  these against the mock to print the concrete canonical sequence; the judge (step 4) uses
  the same structure to classify each filled slot as correct / mis-assigned (and against
  which other ID kind) / other.
- **Prompts are neutral.** Each prompt carries only the catalog table + the instruction —
  no hint that `parentId` wants an `objectId`. Disambiguating that is the schema levers' job.
- **Two chaining shapes** exercise both objectId-consuming slots: `attach(childId, parentId)`
  and `add_item(..., parentId)`. Level 3 keeps several objectIds live at once so the
  "which objectId goes where" confusion is maximized.

## Next steps (from the plan)

4. C# eval harness: manual tool-use loop (record raw `tool_use` per slot) + Batch API
   submission keyed by `custom_id = {variant}_{model}_{task}_{trial}` + the judge
   (per-slot ID-kind mis-assignment rate).
5. Pilot to fix N and variance.
6. Full run → analysis → report (step-graph, lever ranking, accuracy×token scatter).
