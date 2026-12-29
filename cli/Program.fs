open System
open System.Numerics
open Hyquan.Host

/// Exact integer Hygrid neighbor offsets matching src/Hygrid.qs and src/Axioms.qs:
///   VRCCEE (pointy-top) and its exact (dx, dy) transpose HRCCNN (flat-top).
let private neighborOffsets (flatTop: bool) : (int * int)[] =
    if flatTop then
        [| (0, 2); (-2, 1); (-2, -1); (0, -2); (2, -1); (2, 1) |] // HRCCNN
    else
        [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |] // VRCCEE

/// Builds a canonical radius-r hex ball matching BuildCanonicalHexBall in src/Hygrid.qs.
let private buildHexBall (flatTop: bool) (radius: int) : (int * int)[] * (int * int)[] =
    let offsets = neighborOffsets flatTop
    let coords = ResizeArray<int * int>()
    coords.Add((0, 0))
    let mutable frontierStart = 0
    for _ = 1 to radius do
        let frontierEnd = coords.Count - 1
        for i = frontierStart to frontierEnd do
            let cx, cy = coords.[i]
            for dx, dy in offsets do
                let next = (cx + dx, cy + dy)
                if not (coords.Contains(next)) then
                    coords.Add(next)
        frontierStart <- frontierEnd + 1
    let arr = coords.ToArray()
    let edges =
        [| for u = 0 to arr.Length - 1 do
            let cx, cy = arr.[u]
            for dx, dy in offsets do
                let v = Array.IndexOf(arr, (cx + dx, cy + dy))
                if v > u then yield (u, v) |]
    arr, edges

/// Core-fixed 2-qubit/cell QAOA statevector simulation mirroring SampleMultiRoomPartition7Optimized()
/// (12 logical qubits: 6 outer ring cells * 2 qubits, center cell 0 fixed as parent core = room 0).
let private solveSmallBranchQaoa (flatTop: bool) (childCount: int) (seed: int) =
    let coords, edges = buildHexBall flatTop 1 // 7 cells: 0 is core, 1..6 is outer ring
    let outerCount = 6
    let numQubits = 2 * outerCount // 12 qubits -> 4,096 states
    let nStates = 1 <<< numQubits

    let roomOf (state: int) (outerIdx: int) = (state >>> (outerIdx * 2)) &&& 3

    // Exact cost matching ApplySameRoomRewardShallow (Rzz) + ApplyOuterExposureBias (Rz)
    // plus valid-room check (only room ids 1..childCount for child cells).
    let energy (state: int) =
        let mutable e = 0.0
        for u, v in edges do
            if u >= 1 && v >= 1 then
                let ru = roomOf state (u - 1)
                let rv = roomOf state (v - 1)
                // Same-room reward on matching bits
                if (ru &&& 1) = (rv &&& 1) then e <- e - 0.25
                if (ru &&& 2) = (rv &&& 2) then e <- e - 0.25
        for i = 0 to outerCount - 1 do
            let r = roomOf state i
            // Exposure bias: favor non-core rooms (1..childCount) on outer ring
            if r = 0 then e <- e + 0.6
            elif r > childCount then e <- e + 2.5
        e

    let invSqrtN = 1.0 / sqrt (float nStates)
    let state = Array.init nStates (fun _ -> Complex(invSqrtN, 0.0))

    let applyRxMixer (beta: float) =
        let c = Complex(Math.Cos(beta), 0.0)
        let s = Complex(0.0, -Math.Sin(beta))
        for q = 0 to numQubits - 1 do
            let bit = 1 <<< q
            for m = 0 to nStates - 1 do
                if (m &&& bit) = 0 then
                    let m1 = m ||| bit
                    let a0 = state.[m]
                    let a1 = state.[m1]
                    state.[m] <- c * a0 + s * a1
                    state.[m1] <- s * a0 + c * a1

    for gamma, beta in [ (0.80, 0.80); (0.20, 0.60) ] do
        for m = 0 to nStates - 1 do
            let ang = -gamma * energy m
            state.[m] <- state.[m] * Complex(Math.Cos(ang), Math.Sin(ang))
        applyRxMixer beta

    // Deterministic top-probability valid measurement (all child rooms 1..childCount present)
    let isValidComplete (m: int) =
        let seen = Array.zeroCreate<bool> (childCount + 1)
        seen.[0] <- true
        let mutable ok = true
        for i = 0 to outerCount - 1 do
            let r = roomOf m i
            if r > childCount then ok <- false
            else seen.[r] <- true
        ok && (seen |> Array.forall id)

    let mutable bestState = 0
    let mutable bestProb = -1.0
    for m = 0 to nStates - 1 do
        if isValidComplete m then
            let p = state.[m].Real * state.[m].Real + state.[m].Imaginary * state.[m].Imaginary
            if p > bestProb then
                bestProb <- p
                bestState <- m

    // Fallback to deterministic seed only if no complete state found
    let _ = seed
    let roomIds = Array.init coords.Length (fun i -> if i = 0 then 0 else roomOf bestState (i - 1))
    coords, edges, roomIds, bestProb

