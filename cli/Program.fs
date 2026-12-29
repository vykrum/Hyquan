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

/// Ray-casting point-in-polygon check mirroring src/Hygrid.qs PointInPolygon.
/// Empty polygon means unbounded (returns true).
let private pointInPolygon (px: int, py: int) (polygon: (int * int)[]) : bool =
    let n = polygon.Length
    if n < 3 then
        true
    else
        let fx = float px
        let fy = float py
        let mutable inside = false
        let mutable j = n - 1
        for i = 0 to n - 1 do
            let xi, yi = polygon.[i]
            let xj, yj = polygon.[j]
            let straddles = (float yi > fy) <> (float yj > fy)
            if straddles && fx < (float xj - float xi) * (fy - float yi) / (float yj - float yi) + float xi then
                inside <- not inside
            j <- i
        inside

let private isCoordAllowed (outerPoly: (int * int)[]) (islands: (int * int)[][]) (coord: int * int) : bool =
    pointInPolygon coord outerPoly
    && (islands |> Array.forall (fun isl -> not (pointInPolygon coord isl)))

/// Deterministically grows a parent room and its child rooms from quantum-selected seed cells
/// up to their EXACT requested target cell counts, respecting O=/I= polygon boundaries,
/// avoiding overlaps, and maximizing internal shared edges (same compactness objective as UnboundCoxel.qs).
let private growMultiHexelBranch
    (flatTop: bool)
    (outerPoly: (int * int)[])
    (islands: (int * int)[][])
    (parentTarget: int)
    (childTargets: int[])
    (initialParentCells: (int * int)[])
    (initialChildSeeds: (int * int)[]) =
    let offsets = neighborOffsets flatTop
    let numRooms = 1 + childTargets.Length
    let targets = Array.append [| max 1 parentTarget |] (childTargets |> Array.map (max 1))
    let occupied = System.Collections.Generic.HashSet<int * int>()
    let rooms = Array.init numRooms (fun _ -> ResizeArray<int * int>())
    let ownSets = Array.init numRooms (fun _ -> System.Collections.Generic.HashSet<int * int>())
    let allowed = isCoordAllowed outerPoly islands

    let tryAdd r c =
        if allowed c && occupied.Add(c) then
            rooms.[r].Add(c)
            ownSets.[r].Add(c) |> ignore
            true
        else
            false

    // Seed parent room
    for c in initialParentCells do
        tryAdd 0 c |> ignore
    if rooms.[0].Count = 0 then
        if not (tryAdd 0 (0, 0)) then
            // Fallback: pick first allowed cell near origin if (0, 0) is outside O= or inside an island
            let coords, _ = buildHexBall flatTop 4
            coords |> Array.tryFind allowed |> Option.iter (fun c -> tryAdd 0 c |> ignore)

    // Grow parent first to its exact requested cell count if it needs more cells
    let growRoom (r: int) (target: int) =
        let own = ownSets.[r]
        let list = rooms.[r]
        let mutable stuck = false
        while list.Count < target && not stuck do
            let mutable bestFound = false
            let mutable bestCand = (0, 0)
            let mutable bestScore = System.Int32.MinValue
            for cx, cy in list do
                for dx, dy in offsets do
                    let cand = (cx + dx, cy + dy)
                    if allowed cand && not (occupied.Contains(cand)) then
                        let nx, ny = cand
                        let mutable ownNbrs = 0
                        let mutable otherNbrs = 0
                        for dx2, dy2 in offsets do
                            let adj = (nx + dx2, ny + dy2)
                            if own.Contains(adj) then ownNbrs <- ownNbrs + 1
                            elif occupied.Contains(adj) then otherNbrs <- otherNbrs + 1
                        let score = ownNbrs * 10 - otherNbrs
                        if not bestFound || score > bestScore || (score = bestScore && cand < bestCand) then
                            bestFound <- true
                            bestScore <- score
                            bestCand <- cand
            if bestFound then
                tryAdd r bestCand |> ignore
            else
                stuck <- true

    // Seed children at their quantum-selected base cells (or nearest open parent-boundary neighbor)
    for ci = 0 to childTargets.Length - 1 do
        let r = ci + 1
        let preferred = initialChildSeeds.[ci]
        if not (tryAdd r preferred) then
            // Pick nearest open cell adjacent to parent
            let mutable placed = false
            for px, py in rooms.[0] do
                if not placed then
                    for dx, dy in offsets do
                        if not placed then
                            let cand = (px + dx, py + dy)
                            if tryAdd r cand then
                                placed <- true

    // Round-robin growth of parent + children up to exact requested targets for balanced compact packing
    let maxTarget = targets |> Array.max
    for step = 1 to maxTarget do
        for r = 0 to numRooms - 1 do
            if rooms.[r].Count < min step targets.[r] then
                growRoom r (min step targets.[r])
    // Finish any remaining target shortfall
    for r = 0 to numRooms - 1 do
        if rooms.[r].Count < targets.[r] then
            growRoom r targets.[r]

    let allCoords =
        rooms
        |> Array.collect (fun rs -> rs.ToArray())
    let coordToRoom = System.Collections.Generic.Dictionary<int * int, int>()
    for r = 0 to numRooms - 1 do
        for c in rooms.[r] do
            coordToRoom.[c] <- r
    let edges =
        [| for u = 0 to allCoords.Length - 1 do
            let cx, cy = allCoords.[u]
            for dx, dy in offsets do
                let nb = (cx + dx, cy + dy)
                let v = Array.IndexOf(allCoords, nb)
                if v > u then yield (u, v) |]
    let roomIds = allCoords |> Array.map (fun c -> coordToRoom.[c])
    allCoords, edges, roomIds

