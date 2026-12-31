# 06 — From-Scratch Q# Encodings & Hybrid Observations

Observations from rebuilding the spatial problem directly in Q#—keeping only integer **Hygrid coordinates**, **lattice adjacency**, and the **pointy-top (`VR`) / flat-top (`HR`)** orientation split as fixed axioms.

## 1. Upstream `Hywe.Core` Improvements Triggered by This Work

Two findings moved directly upstream into `Hywe.Core` (commits `9704c9d` and `66ef8bd` on `updates`):

1. **Angular sector seed selection (`Coxel.selectChildSeeds`):** Replaced degree-sorted `chunkBySize` (which could cluster seeds on one side of a parent) with contiguous angular sectors around the host centroid and host-aware open-neighbor counting.
2. **Opt-in SA base-seed optimizer (`Opxel.optimizeChildBases`):** Relocated out of `Mexel` to keep `Mexel` evaluation-only, taking an optional `ScoreFn` callback with a fast built-in area + compactness + exposure heuristic when `None`.

On the 24-hexel parent → 4 × 25-hexel children ring benchmark `[(0,1); (1,2); (2,3); (0,3)]`:

| Strategy | Cells Created | Required Adjacencies |
| --- | --- | --- |
| Previous `Coxel.coxelChildren` | 75 / 100 | 1 / 4 |
| Upgraded `Coxel.coxelChildren` (angular sectors + host-aware open count) | **100 / 100** | **3 / 4** |
| `Opxel.optimizeChildBases` (SA, 80 evals, built-in or `Mexel` scorer) | **100 / 100** | **4 / 4** |

## 2. Typed Integer Hygrid Patches (`src/Hygrid.qs`)

- Both orientations share the exact same canonical undirected hex-ball topology (radius `1→7`, `2→19`, `3→37`, `4→61` cells).
- Flat-top (`HR`) offsets are the exact `(dx, dy)` transpose of pointy-top (`VR`) offsets.
- Separate Q# `newtype` wrappers (`PointyCoord` / `PointyPatch` vs. `FlatCoord` / `FlatPatch`) enforce **compile-time separation** so `VR` and `HR` coordinates cannot be mixed accidentally, while QAOA circuits stay orientation-agnostic over qubit indices.

## 3. Single Unbound 50-Hexel Coxel (`src/UnboundCoxel.qs`)

Modeling a single unbound coxel as an occupancy bitstring over a radius-4 hex ball (61 cells = 61 qubits) with `H = areaWeight * (sum x_v - target)^2 - compactnessWeight * sum_{(u,v) in E} x_u x_v`:

| Metric (50-Hexel Unbound) | `Hywe.Core` (`Coxel.coxel`) | `Hyquant` Ground State (`r=4`) |
| --- | --- | --- |
| Cells | `50` | `50` |
| Internal shared edges | `125` | `125` |
| Outer perimeter edges | `50` | `50` |
| Compactness Index ($4\pi A/P^2$) | `0.2513` | `0.2513` |
| Runtime | `~0.033 ms` (deterministic) | Requires Resource Estimator / QPU ($2^{61}$ amplitudes) |

**Key findings:**
1. **Weight invariant caught by testing:** `areaWeight` must exceed `3 × compactnessWeight` (`areaWeight = 4.0`, `compactnessWeight = 1.0`); at `1.5`, a 5-cell state beat the 4-cell target energy on the 7-cell test patch (`-5.5` vs. `-5.0`).
2. **Tuned 2-layer QAOA angles (`gammas = [0.50, 0.50]`, `betas = [0.80, 0.80]`):** On the 7-cell radius-1 statevector test (`target = 4`), optimal probability amplified from `0.0469` → `0.1404` (~3×).
3. **Verdict:** On a single unbound coxel, `Hywe.Core` is unbeatable in speed and determinism; the occupancy QAOA model is valuable as a **declarative Hamiltonian baseline** rather than a faster blob generator.

## 4. Logarithmic-Qubit Grover Base Selection (`src/layout/BaseSelector.qs`)

Encoding `K` child base indices on a parent perimeter of size `M` requires only `K * ceil(log2(M))` qubits—**independent of child size**:

| Parent Boundary `M` | Children `K` | Classical Space `P(M, K)` | Quantum Qubits | Grover Queries `~sqrt(P)` |
| --- | --- | --- | --- | --- |
| `13` (20-hexel parent) | `3` | `1,716` | **12** | `~41` |
| `32` | `4` | `863,040` | **20** | `~929` |
| `64` | `5` | `9.1 × 10^8` | **30** | `~30,200` |
| `128` | `6` | `3.8 × 10^12` | **42** | `~1.9 × 10^6` |
| `256` | `8` | `1.6 × 10^19` | **64** | `~4.0 × 10^9` |

