# Hyquan

Pure Q# exploration of quantum-native discrete spatial algorithms inspired by `Hywe` (with zero external package dependencies):
- **`src/Axioms.qs`:** Replicated fixed classical axioms from `Hywe.Core` (`Q24` sequences, 6-neighbor offsets, and lattice parity validation/snapping).
- **`src/Primitives.qs`:** Reusable Q# control and uncomputation helpers (`ApplyOnInt`).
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

## Running & Testing

- **Q# Circuits (VS Code):** Open this repository in VS Code with the **Azure Quantum Development Kit** extension installed, then run or resource-estimate `Hyquan.Quantum.SampleSiblingClusters()` (or `SampleSiblingGrover()` / `SampleSingleStepWalk()`).
- **Statevector & Axiom Verification (.NET 11):** Run the dependency-free F# verification suite:
  ```powershell
  dotnet test tests/Hyquan.Tests.fsproj
  ```