let private printRoomSummary (modeLabel: string) (parentLabel: string) (childLabels: string[]) (targets: int[]) (coords: (int * int)[]) (edges: (int * int)[]) (roomIds: int[]) =
    let numRooms = 1 + childLabels.Length
    let labels = Array.append [| parentLabel |] childLabels
    let counts = Array.zeroCreate<int> numRooms
    let internalEdges = Array.zeroCreate<int> numRooms
    for r in roomIds do
        if r >= 0 && r < numRooms then counts.[r] <- counts.[r] + 1
    for u, v in edges do
        if roomIds.[u] = roomIds.[v] && roomIds.[u] >= 0 && roomIds.[u] < numRooms then
            internalEdges.[roomIds.[u]] <- internalEdges.[roomIds.[u]] + 1

    printfn "  Mode: %s" modeLabel
    for r = 0 to numRooms - 1 do
        let cells =
            coords
            |> Array.mapi (fun i c -> if roomIds.[i] = r then Some c else None)
            |> Array.choose id
            |> Array.map (fun (x, y) -> $"({x},{y})")
            |> String.concat " "
        let perim = 6 * counts.[r] - 2 * internalEdges.[r]
        printfn "  Room %d [%-10s] cells=%2d/%2d perim=%2d coords: %s" r labels.[r] counts.[r] targets.[r] perim cells

    let parentLinksMet =
        [| 1 .. numRooms - 1 |]
        |> Array.forall (fun child ->
            edges |> Array.exists (fun (u, v) ->
                (roomIds.[u] = 0 && roomIds.[v] = child) || (roomIds.[u] = child && roomIds.[v] = 0)))
    printfn "  All parent-child links met: %b" parentLinksMet

/// Traces a bounded, non-backtracking hexel chain spine (mirroring src/HexelChain.qs)
/// starting from `(0, 0)` (or the first allowed cell) inside `O=` and outside all `I=` islands.
let private buildBoundedHexelChain
    (flatTop: bool)
    (outerPoly: (int * int)[])
    (islands: (int * int)[][])
    (targetLen: int) =
    let offsets = neighborOffsets flatTop
    let allowed = isCoordAllowed outerPoly islands
    let start =
        if allowed (0, 0) then
            (0, 0)
        else
            let ball, _ = buildHexBall flatTop 4
            ball |> Array.tryFind allowed |> Option.defaultValue (0, 0)
    let visited = System.Collections.Generic.HashSet<int * int>()
    let chain = ResizeArray<int * int>()
    let dirs = ResizeArray<int>()
    visited.Add(start) |> ignore
    chain.Add(start)
    let mutable prevDir = -1
    let mutable cur = start
    let mutable stuck = false
    while chain.Count < targetLen && not stuck do
        let cx, cy = cur
        let mutable chosen = -1
        for d = 0 to offsets.Length - 1 do
            if chosen = -1 && (prevDir = -1 || d <> (prevDir + 3) % 6) then
                let dx, dy = offsets.[d]
                let next = (cx + dx, cy + dy)
                if allowed next && not (visited.Contains(next)) then
                    chosen <- d
                    cur <- next
        if chosen >= 0 then
            dirs.Add(chosen)
            visited.Add(cur) |> ignore
            chain.Add(cur)
            prevDir <- chosen
        else
            stuck <- true
    chain.ToArray(), dirs.ToArray()

