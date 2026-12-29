# 08 — Usage Guide & Head-to-Head 15-Room Benchmark

Exact steps to execute `Hyquan` (CLI, JSON, SVG, tests, and VS Code QDK Resource Estimator) plus the side-by-side 15-room comparison against `Hywe.Core`.

## 1. Running `Hyquan.Cli` (Exact `Hywe` Syntax → Hygrid Coordinates)

Zero Python, zero `Hywe.Core` reference, pure .NET 11 (`cli/Hyquan.Cli.fsproj`).

### Human-Readable Output (with Metrics & `HexelChain` Spine)
```powershell
dotnet run --project cli/Hyquan.Cli.fsproj -- "L0(Q=VRCCEE/E=2,0/X=1.0/O=-8,-8,8,-8,8,8,-8,8/I=1,-1,3,-1,3,1,1,1)(1/12/Foyer)(1.1/10/Living)(1.2/10/Study)L1(Q=VRCCEE/B=0,0)(1/10/Landing)(1.1/8/Suite)(1.2/8/Bath)"
```

### Structured JSON Output (`--json`)
```powershell
dotnet run --project cli/Hyquan.Cli.fsproj -- --json "L0(Q=VRCCEE/O=-10,-10,10,-10,10,10,-10,10)(1/6/Core)(1.1/6/A)(1.2/6/B)"
```

### Visual SVG Preview (`--svg <path>`)
```powershell
dotnet run --project cli/Hyquan.Cli.fsproj -- --svg out.svg "L0(Q=VRCCEE/O=-16,-16,16,-16,16,16,-16,16/I=1,-1,3,-1,3,1,1,1)(1/12/Foyer)(1.1/12/Living)(1.1.1/14/Dining)(1.1.1.1/12/Kitchen)(1.1.1.2/10/Bed-1)(1.1.1.3/10/Bed-2)(1.2/10/Study)"
```
Renders colored `VR`/`HR` hex cells with room labels, dashed `O=` outer boundary, shaded `I=` obstacle islands, and the yellow `HexelChain` spine overlay.

### Supported Syntax Features
- `L#` / `N#` multi-level markers (with automatic `L0 → L1` / `N#` footprint inheritance when `O=` is omitted)
- `Q=` orientation (`VR*` pointy-top, `HR*` flat-top)
- `O=` outer boundary polygon & `I=` semicolon-delimited island polygons
- `E=` / `B=` anchor coordinates (snapped to nearest allowed cell)
- `X=` explicit scale factor + automatic capacity fit inside `O=` / inherited footprint
- 3-, 4-, and 5-part node tokens `(ID/Area/Label[/Extrusion][/B=Base])`

## 2. Running Verification Tests (.NET 11)
```powershell
dotnet test tests/Hyquan.Tests.fsproj
```
Runs all **23** dependency-free F# tests covering parity rules, statevector QAOA/Grover amplification, `O(w)` ripple-borrow arithmetic, polygon masking, 6-cycle chain checks, and `HyweSyntax` parsing.

## 3. Running Q# Circuits & Resource Estimator (VS Code QDK)
Open the repo in VS Code with **Microsoft Quantum Development Kit (QDK)** installed, open any file in `src/`, and click the CodeLens link above an entry point:

- **Click `Run` (local Q# simulator, ≤ 16 qubits):**
  - `SampleBaseSelectorSmall()` (`12` qubits) — `src/BaseSelector.qs`
  - `SampleRingBaseSelector()` (`16` qubits) — `src/BaseSelector.qs`
  - `SampleMultiRoomPartition7Optimized()` (`12` qubits) — `src/MultiRoomPartition.qs`
  - `SampleHexelChain5Pointy()` / `SampleHexelChain5Flat()` (`12` qubits) — `src/HexelChain.qs`
- **Click `Estimate` (Azure Quantum Resource Estimator, new chain targets):**
  - `EstimateHexelChain9()` (`24` qubits, 8 steps) — `src/HexelChain.qs`
  - `EstimateSelfAvoidingChain7()` (`18` qubits, 6 steps, no backtracking / no regular hexagon loop) — `src/HexelChain.qs`

## 4. Head-to-Head 15-Room Benchmark (`Hyquan.Cli` vs. `Hywe.Core`)

Exact same syntax string:
`L0(Q=VRCCEE/L=0/W=30/H=30/X=0/E=0/B=0/O=0,0,30,0,30,30,0,30/I=/T=3)(1/12/Foyer)(1.1/12/Living)(1.1.1/18/Dining)(1.1.1.1/15/Kitchen)(1.1.1.1.1/6/Utility)(1.1.1.2/14/Bed-1)(1.1.1.2.1/8/Bath-1)(1.1.1.3/18/Bed-2)(1.1.1.3.1/10/Closet-2)(1.1.1.3.1.1/10/Bath-2)(1.1.1.4/18/Bed-3)(1.1.1.4.1/10/Bath-3)(1.1.1.4.2/11/Closet-3)(1.1.2/12/Staircase)(1.2/12/Study)`

| Metric | `Hyquan.Cli` (Quantum-seeded + Global Ledger) | `Hywe.Core` (Production + `Opxel` repair/swaps) |
| --- | --- | --- |
| Rooms Created | `14 / 15` (`Utility` starved behind `Kitchen` @ `1/15`) | **`15 / 15`** (`AllCreated = true`) |
| Hexels Placed | `166 / 186` (`89.2%`) | **`AreaScore = 97.11`** |
| Parent-Child Links | `13 / 14` | **`14 / 14`** (`AllAdj = true`) |
| Overlaps | **`0`** | **`0`** |
| Exposure | **`14 / 15` (`93.3%`)** | `ExpScore = 65.78` |
| Compactness / Syntax | `CI = 0.0815`, `stepDepth mean=2.71, max=5` | `Comp = 51.54`, `Syn = 84.58`, **`Total = 71.49`** |

**Honest takeaway:** On small-to-medium nested branches (like the 7-room, 4-level bounded layout), `Hyquan.Cli` hits `7/7` rooms, `80/80` hexels, `6/6` parent links, `100%` exposure, and `0` overlaps. At 15-room density inside a tight `30×30` box, `Kitchen` got pinched at `(12, 0)` without donor rebalancing—confirming exactly why `Hywe.Core`'s `Opxel` repair/rebalancing + `TreeLinks` rollback remain essential for production-scale layouts.
