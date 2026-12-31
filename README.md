# Hyquan

**Live Demo (Zero-Install Web App + Q# WASM Runner):** [https://vykrum.github.io/Hyquan/](https://vykrum.github.io/Hyquan/)

Pure Q# exploration of quantum-native discrete spatial layout and 3D volumetric massing algorithms inspired by `Hywe` (with zero external package dependencies and zero runtime coupling to `Hywe.Core`).

## Repository Structure

```text
Hyquan/
├── src/
│   ├── core/        # Shared Hygrid geometry, axioms, IR, and pure Q# reporting
│   ├── layout/      # 2D spatial layout QAOA, Grover base selection, anisotropic Hygrid, hexel chains
│   ├── massing/     # 3D volumetric massing, daylight/wind, circulation, and Pareto frontier
│   ├── materials/   # Reversible-bond smart-tile Hamiltonians & target bond-ratio specs
│   └── prototypes/  # Early milestone Q# prototypes (Milestones 2–5)
├── cli/             # Lean .NET 11 JSON patch hand-off CLI (~30 lines + PatchHandoff.fs)
├── samples/         # Example Step 1 -> Step 2 -> Step 3 JSON patch request & response
├── tests/           # Dependency-free F# verification tests (33 tests)
└── docs/            # Architecture docs + GitHub Pages web app (docs/index.html)
```

### `src/core/` — Shared Foundation & Pure Q# Reporting
- **`src/core/Axioms.qs`:** Replicated fixed classical axioms from `Hywe.Core` (`Q24` sequences, 6-neighbor offsets, and lattice parity validation/snapping).
- **`src/core/Primitives.qs`:** Reusable Q# control and uncomputation helpers (`ApplyOnInt`).
- **`src/core/Hygrid.qs`:** Compile-time separated integer Hygrid coordinate patches (`PointyCoord`/`PointyPatch` for `VR` and `FlatCoord`/`FlatPatch` for `HR`), sharing a single canonical undirected hex-ball topology (`radius 1→7, 2→19, 3→37, 4→61`).
- **`src/core/BranchSpec.qs`:** Syntax-independent hierarchical branch IR (`BranchProblem`, `BranchSolution`) and pure-integer qubit sizing (`CeilLog2`, `BranchSearchQubits`) dispatching to `BaseSelector.qs` via `SolveBranchGrover`.
- **`src/core/LayoutOutput.qs`:** Pure Q# layout post-processing (`RoomSummary`, `LayoutReport`, `SummarizeRooms`, `ComputeRoomAdjacency`, `CheckRequiredLinks`, `CountRoomTails`, `CountExposedRooms`, `ComputeCompactnessMetrics`, `BuildFullLayoutReport`, `SampleCompactMultiRoomLayoutSummary`).

### `src/layout/` — 2D Spatial Layout Kernels
- **`src/layout/UnboundCoxel.qs`:** Orientation-agnostic occupancy-bitstring QAOA for unbound coxels with both an X-mixer + `ApplyAreaPenalty` baseline and a Hamming-weight-preserving Dicke-state + XY-mixer upgrade (`ApplyScsStep`, `PrepareDickeState`, `ApplyXYMixer`), zero-ancilla `O=`/`I=` boundary wall-support bias (`ApplyBoundaryWallBias`, `SampleUnboundCoxelRadius2BoundedXY`, `EstimateUnboundCoxel50BoundedXY`), plus radius-2 (19-qubit) and radius-4 (61-qubit, 50-hexel target) entry points.
- **`src/layout/BaseSelector.qs`:** Parameterized Grover base-seed selector over `K * ceil(log2(M))` qubits with reversible distinctness, bounds, cyclic separation, `O(w)` ripple-borrow comparators, child-space reservation mask (`MarkSlotNotReserved`, `SampleReservedBaseSelectorSmall` at 12 qubits / `171.90k` physical qubits / `3 ms`), and required sibling-adjacency-graph checks (`SampleBaseSelectorSmall` at 12 qubits, `SampleRingBaseSelector` at 16 qubits, `EstimateBaseSelectorMedium`/`Large` at 30/42 qubits).
- **`src/layout/MultiRoomPartition.qs`:** Binary-encoded simultaneous multi-room partitioning QAOA (2 qubits/cell for up to 4 rooms) with intra-room compactness, anti-tail 3-cell triangle reward (`ApplyTriangleCompactnessReward`, `SampleMultiRoomPartition7Compact` at 12 qubits + 4 reused ancillas / `286.96k` physical qubits / `8 ms`), and parent-child adjacency rewards (`SampleMultiRoomPartition7` at 14 qubits, ancilla-free core-fixed `SampleMultiRoomPartition7Optimized` at 12 qubits).
- **`src/layout/DatasetLayoutQaoa.qs`:** QAOA kernels grounded directly in real Hugging Face Hywe dataset syntax (`SampleHfIssVr`, `SampleHfMicrolivingCore`, `SampleHfIssConfinedHr`, `SampleHfResidence3BrCore`) deriving area weights and parent-child links straight from `L0(Q=...)(1/...)(1.1/...)`.
- **`src/layout/AnisotropicHygrid.qs`:** Weighted Dicke + XY-mixer QAOA for 4-staggered-squares modules (`area = 4.0`) with stagger parameter `s ∈ [0, 1]` (`SampleStaggeredSquareSweep7`, `SampleChiralStaggered7`, `EstimateStaggeredSquare19`).
- **`src/layout/HexelChain.qs`:** Continuous non-backtracking hexel chain generator over `3 * numSteps` qubits (`SampleHexelChain5Pointy`/`Flat` at 12 qubits, `EstimateHexelChain9` at 24 qubits), guaranteeing unbroken `VR`/`HR` Hygrid paths by construction.

### `src/materials/` — Reversible-Bond Smart-Tile Exploration
- **`src/materials/ReversibleBond.qs`:** 6-face switchable-bond QAOA Hamiltonian (`Orth`, `Diag1`, `Diag2` pairs) modeling staged bond release under an external trigger (`SampleSmartTileBondSwitch`, `SampleChiralStagedRelease`, `ComputeTargetBondRatios`).

### `src/prototypes/` — Early Milestone Prototypes (Milestones 2–5)
- **`src/prototypes/HexelWalk.qs`:** Single-hexel quantum walk and measurement prototype (Milestone 2).
- **`src/prototypes/SiblingClusters.qs`:** 2-sibling ring cluster QAOA with `within / apply` uncomputation, collision penalties, adjacency rewards, and `Axioms.qs` coordinate decoding (Milestones 3–4).
- **`src/prototypes/ConvexSiblingClusters.qs`:** 2-ring, 3-cell sibling cluster QAOA adding shape convexity rewards (compact triangles vs. elongated chains).
- **`src/prototypes/SiblingSearch.qs`:** Grover / amplitude amplification over 2-sibling `Q24` sequence choices with a `within / apply` collision-free phase oracle (Milestone 5).

### `src/massing/` — 3D Volumetric Massing & Multi-Objective Kernels
- **`src/massing/VerticalAndCourts.qs`:** Multi-level vertical core alignment (`L0 ↔ L1`, `SampleVerticalCoreAlignment7` at 14 qubits) and lightwell/courtyard max-cut placement (`SampleCourtyardPlacement19` at 19 qubits, Dicke + XY-mixer).
- **`src/massing/DatasetMassing.qs`:** Real multi-level `Massing3D` QAOA entry points scaled directly from `vykrum/hywe-spatial-dataset` per-level areas (`SampleHfSymphonyHall3L`, `SampleHfPavilionHospital3L`, `SampleHfResidence6Br2L`, `BuildHfHydroponicFarm3L`).
- **`src/massing/Massing3D.qs`:** Extruded 3D volumetric massing QAOA with per-level exact-area Dicke states, layered XY-mixer, zero-ancilla vertical load-path/overhang penalties, solar/daylighting envelope + setback bias, and pure Q# `MassingReport` (`SampleMassingStack2L7` at 14 qubits, `SampleMassingStack3L4` at 12 qubits, `EstimateMassingStack3L7` at 21 qubits, `EstimateMassingStack2L19` at 38 qubits).
- **`src/massing/DaylightAndWind.qs`:** Multi-floor solar self-shading (`BuildShadowPairs`, `ApplySelfShadingCost`), sky-view factor bias (`ApplySkyViewBias`), prevailing-wind alignment (`ApplyPrevailingWindBias`), dual-aspect cross-ventilation reward (`ApplyCrossVentilationReward`), and pure Q# `SolarMetrics` (`SampleVentilatedTower2L7`, `EstimateSolarMassing3L7`, `EstimateSolarMassing2L19`).
- **`src/massing/CirculationAndCore.qs`:** Pure Q# all-pairs shortest-path travel distances (`ComputeAllPairsDistances`), node eccentricities, Grover single-core egress placement (`SampleCorePlacement7`), stacked multi-floor shaft-continuity QAOA (`SampleStackedCore2L7`, `EstimateStackedCore3L7`), dual-core separation QAOA (`EstimateCorePlacement19`), and `CirculationReport`.
- **`src/massing/ParetoMassing.qs`:** Combined multi-objective 3D massing Hamiltonian (`CompactTower`, `SolarTerrace`, `VentilatedSlab`) sweeping across `Massing3D` + `DaylightAndWind` with tuned overhang-safe QAOA angles (`SampleParetoFrontier2L7` at 14 qubits, `EstimateParetoSolarTerrace3L7` at 21 qubits).

### `cli/`, `samples/`, & `tests/` — Hybrid Hand-Off & Verification
- **`cli/Program.fs`:** Minimal ~30-line CLI entrypoint accepting `--patch-in` / `--patch-out` (duplicate `Hywe` syntax parsing removed so `Hywe.Core` remains the single parser source of truth).
- **`cli/PatchHandoff.fs`:** Zero-coupling JSON patch optimizer implementing the Step 1 (`Hywe.Core`) → Step 2 (`Hyquan`) → Step 3 (`Hywe.Core` monotonic gatekeeper) loop per the canonical public spec in **`Hywe/spec/patch-handoff/v1/`**, with exact areas, frozen borders, connectivity, and required-link preservation.
- **`samples/sample_patch_request.json` & `samples/sample_patch_response.json`:** Working 7-cell `VR` frontier patch round-trip (`boundary 10 → 7`, `tails 2 → 0`, `connected false → true`, `2/2` links preserved).
- **`samples/hf_hywe_presets.json`:** Real single-level and multi-level (2L–14L) Hywe syntax definitions from `https://huggingface.co/datasets/vykrum/hywe-spatial-dataset`.
- **`tests/Tests.fs`:** **33** dependency-free F# verification tests.

## Documentation

- [Overview: Redefining HYWE in Quantum Terms](docs/00-overview.md)
- [01 — Fixed Classical Axioms](docs/01-fixed-axioms.md)
- [02 — Quantum Encodings](docs/02-encodings.md)
- [03 — Theoretical Roadmap](docs/03-roadmap.md)
- [04 — Quantum Sibling Clusters](docs/04-sibling-clusters.md)
- [05 — Quantum Macro-Increments & Override Logs](docs/05-quantum-increments.md)
- [06 — From-Scratch Q# Encodings & Hybrid Observations](docs/06-from-scratch-observations.md)
- [07 — Milestone Summary & Cross-Repo Impact](docs/07-milestone-summary.md)
- [08 — Usage Guide & Head-to-Head 15-Room Benchmark](docs/08-usage-and-benchmark.md)
- [09 — End-to-End JSON Patch Hand-Off (`Hywe.Core` ↔ Solvers)](docs/09-patch-handoff.md)
- [10 — Anisotropic Hygrid, 4-Staggered-Squares, and Reversible Bonds](docs/10-anisotropic-staggered-and-bonds.md)

## Running & Testing

- **Zero-Install Web App ([https://vykrum.github.io/Hyquan/](https://vykrum.github.io/Hyquan/), `docs/index.html`):**
  - **Layout Studio (SVG):** Exact `VR` + `HR` irregular Hygrid hexagon layout generator from Hywe syntax, with an optional **`Use live Q# WASM (≤3 children)`** toggle driving child-seed angles from real `SampleMultiRoomPartition7Compact()` shots.
  - **3D Massing (WASM):** Extruded isometric hex volumetric massing viewer powered by `src/massing/Massing3D.qs`.
  - **Smart Tile (Q#):** Interactive 4-staggered-squares (`area = 4.0`) SVG morphing viewer with `stagger (s)` and `trigger` sliders, dashed `VR` Voronoi hex overlay, and a live 6-qubit `ReversibleBond` Q# WASM runner.
  - **Live Q# (WASM):** Compiles, simulates, and runs **real Azure Quantum Resource Estimation** directly in the browser via Microsoft's official `qsharp-lang@1.35.0` WASM bundle (zero Python, zero Node, zero server).
  - **Q# Circuits & RE Results:** Full summary of verified runs and Resource Estimator benchmarks (**25 real RE runs** logged).
- **Q# Circuits (VS Code):** Open this repository in VS Code with the **Microsoft Quantum Development Kit (QDK)** extension installed, then click **Run** or **Estimate** above operations in `src/core/`, `src/layout/`, or `src/massing/`.
- **JSON Patch Hand-Off (`Hywe.Core` ↔ `Hyquan`):**
  ```powershell
  dotnet run --project cli/Hyquan.Cli.fsproj -- --patch-in samples/sample_patch_request.json --patch-out samples/sample_patch_response.json
  ```
- **Statevector & Axiom Verification (.NET 11):** Run all **33** dependency-free F# verification tests:
  ```powershell
  dotnet test tests/Hyquan.Tests.fsproj
  ```