### Hybrid Benchmark — 20-Hexel Parent (`M = 13`) + 3 × 50-Hexel Children

| Strategy | Cells | Mutual Adj | Perimeter | Compactness Index | `Mexel` Score |
| --- | --- | --- | --- | --- | --- |
| `Hywe.Core` (equidistant angular) | 150 / 150 | 3 / 3 | `102` | `0.2053` | `82.06` |
| `Opxel.optimizeChildBases` (SA, 80 evals) | 150 / 150 | 3 / 3 | **`94`** | **`0.2418`** | `82.16` |
| Hybrid Grover (`BaseSelector`, 20 shots, `[7; 0; 3]`) | 150 / 150 | 3 / 3 | **`94`** | **`0.2418`** | **`82.23`** |

- **12-qubit Grover stats (`N = 4,096` states, `minGap = 3`):** `marked = 390 / 4,096` (~9.5%), `optIters = 2`, **`validProb = 100.00%`**.
- **Key insight:** Even for an unbound 20-hexel parent with 3 identical 50-hexel children, strict equidistant bases are **not** optimal—shifting off 120° symmetry shaved 8 perimeter edges (`+17.8%` compactness).

## 5. Summary Conclusions

1. **Best hybrid split (`Hyquan` ↔ `Hywe.Core`):**
   - **Quantum (`Hyquan`):** Searches the exponentially growing base-index space `K * ceil(log2(M))` using a lightweight reversible geometric oracle (bounds, distinctness, cyclic perimeter separation).
   - **Classical (`Hywe.Core`):** Materializes and verifies measured seed tuples via `Coxel.coxelChildrenFromSeeds` + `Opxel` / `Mexel` in `< 1 ms`.
2. **Where quantum pays off:** Not on a single unbound coxel (where greedy growth is already optimal in `0.033 ms`), and not on tiny `M = 13, K = 3` parents (where brute force is `< 10 ms`), but as a scalable encoding as **parent perimeter `M` and child count `K` grow** (`P(M, K)` explodes while qubits scale logarithmically in `M`).
3. **Verification baseline:** All 12 F# verification tests in `tests/Tests.fs` pass (`dotnet test tests/Hyquan.Tests.fsproj`).

## 6. Follow-Up Quantum Experiments (XY-Mixer, Ring Oracle, Multi-Room QAOA, Gate Counts)

### 6.1 XY-Mixer + Dicke-State Upgrade (`src/UnboundCoxel.qs`)
Replacing `ApplyAreaPenalty` + `Rx` mixer with exact Dicke-state preparation (`|D_k^n⟩` via `ApplyScsStep`) and an edge XY mixer (`Rxx` + `Ryy`) strictly enforces exact area by symmetry:

| Variant (7-Cell Radius-1 Ball, Target 4) | Initial Optimal Prob | Final Optimal Prob (p=2) | Off-Weight Prob | Tuned Angles |
| --- | --- | --- | --- | --- |
| X-Mixer + `ApplyAreaPenalty` (`w_area = 4.0`) | `0.0469` | `0.1404` | Non-zero | `γ=[0.50, 0.50]`, `β=[0.80, 0.80]` |
| **XY-Mixer + Dicke State `|D_4^7⟩`** | `0.1714` | **`0.5238`** (**3.73×**) | **`0.0000`** | `γ=[-0.40, 0.80]`, `β=[0.10, -0.10]` |

### 6.2 Analytical Two-Qubit Gate Counts & Real Azure Quantum Resource Estimates
Verified analytical per-layer two-qubit entangling gate counts in `tests/Tests.fs`:

| Patch | Qubits (`N`) | Edges (`|E|`) | X-Mixer + Penalty (`|E| + C(N,2)`) | XY-Mixer (`3|E|`) | Reduction |
| --- | --- | --- | --- | --- | --- |
| Radius 2 | `19` | `42` | `213` | `126` | `1.69×` |
| Radius 4 (50-hexel target) | `61` | `156` | **`1,986`** | **`468`** | **`4.24×`** |

Real **Azure Quantum Resource Estimator** runs from the VS Code **Microsoft Quantum Development Kit (QDK)** extension (default surface-code assumptions):

