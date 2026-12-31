# 10 — Anisotropic Hygrid, 4-Staggered-Squares, and Reversible Bonds

This milestone explores `Hyquan`'s **purely quantum R&D lane** (zero overlap with `Hywe.Core` or `Hyblood`): turning the exact geometry of the Hygrid lattice into a **weighted self-assembly model** and a **reversible-bond material spec**.

---

## 1. Exact Area Equivalence (`4.0` Square Units)

For the `VR` Hygrid cell centered at `(0, 0)` with neighbors `(±2, 0)` and `(±1, ±2)`, the Voronoi irregular hexagon has vertices `(±1, ±0.75)` and `(0, ±1.25)`:
- Central rectangle: `2 × 1.5 = 3.0`
- Top + bottom triangles: `2 × (½ × 2 × 0.5) = 1.0`
- **Total area = `4.0` exact square units.**

Four `1×1` unit squares arranged in **two rows of two** shifted by a horizontal stagger `s ∈ [0, 1]` tile the plane with zero gaps on the exact same `VR` vectors `(2, 0)` and `(1, 2)` (and `HR` is the 90° transpose).

## 2. Stagger `s` as a Physical Contact-Length Knob

Implemented in [`src/core/Hygrid.qs`](../src/core/Hygrid.qs) (`ClassifyPointyEdge`, `ClassifyFlatEdge`, `StaggerEdgeWeight`, `BuildAnisotropicPointyEdges`, `BuildAnisotropicFlatEdges`):

| Stagger `s` | Module Shape | `Orth` (`0`) | `Diag1` (`1`) | `Diag2` (`2`) | Qualitative Self-Assembly |
| :---: | :--- | :---: | :---: | :---: | :--- |
| **`0.0`** | Running-bond `2×2` | `2.0` | `1.0` | `1.0` | Symmetric 2-tier brick-like clusters |
| **`0.5`** | Chiral half-staggered | `2.0` | `1.5` | `0.5` | 3-tier chiral bonding, stepped diagonal ribs |
| **`1.0`** | `S`/`Z`-tetromino | `2.0` | `2.0` | `0.0` | Drops to 4 edge-sharing neighbors (banded sheets) |

Notice the invariant **`Diag1 + Diag2 = 2.0`** and **`Orth = 2.0`** for all `s ∈ [0, 1]`.

## 3. Anisotropic QAOA Kernel (`src/layout/AnisotropicHygrid.qs`)

- **`ApplyWeightedCompactnessCost`:** Applies `-sum w * x_u * x_v` over `(u, v, w)` triples, skipping `w = 0.0` edges (saving gates at `s = 1.0`).
- **`RunAnisotropicXYQaoa`:** Preserves exact target module count via `PrepareDickeState` + `ApplyXYMixer`.
- **`SampleStaggeredSquareSweep7(stagger)`:** 7-cell radius-1 `VR` patch choosing 4 modules, returning selected coordinates plus `(totalWeight, orthCount, diag1Count, diag2Count)`.
- **`SampleChiralStaggered7()`:** Convenience preset at `s = 0.5`.
- **`EstimateStaggeredSquare19(stagger)`:** 19-cell radius-2 resource-estimation entry point (choosing 10 modules).

## 4. Reversible-Bond Smart-Tile Hamiltonian (`src/materials/ReversibleBond.qs`)

Connects the geometry directly to the **quantum materials track**:
- Models the **6 switchable faces** of one anisotropic module (`2 × Orth`, `2 × Diag1`, `2 × Diag2`) as 6 qubits (`|1⟩` = bound, `|0⟩` = unbound).
- **`ApplyReversibleBondCost`:** Applies per-face energy `-(bindScale * w_f - trigger) * n_f` plus optional opposite-pair cooperativity `Rzz`.
- **Staged release hierarchy:** Raising `trigger` releases weak faces first (`Diag2`) while keeping stronger faces (`Diag1`, then `Orth`) locked:
  - At `s = 0.5, trigger = 1.0` (`SampleChiralStagedRelease()`): `Orth` (`2.0 > 1.0`) and `Diag1` (`1.5 > 1.0`) favor **bound**, while `Diag2` (`0.5 < 1.0`) favors **released**.
- **`ComputeTargetBondRatios(stagger)`:** Returns a `BondDesignSpec` translating geometry directly into normalized `(Diag1/Orth, Diag2/Orth)` target bond-strength ratios for candidate reversible adhesives or linkers.
