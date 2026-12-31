# 01 — Fixed Classical Axioms

Not everything in `Hywe.Core` needs to be quantum. The foundational geometry and legal-move rules are deterministic axioms that define the **basis states** and **connectivity graph** on which any quantum algorithm operates.

## What Stays Classical

1. **The Hygrid Coordinate System (`Hexel.Hxl`, `Hexel.hxlVld`)**
   - Discrete integer coordinates on the hybrid orthogonal-hexagonal lattice.
   - Modulo parity rules that determine which coordinates are legal lattice sites.

2. **Local Neighborhood Topology (`Hexel.adjacent`, `Hexel.sequence`)**
   - The fixed relative offsets from any host hexel to its 6 neighbors.
   - Defines the adjacency graph $G = (V, E)$ of the lattice.

3. **The Sequence Operator Alphabet (`Hexel.Sqn` — $Q_{24}$)**
   - The 24 canonical sequence operators encoding orientation, chirality, and neighbor traversal order.
   - In the quantum model, these become the **basis labels** of the choice register rather than a single hardcoded global constant.

## Boundary Between Classical Axioms and Quantum Evolution

- **Classical:** *What sites exist, which sites are adjacent, and what the 24 operators mean.*
- **Quantum:** *Which base hexels are selected, which `Sqn` operators are applied at each step, how siblings entangle when competing for space, and which morphologies survive measurement.*

## Why `Hyquan` Uses `VR` / `HR` (Not Full `Q24`) in Hamiltonians

- **`Hywe.Core` (incremental / procedural):** Rooms grow one hexel at a time, so traversal spin (`CW` / `CC`) and starting edge (`EE`, `NE`, `NW`, ...) directly shape the layout path. The full `Q24` operator is genuinely fundamental there.
- **`Hyquan` (simultaneous / Hamiltonian):** QAOA evaluates all cells and edges at once as an order-independent sum ($\sum w_{ij} Z_i Z_j$). Its real physical symmetries are **orientation (`VR` vs. `HR`, an exact 90° transpose)** and **face anisotropy (`Orth` vs. `Diag1` vs. `Diag2`)**—not neighbor loop order.
- **Scoping rule:**
  - Use **`VR` / `HR` only** in Hamiltonian / simultaneous modules (`Hygrid.qs`, `UnboundCoxel.qs`, `MultiRoomPartition.qs`, `AnisotropicHygrid.qs`, `Massing3D.qs`, `ReversibleBond.qs`, `PatchHandoff.fs`, and `docs/index.html`'s `neighborOffsets`).
  - Keep full **`Q24`** explicitly scoped to **sequential / directional** modules (`Axioms.qs`, `HexelChain.qs`, and `src/prototypes/`) where index `0..5` encodes an explicit move direction.
