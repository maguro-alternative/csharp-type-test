# BrandedEval — AI-friendly schema design eval

Verification harness for [`KKMCP/docs/ai-friendly-schema-eval.md`](../KKMCP/docs/ai-friendly-schema-eval.md):
does the way a C# MCP tool schema is *expressed* (naming / doc comments / enum /
branded types / examples) change how reliably an AI agent fills in ID arguments?

This repo currently implements **steps 1 + 2** of that plan:

1. **Variant schema generator** — emits the `add_item` / `attach` tool schemas in 7 variants.
2. **Mock MCP backend** — in-process; records the model's arguments and returns canned results.

Steps 3–6 (task set, manual tool-use loop + Batch, pilot, analysis) are not built yet — see *Next steps*.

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
src/Program.cs                    CLI: emit | mock-demo | count-tokens
out/schemas/                      Generated tools/list JSON, one file per variant (gitignored-ish)
```

## Next steps (from the plan)

3. Task set (Level 1–3) with expected canonical call sequences.
4. C# eval harness: manual tool-use loop (record raw `tool_use` per slot) + Batch API
   submission keyed by `custom_id = {variant}_{model}_{task}_{trial}` + the judge
   (per-slot ID-kind mis-assignment rate).
5. Pilot to fix N and variance.
6. Full run → analysis → report (step-graph, lever ranking, accuracy×token scatter).
