# 05 — Quantum Macro-Increments & Override Logs

Scaling quantum-native growth to large coxels (100–1,000+ hexels) by decoupling **local decision complexity** from **total coxel size**.

## 1. Hybrid Architectural Split

Rather than encoding an entire 1,000-hexel trajectory into qubits, the system splits responsibilities:

- **Classical F# / `Hywe.Core` (Master Ledger):**
  - Owns target `CellCount`, global occupancy, macro-level contiguity repair (`Opxel`), and final polygon/volumetric geometry (`Goxel`, `Xyxel`, `Zaxel`).
- **Quantum Oracle (Local Macro-Increment):**
  - Invoked only when growth hits **frontier contention** (sibling collisions or compactness drops).
  - Evaluates a **4–8 step trajectory chunk** across the conflicting siblings—large enough to capture non-trivial mutual blocking ("viveka"), while keeping qubit counts bounded to the local window.

## 2. Deterministic Replay via Override Logs

Because quantum measurement is stochastic, invoking an oracle mid-growth would break bit-exact repeatability. To preserve determinism:

1. Run the quantum (or hybrid) oracle **offline** as a preprocessor.
2. Emit a concrete override stream of `(step, childId, sqnId)` choices.
3. Replay the full 100–1,000+ hexel growth **deterministically** in F# / `Hywe.Core` using the frozen override log.

## 3. Classical Pre-Validation Benchmarks (`Hywe.Core 2026.12.20`)

Before building quantum hardware bridges, we tested three classical F# baselines against `Hywe.Core` to see where local optimization actually moves macroscopic metrics.

### Test A — Unbounded 400-Hexel Growth (4 × 100 hexels)
Compares uniform-`Sqn` growth (`VRCWEE` and best of all 12 vertical `Sqn`s) against 5-step macro-increment coordinate-descent `Sqn` switching from competing seeds `[(0,0); (2,0); (1,-2); (-1,-2)]`:

| Strategy | Cells | Total Perimeter (`cxlPrm`) | Compactness (`Mexel.computeCompactness`) | Connected |
| --- | --- | --- | --- | --- |
| Baseline (`VRCWEE`) | 400 / 400 | 186 | 0.2518 | `true` |
| Baseline + `Opxel.redistributeLayout` | 400 / 400 | 186 | 0.2518 | `true` |
| Best Uniform Vertical `Sqn` (`VRCWEE`) | 400 / 400 | 186 | 0.2518 | `true` |
| 5-Step Macro-Increment (6 overrides) | 400 / 400 | 183 | 0.2493 | `true` |

### Test B — Constrained / Obstacle-Boundary 400-Hexel Growth (4 × 100 hexels)
Same 4 × 100-hexel setup inside a tight bounding box (`[-26..26, -24..24]`) with 3 internal obstacle baffles creating bottlenecks:

| Strategy | Cells | Total Perimeter (`cxlPrm`) | Compactness (`Mexel.computeCompactness`) | Connected |
| --- | --- | --- | --- | --- |
| Constrained Baseline (`VRCWEE`) | 374 / 400 | 223 | 0.0476 | `true` |
| Best Uniform Vertical `Sqn` (`VRCWEE`) | 374 / 400 | 223 | 0.0476 | `true` |
| Constrained + `Opxel.redistributeLayout` | 378 / 400 | 218 | 0.0476 | `true` |
| 5-Step Macro-Increment (13 overrides) | 378 / 400 | 232 | 0.0476 | `true` |

### Test C — Joint Base Selection + Required Adjacency (24-Hexel Parent + 4 × 25-Hexel Children)
Compares `Coxel.coxelChildren` (and `Opxel.redistributeLayout`) against an 80-evaluation Simulated Annealing search over child base hexels on the parent's exterior ring (`Hexel.hxlOfs`) with a 4-edge adjacency ring `[(0,1); (1,2); (2,3); (0,3)]`:

| Strategy | Cells Created | Required Adjacencies | `Mexel` Compactness | `Mexel` Syntax | `Mexel` Total |
| --- | --- | --- | --- | --- | --- |
| `Coxel.coxelChildren` (baseline) | 75 / 100 | 1 / 4 | 49.9607 | 71.0000 | 59.0000 |
| `coxelChildren` + `Opxel.redistributeLayout` | 75 / 100 | 1 / 4 | 49.9607 | 71.0000 | 59.0000 |
| Joint Base SA (80 evaluations) | 100 / 100 | 4 / 4 | 46.3247 | 66.8788 | 59.0000 |

## 4. Conclusions

1. **Mid-growth `Sqn` switching does not beat `Opxel`:** On both unbounded and obstacle-constrained 400-hexel tests, `Opxel.redistributeLayout` matched or beat 5-step macro-increment `Sqn` switching (`378/400` cells with cleaner perimeter `218` vs. `232`).
2. **Joint base-seed selection *does* unlock missing topologies:** `Coxel.coxelChildren` + `Opxel` stalled at `75/100` cells and `1/4` required adjacencies, while searching over parent-boundary base positions achieved `100/100` cells and `4/4` adjacencies in 80 classical evaluations.
3. **Engineering split:** Improvements to child base placement belong directly in classical `Hywe.Core` (F#), while `Hyquan` remains a pure Q# R&D sandbox for quantum-native algorithms, encodings, and long-term exploration.
