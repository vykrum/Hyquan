# 04 — Quantum Sibling Clusters

How $n$ sibling coxels grow simultaneously from a parent coxel in the quantum-native model—shifting from a single deterministic `Sqn` trajectory to entangled superpositions filtered by interference.

## 1. Registers for $n$ Siblings

Each sibling $i \in \{1 \dots n\}$ carries compact decision registers, paired with a shared lattice workspace:

- **Base Register $|b_i\rangle$:** Superposition over candidate starting hexels along the parent coxel's exposed boundary.
- **Operator / `Sqn` Register $|\text{op}_i\rangle$:** Superposition over `Q24` sequence operators (or per-step neighbor directions) driving sibling $i$'s expansion.
- **Shared Lattice Workspace $|L\rangle$:** A bounded patch of `Hxl` sites (governed by the fixed parity and `AdjacentHexels` rules in `src/Axioms.qs`) that tracks which sibling claims each cell.

## 2. Coherent Growth & Sibling Entanglement ("Viveka")

1. **Coherent Expansion:** A reversible growth unitary reads each sibling's $|b_i\rangle$ and $|\text{op}_i\rangle$ and marks its claimed hexels in $|L\rangle$. Because the decision registers are in superposition, $|L\rangle$ holds a superposition of all reachable sibling clusterings at once.
2. **Entanglement via Shared Space:** When two siblings attempt to claim the same `Hxl` cell—or select conflicting bases—a collision-check unitary flags or penalizes that branch. Sharing $|L\rangle$ entangles the sibling registers: any valid shape for sibling 1 immediately constrains the surviving shapes for siblings $2 \dots n$.

## 3. In-Circuit Constraints & Morphology Quality

Instead of post-hoc classical repair (`Opxel`) and scoring (`Mexel`), constraints and quality act inside the evolution via a Cost Hamiltonian $H_C$ or phase oracle:

- **Hard Constraints (Feasible Subspace):** Penalize or phase-flip branches with overlapping claims, missed target `CellCount`, or disconnected clusters.
- **Morphology Quality:** Evaluate neighboring pairs from `AdjacentHexels` in $|L\rangle$:
  - **Compactness / Convexity:** Reward adjacent cell pairs owned by the *same* sibling (minimizing exposed perimeter).
  - **Sibling Adjacency:** Reward adjacent cell pairs owned by *desired* sibling pairs.

## 4. Q# Uncomputation Pattern (`within / apply`)

For interference (QAOA, quantum walks, or amplitude amplification) to act cleanly on the decision registers, the temporary lattice workspace $|L\rangle$ must be uncomputed after scoring:

```qsharp
within {
    // Materialize sibling bases and Sqn trajectories onto scratch lattice |L>
    MaterializeSiblingClusters(bases, ops, lattice);
} apply {
    // Apply phase/cost penalties for collisions and rewards for compactness/adjacency
    ApplyMorphologyCost(lattice, gamma);
}
// |L> is automatically uncomputed back to |0> before the mixer layer
```

## 5. Amplification & Measurement (`Goxel` Boundary)

- **Amplification:** Alternating the cost phase with a mixing unitary concentrates probability amplitude $|\alpha|^2$ onto `(base_1..n, op_1..n)` combinations that are simultaneously collision-free, compact, and properly connected.
- **Measurement:** Measuring the decision registers collapses the wavefunction into one concrete set of $n$ sibling coxels. Multiple shots yield a **portfolio of distinct, high-quality sibling morphologies** for downstream geometry and physical evaluation.

## 6. Current Prototypes

- **[SiblingClusters.qs](../src/prototypes/SiblingClusters.qs) (`SampleSiblingClusters`):** 18-qubit QAOA on a 6-hexel ring around a parent `(0, 0)` using `Controlled R1` phases for collision penalties and neighbor-adjacency rewards.
- **[ConvexSiblingClusters.qs](../src/prototypes/ConvexSiblingClusters.qs) (`SampleConvexSiblingClusters`):** 20-qubit QAOA on a 7-site 2-ring patch around `(0, 0)` growing 3-cell siblings and rewarding compact 3-edge triangles over elongated chains.
- **[SiblingSearch.qs](../src/prototypes/SiblingSearch.qs) (`SampleSiblingGrover`):** 17-qubit Grover / amplitude amplification over 2-sibling `Q24` sequence choices using a `within / apply` collision-free phase oracle.
- Both decode measured states back to `(x, y)` coordinates via `AdjacentHexels` in [Axioms.qs](../src/Axioms.qs).
