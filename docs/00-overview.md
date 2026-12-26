# Overview: Redefining HYWE in Quantum Terms

`Hyquan` explores how the deterministic spatial engine in `Hywe.Core` can be reconceived from first principles as a quantum-native system—keeping only the fixed lattice axioms classical while treating growth, morphology, constraints, and geometry as quantum states and operators.

## Conceptual Mapping

| `Hywe.Core` Stage | Classical Role | Quantum Reinterpretation |
| --- | --- | --- |
| **Axioms** (`Hxl`, `adjacent`, `Sqn`) | Fixed integer lattice, parity rules, and 24 sequence operators | Classical definition of the Hilbert space basis and legal transitions |
| **Hexel Growth** | Deterministic single-choice expansion at step $t$ | Superposition over `Sqn` / direction choices; unitary **quantum walk** $U_{\text{step}}$ |
| **Coxel** (`Cxl`) | One concrete connected array of `Hxl`s | **Wavefunction** $|\Psi_{\text{Cxl}}\rangle = \sum_m \alpha_m |M_m\rangle$ over reachable morphologies |
| **Sibling Interaction** | Collision-aware simultaneous growth & repair | **Entanglement** across sibling registers; collision-free subspace projection |
| **Opxel / Mexel** | Post-hoc contiguity repair, redistribution, and scoring | **Cost Hamiltonian** $H_C$ & amplitude amplification over feasible, high-scoring states |
| **Xyxel / Nexel / Zaxel** | Hierarchical planar, nested, and volumetric assembly | **Controlled unitaries** where parent boundary states condition child registers |
| **Goxel** | Polygon extraction from `Cxl` hexels | **Measurement (collapse)** producing one concrete `Cxl[]` sample (or a portfolio of samples) |

## Documents

1. [Fixed Classical Axioms](01-fixed-axioms.md)
2. [Quantum Encodings](02-encodings.md)
3. [Theoretical Roadmap](03-roadmap.md)
4. [Quantum Sibling Clusters](04-sibling-clusters.md)
5. [Quantum Macro-Increments & Override Logs](05-quantum-increments.md)
