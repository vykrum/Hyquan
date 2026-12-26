# Hyquan

Experimental F# and Q# explorations over [Hywe.Core](https://www.nuget.org/packages/Hywe.Core) coxel layouts:
- **Q# (`src/Hyquan.Core/`):** Gate-level quantum core (quantum walks, uncomputation, sibling-entanglement circuits).
- **F# (`src/Hyquan.Bridge/`):** `Hywe.Core` interoperability—fixed classical axioms (`Axioms.fs`), QUBO/QAOA, and classical baselines.

## Documentation

- [Overview: Redefining HYWE in Quantum Terms](docs/00-overview.md)
- [01 — Fixed Classical Axioms](docs/01-fixed-axioms.md)
- [02 — Quantum Encodings](docs/02-encodings.md)
- [03 — Theoretical Roadmap](docs/03-roadmap.md)

## Build & Test

```powershell
dotnet test
```

To build against a sibling local `Hywe` checkout instead of the NuGet package:

```powershell
dotnet test -p:UseLocalHyweCore=true
```
