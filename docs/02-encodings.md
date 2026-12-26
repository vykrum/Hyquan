# 02 — Quantum Encodings

The most important theoretical decision when redefining `Hywe.Core` quantumly is **what the qubits represent**. Two natural representations exist, with complementary strengths.

## 1. Lattice-Centric (Eulerian) Encoding

Qubits live on **fixed `Hxl` sites** within a bounded patch of the Hygrid:
- Each site $v \in V$ carries a state $|c_v\rangle \in \{0, 1, \dots, n\}$ (empty or owned by coxel $1 \dots n$).
- **Strengths:**
  - Local geometric objectives—shared internal edges, exposed perimeter, compactness, and sibling adjacency—map directly to **2-body couplings** between neighboring sites on the lattice.
  - Naturally matches Ising / QUBO / Potts Hamiltonians.
- **Weaknesses:**
  - Global **contiguity** (ensuring each coxel is a single connected component with no islands) is non-local and expensive to enforce with purely quadratic penalties.

## 2. Trajectory-Centric (Lagrangian) Encoding

Qubits encode **growth decisions** rather than site occupancy:
- Each child $i \in \{1 \dots n\}$ carries a base-selection register $|b_i\rangle$ and a sequence of step-operator registers $|\text{op}_{i,1}, \dots, \text{op}_{i,x}\rangle$.
- **Strengths:**
  - **Contiguity is automatic** by construction—every trajectory produced by valid `Sqn` steps forms a connected cluster.
  - Matches `Hywe.Core`'s native generative model (`base + incremental Sqn steps`), where $n$ children each have $b$ base options and up to $24$ operator choices per step.
- **Weaknesses:**
  - Checking **sibling collisions** and computing **perimeter/compactness** requires coherently evaluating (unrolling) the trajectories onto a scratch lattice register before applying phase/energy penalties.

## Hybrid Direction

A promising theoretical middle ground is **Trajectory-to-Lattice**:
- Keep the decision registers compact (bases + chunked `Sqn` policies),
- Materialize occupancy onto a shared lattice workspace via reversible unitaries,
- Apply local collision and compactness Hamiltonians on the lattice, and uncompute the workspace before mixing.
