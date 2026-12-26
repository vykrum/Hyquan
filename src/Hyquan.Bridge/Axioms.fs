namespace Hyquan.Bridge

open Hywe.Core

/// <summary>
/// Fixed classical axioms from Hywe.Core: the 24 sequence operators (Q24),
/// neighbor offsets, and small bounded lattice patches for quantum experiments.
/// </summary>
module Axioms =
    /// <summary>
    /// All 24 canonical Hexel.Sqn sequence operators.
    /// </summary>
    let allSqns : Hexel.Sqn[] =
        Microsoft.FSharp.Reflection.FSharpType.GetUnionCases(typeof<Hexel.Sqn>)
        |> Array.map (fun uc -> Microsoft.FSharp.Reflection.FSharpValue.MakeUnion(uc, [||]) :?> Hexel.Sqn)

    /// <summary>
    /// Returns the 7-hexel neighborhood (center + 6 neighbors) ordered by the given Sqn.
    /// </summary>
    let localRing (sqn: Hexel.Sqn) (center: int * int * int) : Hexel.Hxl[] =
        let x, y, z = center
        let seed = Hexel.Hxl.AV(x, y, z) |> Hexel.hxlVld sqn
        Hexel.adjacent sqn seed
