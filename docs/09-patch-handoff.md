# 09 — End-to-End JSON Patch Hand-Off (`Hywe.Core` ↔ Solvers)

> **Canonical public spec:** **`Hywe/spec/patch-handoff/v1/`** is the single source of truth for the JSON schemas (`patch-request.schema.json`, `patch-response.schema.json`), exact metric definitions (`CONTRACT.md`), reference `VR`/`HR` conformance fixtures (`fixtures/`), and validator (`validate.ps1`). Do not duplicate the contract tables here.

## Clean Three-Repo Lane Split

| Repository | Responsibility |
| :--- | :--- |
| **`Hywe`** *(public)* | Owns the canonical `PatchHandoff` v1.0 contract, schemas, reference fixtures, and Step 3 gatekeeper rules. |
| **`Hyblood`** | Owns fast native/classical patch optimization (`Blood` `greedy` / `sa`) and `Hywe.Core` seam-export benchmarking. |
| **`Hyquan`** | Focuses on **quantum R&D** (Q# circuits, resource estimation, anisotropic/staggered-square sweeps, reversible-bond Hamiltonians). `cli/PatchHandoff.fs` serves only as a zero-coupling CLI test slot for future Q# patch kernels. |

## Running the Local CLI Slot

```powershell
dotnet run --project cli/Hyquan.Cli.fsproj -- --patch-in samples/sample_patch_request.json --patch-out samples/sample_patch_response.json
```

See [samples/sample_patch_request.json](../samples/sample_patch_request.json) for the local 7-cell `VR` test fixture.