| Entry Point | Logical Search Qubits | T-Factory % | Physical Qubits | Runtime | T States / rQOPS |
| --- | --- | --- | --- | --- | --- |
| `SampleUnboundCoxel50Pointy()` (X-mixer + penalty) | `61` | `95.69 %` | `1,956,388` | `78 ms` | `21,470,589` |
| `SampleUnboundCoxel50XY()` (Dicke + XY-mixer) | `61` | `72.94 %` | `394,856` (**4.95× fewer**) | `611 ms` | `19,473,685` |
| **`SampleUnboundCoxel50Ring4XY()` (Ring-4 boundary-only)** | **`24`** | `92.38 %` | **`389,700`** (**5.02× fewer**) | **`53 ms`** (**11.5× faster vs. full XY**) | **`11,000,000`** |
| **`EstimateBaseSelectorMedium()` (`M=64, K=5`, 1 iter)** | `30` | `75.29 %` | **`192,858`** | **`4 ms`** | `27,115,385` |
| **`EstimateBaseSelectorArithmetic100()` (`M=100, K=5`, `O(w)` bounds, 1 iter)** | `35` | **`63.75 %`** | **`197,390`** | **`8 ms`** | `26,500,000` |
| **`EstimateBaseSelectorLarge()` (`M=128, K=6`, 1 iter)** | `42` | **`59.17 %`** | **`212,690`** | **`8 ms`** | `32,166,667` |
| `SampleRingBaseSelector()` (`M=12, K=4`, 4-edge ring, 3 iters) | `16` | `84.81 %` | `403,268` | `968 ms` | `15,588,236` |
| **`EstimateBaseSelectorArithmeticGap16()` (`M=12, K=4`, `O(w)` gap, 1 iter)** | `16` | `83.21 %` | **`259,970`** | **`32 ms`** (**~10× faster/iter**) | `16,166,667` |
| `SampleMultiRoomPartition7()` (7 cells, 4 rooms, p=2) | `14` | `93.16 %` | `309,150` | `41 ms` | `7,833,334` |
| **`SampleMultiRoomPartition7Optimized()` (core-fixed, ancilla-free, p=2)** | **`12`** | `98.49 %` | `560,230` | **`1 ms`** (**41× faster**) | `7,954,546` |
| **`SampleVerticalCoreAlignment7()` (`L0 ↔ L1`, 2-layer XY, p=2)** | `14` | `96.92 %` | `460,356` | **`11 ms`** | `8,076,924` |
| **`SampleCourtyardPlacement19()` (max-cut court, XY, p=2)** | `19` | `90.92 %` | **`267,660`** | **`20 ms`** | `9,000,000` |
| **`SampleBell()`** *(browser WASM, 2q, sanity check)* | `2` (`9` post, `d=5`) | `0.00 %` | `450` | **`4 µs`** | `0` T / `4.50M` |
| **`SampleReservedBaseSelectorSmall()`** *(browser WASM, `M=13, K=3, reserved=[1,5,9]`, 1 iter)* | `31` (`79` post, `d=13`) | `84.47 %` | **`171,900`** (**lowest T-budgeted RE**) | **`3 ms`** | `808` T (`202 CCZ`, `0 rot`) / `15.19M` |
| **`SampleMultiRoomPartition7Compact()`** *(browser WASM, core-fixed, anti-tail triangle, p=2)* | `18` (`49` post, `d=13`) | `94.23 %` | **`286,960`** (**1.95× fewer vs. Optimized**) | **`8 ms`** | `2.27k` T (`72 CCZ`, `132 rot`) / `9.42M` |
| **`SampleHexelChain5Pointy()`** *(browser WASM, 4 steps, VRCCEE)* | `8` (`25` post, `d=9`) | `98.81 %` | `341,010` | **`104 µs`** | `104` T (`8 rot`) / `6.94M` |
| **`SampleMassingStack3L4()`** *(3-story stepped quad, tuned `pZeroOh=91.3%`)* | `12` | `97.50 %` | **`513,084`** | **`8 ms`** | `7,307,693` |
| **`EstimateMassingStack3L7()`** *(3-story hex tower, `[6,4,2]`)* | `21` | `96.76 %` | `818,550` | **`21 ms`** | `9,833,334` |
| **`EstimateMassingStack2L19()`** *(2-story radius-2 volumetric block, `[14,9]`)* | `38` | **`90.30 %`** | **`578,066`** (**smaller than `3L7`**) | `100 ms` | `14,264,706` |
| **`SampleVentilatedTower2L7()`** *(solar + wind + cross-ventilation)* | `14` | `96.35 %` | `579,150` | **`22 ms`** | `7,833,334` |
| **`EstimateCorePlacement19()`** *(dual-core separation, radius-2)* | `19` | `95.69 %` | **`564,300`** | **`26 ms`** | `9,000,000` |
| **`EstimateParetoSolarTerrace3L7()`** *(combined `Massing3D + DaylightAndWind`)* | `21` | `97.02 %` | `890,550` (**only +8.8% vs. `3L7`**) | **`23 ms`** | `9,833,334` |
| **`EstimateHexelChain9()`** *(8 continuous steps, VRCCEE)* | `24` | `77.88 %` | **`260,400`** | **`15 ms`** | `21,333,334` |
| **`EstimateSelfAvoidingChain7()`** *(6 steps, no backtrack / no 6-cycle)* | `18` | `86.75 %` | `373,500` | **`50 ms`** | `18,333,334` |
| **`EstimateUnboundCoxel50BoundedXY()`** *(61q, zero-ancilla wall bias)* | `61` | **`72.94 %`** | **`394,856`** (**+0 qubits vs. `50XY`**) | `612 ms` (**+1 ms vs. `50XY`**) | `19,473,685` |

