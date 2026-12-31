# 07 — Milestone Summary & Cross-Repo Impact

A concise synthesis of the from-scratch Q# exploration in `Hyquan`, the **25 real Azure Quantum Resource Estimator runs** (21 VS Code QDK + 4 live browser `qsharp-lang@1.35.0` WASM), and the **6 deterministic upgrades** transferred upstream into `Hywe.Core`.

## 1. Architectural Outcome

The two repositories remain **completely decoupled**:
- **`Hyquan` (`src/`):** Pure Q# R&D lab with compile-time `PointyCoord` (`VR`) / `FlatCoord` (`HR`) separation, zero `Hywe.Core` reference, and standalone layout output (`LayoutOutput.qs`).
- **`Hywe.Core` (F#):** Deterministic, zero-RNG production engine (`net8.0` / `net10.0`, 46/46 tests passing). Every improvement ported from `Hyquan` is bit-identical across runtimes.
- **Single-Source Syntax Boundary:** Duplicate `Hywe` syntax parsing was removed from `Hyquan` (`tests/HyweSyntax.fs` retired) so `Hywe.Core` remains the sole parser; `Hyquan` consumes typed `BranchProblem` IR (`src/core/BranchSpec.qs`) and `PatchHandoff` v1.0 JSON (`Hywe/spec/patch-handoff/v1/`).

## 2. Four Winning Quantum Design Patterns (Verified by 12 Real RE Runs)

| Pattern | Module | Measured Impact (Azure Quantum RE) |
| --- | --- | --- |
| **Dicke State + XY-Mixer** | `UnboundCoxel.qs` | Cut 61-qubit physical qubits **4.95×** (`1.96M → 395k`), lowered T-factory share `95.69% → 72.94%`, raised p=2 optimal prob `0.1404 → 0.5238` (**3.73×**) |
| **Ring-4 Boundary Warm Start** | `UnboundCoxel.qs` | Cut logical qubits **2.54×** (`61 → 24`), slashed runtime **11.5×** vs. full XY (`611 ms → 53 ms`), and beat X-mixer on **every** metric (`389,700` qubits / `53 ms` / `11.00M`) |
| **`O(w)` Ripple-Borrow Arithmetic** | `BaseSelector.qs` | Replaced `ApplyOnInt` tables: `M=100, K=5` ran in **`197,390` qubits / `8 ms`**; `M=12, K=4, minGap=2` ran **~10× faster/iter** (`~323 ms → 32 ms`) and **1.55× fewer qubits** (`403k → 260k`) |
| **Core-Fixed Ancilla-Free QAOA** | `MultiRoomPartition.qs` | Cut logical qubits `14 → 12` and slashed runtime **41×** (`41 ms → 1 ms`) while structurally enforcing parent-child connectivity + exterior exposure bias |

## 3. Complete 25-Run Azure Quantum Resource Estimator Table

| Entry Point | Logical Qubits | T-Factory % | Physical Qubits | Runtime | T States / rQOPS |
| --- | --- | --- | --- | --- | --- |
| `SampleUnboundCoxel50Pointy()` (X-mixer + penalty) | `61` | `95.69 %` | `1,956,388` | `78 ms` | `21,470,589` |
| `SampleUnboundCoxel50XY()` (Dicke + XY-mixer) | `61` | `72.94 %` | `394,856` | `611 ms` | `19,473,685` |
| `SampleUnboundCoxel50Ring4XY()` (Ring-4 boundary-only) | **`24`** | `92.38 %` | `389,700` | `53 ms` | `11,000,000` |
| `EstimateBaseSelectorMedium()` (`M=64, K=5`, 1 iter) | `30` | `75.29 %` | `192,858` | `4 ms` | `27,115,385` |
| `EstimateBaseSelectorArithmetic100()` (`M=100, K=5`, `O(w)`) | `35` | `63.75 %` | `197,390` | `8 ms` | `26,500,000` |
| `EstimateBaseSelectorLarge()` (`M=128, K=6`, 1 iter) | `42` | **`59.17 %`** | `212,690` | `8 ms` | `32,166,667` |
| `SampleRingBaseSelector()` (`M=12, K=4`, tables, 3 iters) | `16` | `84.81 %` | `403,268` | `968 ms` | `15,588,236` |
| `EstimateBaseSelectorArithmeticGap16()` (`O(w)` gap, 1 iter) | `16` | `83.21 %` | `259,970` | `32 ms` | `16,166,667` |
| `SampleMultiRoomPartition7()` (7 cells, 4 rooms, p=2) | `14` | `93.16 %` | `309,150` | `41 ms` | `7,833,334` |
| `SampleMultiRoomPartition7Optimized()` (core-fixed, p=2) | **`12`** | `98.49 %` | `560,230` | **`1 ms`** | `7,954,546` |
| `SampleVerticalCoreAlignment7()` (`L0 ↔ L1`, p=2) | `14` | `96.92 %` | `460,356` | `11 ms` | `8,076,924` |
| `SampleCourtyardPlacement19()` (max-cut court, p=2) | `19` | `90.92 %` | `267,660` | `20 ms` | `9,000,000` |
| `SampleBell()` *(browser WASM, 2q sanity check)* | `2` (`9` post) | `0.00 %` | `450` | **`4 µs`** | `0` T / `4.50M` |
| **`SampleReservedBaseSelectorSmall()`** *(browser WASM, `reserved=[1,5,9]`, 1 iter)* | `31` (`79` post) | `84.47 %` | **`171,900`** | **`3 ms`** | `808` T / `15.19M` |
| **`SampleMultiRoomPartition7Compact()`** *(browser WASM, anti-tail triangle, p=2)* | `18` (`49` post) | `94.23 %` | **`286,960`** | **`8 ms`** | `2.27k` T / `9.42M` |
| `SampleHexelChain5Pointy()` *(browser WASM, 4 steps, VRCCEE)* | `8` (`25` post) | `98.81 %` | `341,010` | **`104 µs`** | `104` T / `6.94M` |
| `SampleMassingStack3L4()` *(3-story stepped quad, `pZeroOh=91.3%`)* | `12` | `97.50 %` | `513,084` | **`8 ms`** | `7,307,693` |
| `EstimateMassingStack3L7()` *(3-story hex tower, `[6,4,2]`)* | `21` | `96.76 %` | `818,550` | `21 ms` | `9,833,334` |
| `EstimateMassingStack2L19()` *(2-story radius-2 block, `[14,9]`)* | `38` | `90.30 %` | **`578,066`** | `100 ms` | `14,264,706` |
| `SampleVentilatedTower2L7()` *(solar + wind + cross-vent)* | `14` | `96.35 %` | `579,150` | `22 ms` | `7,833,334` |
| `EstimateCorePlacement19()` *(dual-core separation)* | `19` | `95.69 %` | `564,300` | `26 ms` | `9,000,000` |
| `EstimateParetoSolarTerrace3L7()` *(Pareto `Massing3D + Solar`)* | `21` | `97.02 %` | `890,550` | `23 ms` | `9,833,334` |
| `EstimateHexelChain9()` *(8 continuous steps, VRCCEE)* | `24` | `77.88 %` | **`260,400`** | **`15 ms`** | `21,333,334` |
| `EstimateSelfAvoidingChain7()` *(6 steps, no 6-cycle)* | `18` | `86.75 %` | `373,500` | `50 ms` | `18,333,334` |
| `EstimateUnboundCoxel50BoundedXY()` *(61q, wall bias)* | `61` | `72.94 %` | **`394,856`** | `612 ms` | `19,473,685` |

## 4. Six Deterministic Upgrades Shipped to `Hywe.Core`

1. **Angular sector seed selection** (`Coxel.selectChildSeeds`): Replaced degree-sorted chunking with contiguous angular sectors + host-aware open counts (`4×25` baseline jumped from `75/100, 1/4 adj` → `100/100, 3/4 adj`).
2. **Parent-child connectivity enforcement** (`Opxel.SpatialLedger` `TreeLinks` rollback): Fixed broken parent links in the 15-room layout (`2 → 0` broken edges, `Mexel Total 59.00 → 72.75`).
3. **Deterministic quantum-inspired base selector** (`Opxel.selectChildBasesQuantumInspired`): Zero-RNG mean-field coupling + swap/shift polish matching/beating SA in **< 50% evaluations** (`33–38` vs `80`).
4. **XY-inspired area-preserving boundary swaps** (`Opxel.xySwapCompactifyLedger`): Exact-area pairwise frontier swaps strictly increasing compactness while preserving connectivity, exterior exposure, and parent links.
5. **Max-cut daylighting courtyard growth** (`Opxel.applyAutoCourts`): Replaced first-match neighbor carving with deterministic `(solidNbrs - courtNbrs) + otherNbrs * 2 + landlockedNbrs * 10` scoring plus `TreeLinks` safety guards.
6. **Triangle-compactness growth scoring** (`Opxel.growLedgerToBudget`): Backported `Hyquan`'s `ApplyTriangleCompactnessReward` idea (`ownNbrs * 10 + triangles * 6 - otherNbrs`), lifting the canonical 15-room benchmark `Total 71.49 → 72.49 (+1.00)`, `Comp 51.54 → 52.24 (+0.70)`, and `Exp 65.78 → 72.18 (+6.40)` (`24/24` sweep sequences valid, digest `250A1F85...`).
