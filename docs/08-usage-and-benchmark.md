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

### Top-24 Quantum Superposition Sweep (`--top 24`) & Full Gallery (`--svg-dir <dir>`)
Replaces `Hywe`'s 24-`Sqn` sweep with **24 distinct ranked variants** sampled from the QAOA / `BaseSelector` superposition (combine with `--svg best.svg` for the top-ranked layout, `--svg-dir out/` to export **all 24 SVGs + an `index.html` gallery**, or `--json` for structured output):
```powershell
dotnet run --project cli/Hyquan.Cli.fsproj -- --top 24 --svg-dir out "L0(Q=VRCCEE/L=0/W=30/H=30/X=0/E=0/B=0/O=0,0,30,0,30,30,0,30/I=/T=3)(1/12/Foyer)(1.1/12/Living)(1.1.1/18/Dining)(1.1.1.1/15/Kitchen)(1.1.1.1.1/6/Utility)(1.1.1.2/14/Bed-1)(1.1.1.2.1/8/Bath-1)(1.1.1.3/18/Bed-2)(1.1.1.3.1/10/Closet-2)(1.1.1.3.1.1/10/Bath-2)(1.1.1.4/18/Bed-3)(1.1.1.4.1/10/Bath-3)(1.1.1.4.2/11/Closet-3)(1.1.2/12/Staircase)(1.2/12/Study)"
```
Each generated SVG is named `rank_XX_var_YY.svg` alongside `out/index.html` displaying every variant side-by-side with its metrics.

On the 15-room benchmark, **9 / 24 variants** achieved `15/15` rooms and `14/14` parent links with `0` overlaps — and the winner (**`#8`**) hit **every single target at 100%**:
- **`Rooms`: `15 / 15`** | **`Hexels`: `186 / 186`** | **`Links`: `14 / 14`** | **`Exposed`: `100.0%`** | **`Depth`: `2.60 / 4`** | **`Overlaps`: `0`**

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
Runs all **33** dependency-free F# tests covering parity rules, statevector QAOA/Grover amplification, `O(w)` ripple-borrow arithmetic, polygon masking, 6-cycle chain checks, anti-tail triangle compactness, boundary wall-support bias, reserved-slot Grover (`92.6%` in 1 iter), anisotropic 4-staggered-squares geometry, reversible-bond staged release, and `LayoutOutput` tail/exposure/CI reporting.

## 3. Running Q# Circuits & Resource Estimator