**Key Resource Estimator takeaways:**
1. **XY-mixer pays off even more physically than analytically:** Cutting `ApplyAreaPenalty`'s all-to-all `Rzz` gates dropped physical qubits **4.95×** (`1.96M → 395k`) and reduced T-factory share from `95.69%` to `72.94%` (trading parallel T-factories for serial runtime `78 ms → 611 ms`).
2. **Ring-4 warm start slashes runtime back down:** Fixing rings `0..3` classically (`61 → 24` logical qubits, `468 → 72` 2Q gates/layer) kept physical qubits slightly lower (`389,700`) while cutting runtime **11.5×** vs. full XY (`611 ms → 53 ms`) and beating X-mixer on **every** metric (qubits, runtime, and `11.00M` vs. `21.47M`).
3. **Logarithmic `BaseSelector` scaling holds at physical-qubit level (when checks are `O(K²·w)`):** Scaling from `M=64, K=5` ($P \approx 9.1 \times 10^8$) to `M=128, K=6` ($P \approx 3.8 \times 10^{12}$ — **~4,200× larger** classical search space) increased physical qubits by only **10.3%** (`192,858 → 212,690`), with per-iteration runtime growing just `4 ms → 8 ms`. By contrast, `SampleRingBaseSelector()`'s explicit `(a, b)` lookup table pushed `16` qubits / `3` iters to `403k` qubits and `968 ms`—confirming that **arithmetic comparators** (not enumerated `ApplyOnInt` tables) are essential for larger `minGap`/adjacency oracles.
4. **Core-fixed ancilla-free multi-room QAOA cuts runtime 41×:** Replacing ancilla + multi-controlled rotations with direct `Rzz` + `Rz` exposure bias dropped `SampleMultiRoomPartition7()` runtime from **`41 ms` → `1 ms`** (trading T-factory parallelism at `98.49%` share / `560k` physical qubits).

### 6.3 Required-Adjacency Graph Oracle (`src/layout/BaseSelector.qs`)
Extended `BaseSelector.qs` with `ApplyPairAdjacencyCheck` and `ApplyAdjacencyGraphBaseOracle` enforcing both minimum spacing (`minGap`) and a required sibling adjacency graph (`requiredEdges` within `maxAdjDist`).
- **16-qubit verification (`M=12, K=4, w=4`, ring `[(0,1);(1,2);(2,3);(0,3)]`, `minGap=2`, `maxAdjDist=4`):** Amplifies valid ring placements to **`> 85%`** probability at optimal Grover iteration count.

### 6.4 Simultaneous Multi-Room QAOA (`src/MultiRoomPartition.qs`)
Binary-encoded 2-qubits/cell partitioning (`|00⟩..|11⟩` for 4 rooms) removes sequential growth-order bias completely and encodes parent-child links `(0,1), (0,2), (0,3)` directly in the Hamiltonian.
- **8-qubit statevector verification (4-cell diamond, 256 states):** With `compactWeight = 0.5`, `reqAdjWeight = 2.0`, and tuned angles (`γ=[0.80, 0.20]`, `β=[0.80, 0.60]`), parent-connected 4-room assignments amplified from `0.0469` → **`0.0813`** in 2 layers.
