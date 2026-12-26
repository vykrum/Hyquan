# 03 — Theoretical Roadmap

A 5-milestone path for exploring a quantum-native formulation of `Hywe.Core` concepts, starting from pure theory and minimal toy patches.

## Milestone 1: Formalize the Basis & State Space
- Compare Lattice-centric vs. Trajectory-centric encodings (see [Quantum Encodings](02-encodings.md)) on a minimal 7-hexel or 19-hexel patch.
- Define exact qubit counts as a function of patch size $|V|$, child count $n$, and growth horizon $x$.

## Milestone 2: Single-Coxel Quantum Walk
- Model **1 parent seed** growing **1 child** for $x$ steps with a superposition over `Sqn` operators.
- Study how probability amplitudes spread and interfere across reachable morphologies on the Hygrid.

## Milestone 3: Sibling Entanglement ("Viveka")
- Introduce $n = 2$ or $3$ children competing on the same patch.
- Define the collision-avoidance unitary / penalty that entangles sibling registers and restricts evolution to non-overlapping configurations.

## Milestone 4: Morphology & Syntax Hamiltonians
- Translate `Coxel` / `Mexel` quality notions into Hamiltonian terms:
  - **Compactness / Convexity:** reward shared internal `adjacent` edges, penalize exposed perimeter edges.
  - **Area Target:** penalize deviation from target `CellCount`.
  - **Adjacency:** reward desired `adjacent` contacts between specific sibling pairs.

## Milestone 5: Evolution Paradigm & Measurement
- Compare how the same Hamiltonian/oracle behaves under:
  1. **Adiabatic / Quantum Annealing** (continuous ground-state search),
  2. **QAOA** (alternating cost and mixer unitaries), and
  3. **Quantum Walk + Amplitude Amplification** (trajectory search).
- Define the **Measurement $\to$ `Goxel`** interface: collapsing the wavefunction into one or more valid `Cxl[]` configurations for downstream geometry and physical evaluation.
