# 09 — End-to-End JSON Patch Hand-Off (`Hywe.Core` ↔ `Hyquan`)

Zero-coupling contract connecting `Hywe.Core` (Step 1 warm start + Step 3 deterministic gatekeeper) to `Hyquan` (Step 2 quantum/QAOA patch optimizer) **without** any `.fsproj` `<ProjectReference>` between repositories.

> **Canonical public spec:** The authoritative JSON schemas, exact metric definitions, gatekeeper rules, and reference `VR`/`HR` conformance fixtures live in **`Hywe/spec/patch-handoff/v1/`** (`CONTRACT.md`, `patch-request.schema.json`, `patch-response.schema.json`, and `fixtures/`). The tables below are a quick local summary.

## Workflow

```text
Hywe.Core (Step 1)                     Hyquan (Step 2)                     Hywe.Core (Step 3)
──────────────────                     ───────────────                     ──────────────────
Valid full layout ──► PatchRequest ──► Optimize patch (QAOA/WASM/CLI) ──► PatchResponse
(0 overlaps,          (7–19 active     (exact areas, links,               (accept ONLY if
 all links met)        cells + frozen   compactness / anti-tail)           strictly better)
                       border)
```

## 1. Request Schema (`PatchRequest` v1.0)

| Field | Type | Description |
| :--- | :--- | :--- |
| `schemaVersion` | `string` | `"1.0"` |
| `patchId` | `string` | Unique identifier for tracking/logging (e.g. `"L0-frontier-01"`) |
| `orientation` | `string` | `"VR"` (pointy-top) or `"HR"` (flat-top) |
| `level` | `int` | Floor level index (`0`, `1`, ...) |
| `rooms` | `RoomSpec[]` | `{ id, label, targetCells }` for active rooms inside the patch |
| `requiredLinks` | `int[][]` | Pairs `[roomA, roomB]` that must remain physically adjacent |
| `cells` | `PatchCell[]` | Active hex cells `{ x, y, roomId, frozen }` inside the optimization window |
| `frozenBorder` | `BorderCell[]` | Neighboring fixed cells `{ x, y, roomId }` outside the window (read-only constraints ensuring global connectivity & adjacency stay intact) |

## 2. Response Schema (`PatchResponse` v1.0)

| Field | Type | Description |
| :--- | :--- | :--- |
| `schemaVersion` | `string` | `"1.0"` |
| `patchId` | `string` | Echoed from `PatchRequest` |
| `engine` | `string` | Which solver produced the proposal (e.g. `Hyquan.Cli` or `qsharp-lang WASM`) |
| `orientation` | `string` | `"VR"` or `"HR"` |
| `accepted` | `bool` | `true` only if all constraints hold AND quality strictly improved |
| `reason` | `string` | Plain-English explanation of accept/reject decision |
| `metricsBefore` | `PatchMetrics` | `{ internalBoundaryEdges, tailCells, linksMet, linksTotal, allConnected }` |
| `metricsAfter` | `PatchMetrics` | Same metrics after optimization |
| `cells` | `PatchCell[]` | Proposed cell assignments (identical to input if rejected) |

## 3. Running the Prototype

```powershell
dotnet run --project cli/Hyquan.Cli.fsproj -- --patch-in samples/sample_patch_request.json --patch-out samples/sample_patch_response.json
```

See [samples/sample_patch_request.json](../samples/sample_patch_request.json) for a concrete 7-cell `VR` frontier patch with a 1-hexel tail (`Kitchen` wrapping around `Utility`) that the optimizer cleans up into a compact, zero-tail partition while keeping exact room areas, connectivity, and all required links.
