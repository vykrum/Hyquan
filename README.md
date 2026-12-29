# Hyquan

Pure Q# exploration of quantum-native discrete spatial algorithms inspired by `Hywe` (with zero external package dependencies):
- **`src/Axioms.qs`:** Replicated fixed classical axioms from `Hywe.Core` (`Q24` sequences, 6-neighbor offsets, and lattice parity validation/snapping).
- **`src/Primitives.qs`:** Reusable Q# control and uncomputation helpers (`ApplyOnInt`).
- **`src/Hygrid.qs`:** Compile-time separated integer Hygrid coordinate patches (`PointyCoord`/`PointyPatch` for `VR` and `FlatCoord`/`FlatPatch` for `HR`), sharing a single canonical undirected hex-ball topology (`radius 1→7, 2→19, 3→37, 4→61`).
- **`src/UnboundCoxel.qs`:** Orientation-agnostic occupancy-bitstring QAOA for unbound coxels with both an X-mixer + `ApplyAreaPenalty` baseline and a Hamming-weight-preserving Dicke-state + XY-mixer upgrade (`ApplyScsStep`, `PrepareDickeState`, `ApplyXYMixer`), plus radius-2 (19-qubit) and radius-4 (61-qubit, 50-hexel target) entry points.
- **`src/BaseSelector.qs`:** Parameterized Grover base-seed selector over `K * ceil(log2(M))` qubits with reversible distinctness, bounds, cyclic separation, and required sibling-adjacency-graph checks (`SampleBaseSelectorSmall` at 12 qubits, `SampleRingBaseSelector` at 16 qubits, `EstimateBaseSelectorMedium`/`Large` at 30/42 qubits).
- **`src/MultiRoomPartition.qs`:** Binary-encoded simultaneous multi-room partitioning QAOA (2 qubits/cell for up to 4 rooms) with intra-room compactness and parent-child adjacency rewards (`SampleMultiRoomPartition7` at 14 qubits, ancilla-free core-fixed `SampleMultiRoomPartition7Optimized` at 12 qubits).
- **`src/BranchSpec.qs`:** Syntax-independent hierarchical branch IR (`BranchProblem`, `BranchSolution`) and pure-integer qubit sizing (`CeilLog2`, `BranchSearchQubits`) dispatching to `BaseSelector.qs` via `SolveBranchGrover`.
- **`src/LayoutOutput.qs`:** Pure Q# layout post-processing (`RoomSummary`, `SummarizeRooms`, `ComputeRoomAdjacency`, `CheckRequiredLinks`, `SampleMultiRoomLayoutSummary`) making `Hyquan` a standalone layout generator.
- **`src/VerticalAndCourts.qs`:** Multi-level vertical core alignment (`L0 ↔ L1`, `SampleVerticalCoreAlignment7` at 14 qubits) and lightwell/courtyard max-cut placement (`SampleCourtyardPlacement19` at 19 qubits, Dicke + XY-mixer).
- **`src/HexelChain.qs`:** Continuous non-backtracking hexel chain generator over `3 * numSteps` qubits (`SampleHexelChain5Pointy`/`Flat` at 12 qubits, `EstimateHexelChain9` at 24 qubits), guaranteeing unbroken `VR`/`HR` Hygrid paths by construction.
- **`src/HexelWalk.qs`:** Single-hexel quantum walk and measurement prototype (Milestone 2).
- **`src/SiblingClusters.qs`:** 2-sibling ring cluster QAOA with `within / apply` uncomputation, collision penalties, adjacency rewards, and `Axioms.qs` coordinate decoding (Milestones 3–4).
- **`src/ConvexSiblingClusters.qs`:** 2-ring, 3-cell sibling cluster QAOA adding shape convexity rewards (compact triangles vs. elongated chains).
- **`src/SiblingSearch.qs`:** Grover / amplitude amplification over 2-sibling `Q24` sequence choices with a `within / apply` collision-free phase oracle (Milestone 5).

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

## Running & Testing

- **Q# Circuits (VS Code):** Open this repository in VS Code with the **Microsoft Quantum Development Kit (QDK)** extension installed, then click **Run** or **Estimate** above operations like `SampleUnboundCoxel50Ring4XY()`, `EstimateBaseSelectorArithmetic100()`, `SampleMultiRoomPartition7Optimized()`, `SampleCourtyardPlacement19()`, or `EstimateSelfAvoidingChain7()`.
- **Standalone CLI (Hywe Syntax → Hygrid Coordinates, JSON, & SVG, pure .NET 11):**
  ```powershell
  dotnet run --project cli/Hyquan.Cli.fsproj -- --svg out.svg "L0(Q=VRCCEE/O=-16,-16,16,-16,16,16,-16,16/I=1,-1,3,-1,3,1,1,1)(1/12/Foyer)(1.1/12/Living)(1.1.1/14/Dining)(1.2/10/Study)"
  ```
  Pass `--json` for structured JSON output. See [08-usage-and-benchmark.md](docs/08-usage-and-benchmark.md) for full options and the 15-room benchmark vs. `Hywe.Core`.
- **Statevector & Axiom Verification (.NET 11):** Run the dependency-free F# verification suite:
  ```powershell
  dotnet test tests/Hyquan.Tests.fsproj
  ```
