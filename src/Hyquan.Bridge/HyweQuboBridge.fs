namespace Hyquan.Bridge

open Hywe.Core

/// <summary>
/// Specification for a single room/cluster with candidate seed coordinates.
/// </summary>
type RoomSpec =
    { Name: string
      TargetCount: int
      CandidateSeeds: (int * int * int) list
      Sqn: Hexel.Sqn }

/// <summary>
/// A generated candidate Coxel with precomputed lattice keys and solo compactness score.
/// </summary>
type CandidateCxl =
    { RoomIndex: int
      CandidateIndex: int
      Name: string
      Cxl: Coxel.Cxl
      CellKeys: Set<int64>
      CompactnessScore: float }

/// <summary>
/// Validation and scoring summary for a decoded QUBO bitmask.
/// </summary>
type DecodedLayoutSummary =
    { Selected: CandidateCxl[]
      HasOnePerRoom: bool
      HasNoOverlap: bool
      AllConnected: bool
      SatisfiedAdjacencies: int
      TotalCells: int }

/// <summary>
/// Translation layer between Hywe.Core Coxel layouts and Hyquan QUBO/QAOA solvers.
/// </summary>
module HyweQuboBridge =
    /// <summary>
    /// Builds candidate Coxels for each room and encodes selection, no-overlap, and adjacency into a QUBO.
    /// </summary>
    let buildCandidateQubo
        (specs: RoomSpec list)
        (requiredAdjacencies: (int * int) list)
        (oneHotPenalty: float)
        (overlapPenalty: float)
        (adjacencyReward: float)
        : CandidateCxl[] * QuboProblem =

        let candidates =
            specs
            |> List.mapi (fun roomIdx spec ->
                spec.CandidateSeeds
                |> List.mapi (fun candIdx (x, y, z) ->
                    let seed = Hexel.Hxl.AV(x, y, z) |> Hexel.hxlVld spec.Sqn
                    let refid = sprintf "%d.%d" (roomIdx + 1) candIdx
                    let cxls =
                        Coxel.coxel
                            spec.Sqn
                            0
                            [| (seed, Coxel.Refid refid, Coxel.Count spec.TargetCount, Coxel.Label spec.Name) |]
                            [||]
                    let cxl = cxls.[0]
                    let keys = cxl.Hxls |> Array.map Hexel.packHxl |> Set.ofArray
                    let prm = Coxel.cxlPrm cxl 0
                    let compactness = 10.0 / float (max 1 prm.Length)
                    { RoomIndex = roomIdx
                      CandidateIndex = candIdx
                      Name = spec.Name
                      Cxl = cxl
                      CellKeys = keys
                      CompactnessScore = compactness }))
            |> List.concat
            |> List.toArray

        let qubo = Qubo.create candidates.Length (float specs.Length * oneHotPenalty)
        let adjSet =
            requiredAdjacencies
            |> List.collect (fun (a, b) -> [ (a, b); (b, a) ])
            |> Set.ofList

        for i in 0 .. candidates.Length - 1 do
            let ci = candidates.[i]
            Qubo.addLinear i (-ci.CompactnessScore - oneHotPenalty) qubo

            for j in i + 1 .. candidates.Length - 1 do
                let cj = candidates.[j]
                if ci.RoomIndex = cj.RoomIndex then
                    Qubo.addQuadratic i j (2.0 * oneHotPenalty) qubo
                else
                    if not (Set.isEmpty (Set.intersect ci.CellKeys cj.CellKeys)) then
                        Qubo.addQuadratic i j overlapPenalty qubo

                    if Set.contains (ci.RoomIndex, cj.RoomIndex) adjSet then
                        let sqn = specs.[ci.RoomIndex].Sqn
                        if Opxel.areAdjacent sqn ci.Cxl cj.Cxl then
                            Qubo.addQuadratic i j (-adjacencyReward) qubo

        candidates, qubo

    /// <summary>
    /// Decodes a QUBO bitmask back into selected candidate Coxels and validates layout constraints.
    /// </summary>
    let decodeAndValidate (specs: RoomSpec list) (requiredAdjacencies: (int * int) list) (candidates: CandidateCxl[]) (mask: int) : DecodedLayoutSummary =
        let selected =
            candidates
            |> Array.mapi (fun i c -> i, c)
            |> Array.filter (fun (i, _) -> ((mask >>> i) &&& 1) = 1)
            |> Array.map snd

        let countsByRoom =
            selected
            |> Array.countBy (fun c -> c.RoomIndex)
            |> Map.ofArray

        let hasOnePerRoom =
            [ 0 .. specs.Length - 1 ]
            |> List.forall (fun r -> Map.tryFind r countsByRoom = Some 1)

        let allKeys = selected |> Array.collect (fun c -> Set.toArray c.CellKeys)
        let hasNoOverlap = (allKeys |> Set.ofArray |> Set.count) = allKeys.Length

        let allConnected =
            selected
            |> Array.forall (fun c ->
                let sqn = specs.[c.RoomIndex].Sqn
                Opxel.isConnected sqn c.Cxl)

        let byRoom =
            selected
            |> Array.groupBy (fun c -> c.RoomIndex)
            |> Array.map (fun (r, cs) -> r, cs.[0])
            |> Map.ofArray

        let satisfiedAdjacencies =
            requiredAdjacencies
            |> List.filter (fun (r1, r2) ->
                match Map.tryFind r1 byRoom, Map.tryFind r2 byRoom with
                | Some c1, Some c2 ->
                    let sqn = specs.[r1].Sqn
                    Opxel.areAdjacent sqn c1.Cxl c2.Cxl
                | _ -> false)
            |> List.length

        { Selected = selected
          HasOnePerRoom = hasOnePerRoom
          HasNoOverlap = hasNoOverlap
          AllConnected = allConnected
          SatisfiedAdjacencies = satisfiedAdjacencies
          TotalCells = allKeys.Length }
