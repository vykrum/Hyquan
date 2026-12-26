# Hyquan

Pure Q# exploration of quantum-native discrete spatial algorithms inspired by `Hywe.Core` (with zero external package dependencies):
- **`src/Hyquan.Core/src/Axioms.qs`:** Replicated fixed classical axioms from `Hywe.Core` (`Q24` sequences, 6-neighbor offsets, and lattice parity validation/snapping).
- **`src/Hyquan.Core/src/HygridWalk.qs`:** Gate-level quantum walk, superposition, and measurement prototypes.

## Documentation

- [Overview: Redefining HYWE in Quantum Terms](docs/00-overview.md)
- [01 — Fixed Classical Axioms](docs/01-fixed-axioms.md)
- [02 — Quantum Encodings](docs/02-encodings.md)
- [03 — Theoretical Roadmap](docs/03-roadmap.md)

## Running

Open `src/Hyquan.Core/` in VS Code with the **Azure Quantum Development Kit** extension installed, or use the `qsharp` CLI / Python package to run or resource-estimate `Hyquan.Quantum.SampleSingleStepWalk()`.
