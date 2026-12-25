# Hyquan

Experimental F# QUBO, simulated annealing, and statevector QAOA explorations over [Hywe.Core](https://www.nuget.org/packages/Hywe.Core) coxel layouts.

## Build & Test

```powershell
dotnet test
```

To build against a sibling local `Hywe` checkout instead of the NuGet package:

```powershell
dotnet test -p:UseLocalHyweCore=true
```