### A. Zero-Install Browser WASM (`docs/index.html` → **Live Q# (WASM)** tab)
Open `https://vykrum.github.io/Hyquan/` (uses Microsoft's official `qsharp-lang@1.35.0` WASM compiler directly in your browser — zero Python, zero Node):
- Run or estimate **`SampleBell()`** (verified: `450` phys q, `4 µs`, `rQOPS 4.50M`, `51.1 ms`; `20` shots in `62.6 ms`: `13× [One, One]`, `7× [Zero, Zero]`), **`SampleReservedBaseSelectorSmall()`** (verified: `31` pre/`79` post `d=13`, **`171.90k` phys q**, `3 ms`, `808` T, `202 CCZ`, `0 rot`, `rQOPS 15.19M`), **`SampleMultiRoomPartition7Compact()`** (verified: `18` pre/`49` post `d=13`, **`286.96k` phys q**, `8 ms`, `2.27k` T, `72 CCZ`, `132 rot`, `rQOPS 9.42M`; `10` shots in `255.6 ms` + `24` live shots driving `Layout Studio` in `528.4 ms`), and **`SampleHexelChain5Pointy()`** (verified: `8` pre/`25` post `d=9`, `341.01k` phys q, `104 µs`, `104` T, `8 rot`, `rQOPS 6.94M`; `12` shots in `40.1 ms`).
- In the **Layout Studio** tab, toggle **`Use live Q# WASM (≤3 children)`** to drive child-seed angles from real `SampleMultiRoomPartition7Compact()` measurement shots.

### B. VS Code + Microsoft Quantum Development Kit (QDK)
Open the repo in VS Code with **Microsoft Quantum Development Kit (QDK)** installed, open any file in `src/`, and click the CodeLens link above an entry point:

- **Click `Run` (local Q# simulator, ≤ 16 qubits):**
  - `SampleBaseSelectorSmall()` (`12` qubits) — `src/layout/BaseSelector.qs`
  - `SampleReservedBaseSelectorSmall()` (`12` qubits, `reserved=[1,5,9]`, 1 iter) — `src/layout/BaseSelector.qs`
  - `SampleRingBaseSelector()` (`16` qubits) — `src/layout/BaseSelector.qs`
  - `SampleMultiRoomPartition7Optimized()` (`12` qubits) — `src/MultiRoomPartition.qs`
  - `SampleMultiRoomPartition7Compact()` (`12` qubits + 4 reused ancillas, anti-tail triangle) — `src/MultiRoomPartition.qs`
  - `SampleCompactMultiRoomLayoutSummary()` (full `LayoutReport` in pure Q#) — `src/LayoutOutput.qs`
  - `SampleHexelChain5Pointy()` / `SampleHexelChain5Flat()` (`12` qubits) — `src/HexelChain.qs`
- **Click `Estimate` (Azure Quantum Resource Estimator — pending RE targets to log):**
  - `SampleMultiRoomPartition7Compact()` (`12` logical qubits + 4 reused ancillas) — `src/MultiRoomPartition.qs`
  - `SampleReservedBaseSelectorSmall()` (`12` qubits, 1 iter) — `src/layout/BaseSelector.qs`
  - `EstimateUnboundCoxel50BoundedXY()` (`61` qubits, zero-ancilla wall bias) — `src/UnboundCoxel.qs`
  - `EstimateHexelChain9()` (`24` qubits, 8 steps) — `src/layout/HexelChain.qs`
  - `EstimateSelfAvoidingChain7()` (`18` qubits, 6 steps, no backtracking / no regular hexagon loop) — `src/layout/HexelChain.qs`
  - `SampleMassingStack3L4()` (`12` qubits, 3-story stepped quad tower, tuned `pZeroOh = 91.3%`) — `src/massing/Massing3D.qs`
  - `EstimateMassingStack3L7()` (`21` qubits, 3-story hex tower) — `src/massing/Massing3D.qs`
  - `EstimateMassingStack2L19()` (`38` qubits, 2-story radius-2 volumetric block) — `src/massing/Massing3D.qs`
  - `SampleVentilatedTower2L7()` (`14` qubits, solar + wind) — `src/massing/DaylightAndWind.qs`
  - `EstimateCorePlacement19()` (`19` qubits, dual-core separation) — `src/massing/CirculationAndCore.qs`
  - `EstimateParetoSolarTerrace3L7()` (`21` qubits, multi-objective Pareto) — `src/massing/ParetoMassing.qs`

## 4. Head-to-Head 15-Room Benchmark (24-vs-24 Sweep: `Hyquan.Cli` vs. `Hywe.Core`)

Exact same syntax string:
`L0(Q=VRCCEE/L=0/W=30/H=30/X=0/E=0/B=0/O=0,0,30,0,30,30,0,30/I=/T=3)(1/12/Foyer)(1.1/12/Living)(1.1.1/18/Dining)(1.1.1.1/15/Kitchen)(1.1.1.1.1/6/Utility)(1.1.1.2/14/Bed-1)(1.1.1.2.1/8/Bath-1)(1.1.1.3/18/Bed-2)(1.1.1.3.1/10/Closet-2)(1.1.1.3.1.1/10/Bath-2)(1.1.1.4/18/Bed-3)(1.1.1.4.1/10/Bath-3)(1.1.1.4.2/11/Closet-3)(1.1.2/12/Staircase)(1.2/12/Study)`

| Metric | `Hywe.Core` (24-`Sqn` sweep, best = `VRCWSE`) | `Hyquan.Cli` (`--top 24`, best = `#8`) |
| --- | --- | --- |
| Valid (`15/15` rooms & `14/14` links) | **`24 / 24`** (100%) | `9 / 24` (37.5%) |
| **Exact Target Area** (`186` hexels) | `225 / 186` (+21% gap-fill overgrowth) | **`186 / 186`** (**exact 0% drift**) |
| **Exterior Exposure** | `80.0%` (`12 / 15` rooms) | **`100.0%`** (**`15 / 15` rooms**) |
| **Compactness Index** ($4\pi A/P^2$) | **`0.2031`** (**3.6× more compact**) | `0.0562` |
| **Mean Step Depth** | `3.67` *(note: `HRCWNN` hits `1.43`)* | **`2.60`** (max `4`) |
| **Overlaps** | **`0`** | **`0`** |

*(Top 3 `Hywe.Core` sequences by `Mexel`: `VRCWSE = 75.33`, `VRCCNE = 74.31`, `HRCWNN = 74.19`.)*

**Honest takeaway & exposure caveat:**
- **`Hywe.Core` wins on reliability & compactness** (`24/24` valid, `CI = 0.2031` vs `0.0562`), powered by `Opxel` repair, gap-filling, `compactifyLedger`, `xySwapCompactifyLedger`, and `TreeLinks` rollback.
- **Why `#8` hits `186/186` and `100.0%` exposure:** The `30×30` box holds ~`225` valid hexels, leaving `39` empty cells. Because `Hyquan.Cli` does not fill enclosed gaps, thin empty alleys remain between rooms (e.g. `Bed-1` / `Bed-2` snaking upward), inflating neighbor-absence "exposure" to `100%` while dropping compactness to `CI = 0.0562`. For a more compact valid variant from the same sweep, see **`#17`** (`15/15` rooms, `14/14` links, `170/186` hexels, `CI = 0.1059`, `86.7%` exposed, `mean depth = 2.13`).
- Point-in-polygon checks hex **centers**, so edge cells like `(0, 0)` may slightly straddle the dashed `O=` boundary line.