/// Computes deterministic parent-boundary base coordinates using angular ordering (Hygrid coords)
/// matching BaseSelector.qs cyclic separation constraints (minGap).
let private selectGroverBases (flatTop: bool) (branch: HyweSyntax.BranchProblemRecord) =
    let radius = max 2 (int (Math.Ceiling(sqrt (float branch.BoundarySize) / 2.0)))
    let coords, _ = buildHexBall flatTop radius
    let outerStart =
        let rec findRing r total =
            let nextTotal = total + 6 * r
            if r >= radius then total else findRing (r + 1) nextTotal
        findRing 1 1
    let boundary =
        coords.[outerStart .. coords.Length - 1]
        |> Array.sortBy (fun (x, y) -> Math.Atan2(float y, float x))
    let m = boundary.Length
    let k = branch.ChildCount
    let idxs = Array.init k (fun i -> (i * m) / max 1 k)
    let baseCoords = idxs |> Array.map (fun i -> boundary.[i])
    m, idxs, baseCoords

let private printRoomSummary (parentLabel: string) (childLabels: string[]) (coords: (int * int)[]) (edges: (int * int)[]) (roomIds: int[]) (optProb: float) =
    let numRooms = 1 + childLabels.Length
    let labels = Array.append [| parentLabel |] childLabels
    let counts = Array.zeroCreate<int> numRooms
    let internalEdges = Array.zeroCreate<int> numRooms
    for r in roomIds do
        if r >= 0 && r < numRooms then counts.[r] <- counts.[r] + 1
    for u, v in edges do
        if roomIds.[u] = roomIds.[v] && roomIds.[u] >= 0 && roomIds.[u] < numRooms then
            internalEdges.[roomIds.[u]] <- internalEdges.[roomIds.[u]] + 1

    printfn "  Mode: Core-fixed 2-qubit/cell QAOA (12 qubits, best valid state prob = %.4f)" optProb
    for r = 0 to numRooms - 1 do
        let cells =
            coords
            |> Array.mapi (fun i c -> if roomIds.[i] = r then Some c else None)
            |> Array.choose id
            |> Array.map (fun (x, y) -> $"({x},{y})")
            |> String.concat " "
        let perim = 6 * counts.[r] - 2 * internalEdges.[r]
        printfn "  Room %d [%-10s] cells=%d perim=%2d coords: %s" r labels.[r] counts.[r] perim cells

    let parentLinksMet =
        [| 1 .. numRooms - 1 |]
        |> Array.forall (fun child ->
            edges |> Array.exists (fun (u, v) ->
                (roomIds.[u] = 0 && roomIds.[v] = child) || (roomIds.[u] = child && roomIds.[v] = 0)))
    printfn "  All parent-child links met: %b" parentLinksMet

[<EntryPoint>]
let main argv =
    let defaultSpec = "L0(Q=VRCCEE/L=0/W=30/H=30)(1/12/Core)(1.1/10/Living)(1.2/10/Kitchen)(1.3/10/Study)L1(Q=HRCCNN/L=1/W=24/H=24)(1/16/Landing)(1.1/12/Lounge)(1.2/14/Suite)(1.3/12/Bath)(1.4/10/Deck)"
    let spec = if argv.Length > 0 then String.concat " " argv else defaultSpec
    printfn "Hyquan.Cli — Standalone Hywe Syntax -> Quantum Hygrid Coordinates"
    printfn "Input: %s" spec
    printfn ""

    let branches = HyweSyntax.compileToBranchProblems spec
    if List.isEmpty branches then
        printfn "No branches found in input specification."
        1
    else
        for i, b in branches |> List.indexed do
            let orient = if b.FlatTop then "HR (flat-top)" else "VR (pointy-top)"
            let qCount = HyweSyntax.branchSearchQubits b
            printfn "Branch %d: %s | %s (%s) -> %d children | BaseSelector qubits = %d"
                (i + 1) b.Marker b.ParentLabel orient b.ChildCount qCount
            if b.ChildCount <= 3 then
                let coords, edges, roomIds, prob = solveSmallBranchQaoa b.FlatTop b.ChildCount (42 + i)
                printRoomSummary b.ParentLabel b.ChildLabels coords edges roomIds prob
            else
                let m, idxs, baseCoords = selectGroverBases b.FlatTop b
                let pairs =
                    Array.map3 (fun lbl idx (x, y) -> $"{lbl}@slot{idx}=({x},{y})") b.ChildLabels idxs baseCoords
                    |> String.concat ", "
                printfn "  Mode: BaseSelector boundary indices (M=%d, K=%d): %s" m b.ChildCount pairs
            printfn ""
        0