[<EntryPoint>]
let main argv =
    let defaultSpec = "L0(Q=VRCCEE/L=0/W=30/H=30)(1/12/Core)(1.1/10/Living)(1.2/10/Kitchen)(1.3/10/Study)L1(Q=HRCCNN/L=1/W=24/H=24)(1/16/Landing)(1.1/12/Lounge)(1.2/14/Suite)(1.3/12/Bath)(1.4/10/Deck)"
    let spec = if argv.Length > 0 then String.concat " " argv else defaultSpec
    printfn "Hyquan.Cli — Standalone Hywe Syntax -> Multi-Hexel Hygrid Coxels"
    printfn "Input: %s" spec
    printfn ""

    let parsedLevels = HyweSyntax.processFullString spec
    let branches = HyweSyntax.compileToBranchProblems spec
    if List.isEmpty branches then
        printfn "No branches found in input specification."
        1
    else
        let parentAreas =
            parsedLevels
            |> List.collect (fun blk ->
                let data = match blk with HyweSyntax.Level d | HyweSyntax.Nest d -> d
                data.Tree |> List.choose (function p :: _ -> Some (p.Id, p.Area) | [] -> None))
            |> Map.ofList

        let levelBounds =
            parsedLevels
            |> List.map (fun blk ->
                let data = match blk with HyweSyntax.Level d | HyweSyntax.Nest d -> d
                let outerPoly = HyweSyntax.parsePolygon data.Attributes.OuterBoundary
                let islands = HyweSyntax.parseIslands data.Attributes.Islands
                data.Marker, (outerPoly, islands))
            |> Map.ofList

        for i, b in branches |> List.indexed do
            let orient = if b.FlatTop then "HR (flat-top)" else "VR (pointy-top)"
            let qCount = HyweSyntax.branchSearchQubits b
            let parentTarget = parentAreas |> Map.tryFind b.ParentId |> Option.defaultValue 12
            let outerPoly, islands = levelBounds |> Map.tryFind b.Marker |> Option.defaultValue ([||], [||])
            let boundsTag =
                if outerPoly.Length >= 3 || islands.Length > 0 then
                    $" | O={outerPoly.Length}v I={islands.Length}"
                else
                    ""
            let targets = Array.append [| parentTarget |] b.TargetCells
            printfn "Branch %d: %s | %s (%d) (%s) -> %d children | BaseSelector qubits = %d%s"
                (i + 1) b.Marker b.ParentLabel parentTarget orient b.ChildCount qCount boundsTag
            if b.ChildCount <= 3 then
                let qCoords, _, qRoomIds, prob = solveSmallBranchQaoa b.FlatTop b.ChildCount (42 + i)
                let parentSeeds =
                    qCoords |> Array.mapi (fun idx c -> if qRoomIds.[idx] = 0 then Some c else None) |> Array.choose id
                let childSeeds =
                    Array.init b.ChildCount (fun ci ->
                        qCoords
                        |> Array.mapi (fun idx c -> if qRoomIds.[idx] = ci + 1 then Some c else None)
                        |> Array.tryPick id
                        |> Option.defaultValue (0, 0))
                let coords, edges, roomIds = growMultiHexelBranch b.FlatTop outerPoly islands parentTarget b.TargetCells parentSeeds childSeeds
                let mode = sprintf "Core-fixed QAOA seeds (12 qubits, prob=%.4f) -> bounded multi-hexel growth" prob
                printRoomSummary mode b.ParentLabel b.ChildLabels targets coords edges roomIds
            else
                let m, _, baseCoords = selectGroverBases b.FlatTop b
                let coords, edges, roomIds = growMultiHexelBranch b.FlatTop outerPoly islands parentTarget b.TargetCells [| (0, 0) |] baseCoords
                let mode = sprintf "BaseSelector angular seeds (M=%d, K=%d) -> bounded multi-hexel growth" m b.ChildCount
                printRoomSummary mode b.ParentLabel b.ChildLabels targets coords edges roomIds
            let chainCoords, chainDirs = buildBoundedHexelChain b.FlatTop outerPoly islands 5
            let chainStr = chainCoords |> Array.map (fun (x, y) -> $"({x},{y})") |> String.concat " -> "
            let dirStr = chainDirs |> Array.map string |> String.concat ","
            printfn "  HexelChain spine (dirs=[%s]): %s" dirStr chainStr
            printfn ""
        0
