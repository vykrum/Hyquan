# Hyquan.Core (Q#)

Self-contained Q# project with zero external dependencies:
- `src/Axioms.qs`: Replicated `Q24` sequence operator offsets, 6-neighbor adjacency, and lattice parity rules (referenced from `Hywe.Core`).
- `src/Primitives.qs`: Reusable Q# control and uncomputation helpers (`ApplyOnInt`).
- `src/HexelWalk.qs`: Single-hexel quantum walk (`SampleSingleStepWalk`).
- `src/SiblingClusters.qs`: 2-sibling ring cluster QAOA (`SampleSiblingClusters`) with collision penalties, adjacency rewards, and `Axioms.qs` decoding.
- `src/SiblingSearch.qs`: Grover / amplitude amplification (`SampleSiblingGrover`) over 2-sibling `Q24` choices with a collision-free phase oracle.

## Running

Open this folder in VS Code with the **Azure Quantum Development Kit** extension installed, then run or resource-estimate `Hyquan.Quantum.SampleSiblingClusters()` (entry point) or `Hyquan.Quantum.SampleSingleStepWalk()`.
