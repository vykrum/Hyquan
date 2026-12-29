open System
open System.Collections.Generic
open System.Numerics
open System.Text.Json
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

let private parseCoordOpt (raw: string) : (int * int) option =
    if String.IsNullOrWhiteSpace(raw) || raw.Trim() = "0" then
        None
    else
        let parts = raw.Split([| ','; ' ' |], StringSplitOptions.RemoveEmptyEntries)
        if parts.Length >= 2 then
            match Double.TryParse(parts.[0].Trim()), Double.TryParse(parts.[1].Trim()) with
            | (true, x), (true, y) -> Some (int (Math.Round(x)), int (Math.Round(y)))
            | _ -> None
        else
            None

/// Core-fixed 2-qubit/cell QAOA statevector simulation mirroring SampleMultiRoomPartition7Optimized()
/// (12 logical qubits: 6 outer ring cells * 2 qubits, center cell 0 fixed as parent core = room 0).
/// Returns the top `topN` highest-probability distinct valid states as (probability, preferredAngles[]).
let private selectTopQaoaSectorAngles (flatTop: bool) (childCount: int) (topN: int) : (float * float[])[] =
    let _, edges = buildHexBall flatTop 1 // 7 cells: 0 is core, 1..6 is outer ring
    let outerCount = 6
    let numQubits = 2 * outerCount // 12 qubits -> 4,096 states
    let nStates = 1 <<< numQubits
    let roomOf (state: int) (outerIdx: int) = (state >>> (outerIdx * 2)) &&& 3

    let energy (state: int) =
        let mutable e = 0.0
        for u, v in edges do
            if u >= 1 && v >= 1 then
                let ru = roomOf state (u - 1)
                let rv = roomOf state (v - 1)
                if (ru &&& 1) = (rv &&& 1) then e <- e - 0.25
                if (ru &&& 2) = (rv &&& 2) then e <- e - 0.25
        for i = 0 to outerCount - 1 do
            let r = roomOf state i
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

    let ringCoords, _ = buildHexBall flatTop 1
    let isValidComplete (m: int) =
        let seen = Array.zeroCreate<bool> (childCount + 1)
        seen.[0] <- true
        let mutable ok = true
        for i = 0 to outerCount - 1 do
            let r = roomOf m i
            if r > childCount then ok <- false
            else seen.[r] <- true
        ok && (seen |> Array.forall id)

    let anglesOf (m: int) =
        Array.init childCount (fun ci ->
            let targetRoom = ci + 1
            let matching =
                [| 0 .. outerCount - 1 |]
                |> Array.choose (fun i ->
                    if roomOf m i = targetRoom then
                        let x, y = ringCoords.[i + 1]
                        Some (float x, float y)
                    else
                        None)
            if matching.Length = 0 then
                (float ci * 2.0 * Math.PI) / float (max 1 childCount) - Math.PI
            else
                let mx = matching |> Array.averageBy fst
                let my = matching |> Array.averageBy snd
                Math.Atan2(my, mx))

    let ranked =
        [| for m = 0 to nStates - 1 do
            if isValidComplete m then
                let p = state.[m].Real * state.[m].Real + state.[m].Imaginary * state.[m].Imaginary
                yield p, anglesOf m |]
        |> Array.sortByDescending fst
        |> Array.distinctBy (fun (_, angs) -> angs |> Array.map (fun a -> Math.Round(a, 2)))
    let takeCount = max 1 (min topN ranked.Length)
    if ranked.Length = 0 then
        [| 1.0, Array.init childCount (fun ci -> (float ci * 2.0 * Math.PI) / float (max 1 childCount) - Math.PI) |]
    else
        ranked |> Array.take takeCount

/// Angular distance on [-pi, pi].
let private angleDiff a b =
    let d = abs (a - b) % (2.0 * Math.PI)
    if d > Math.PI then 2.0 * Math.PI - d else d

type RoomOutput = {
    Id: string
    Label: string
    TargetCells: int
    CellCount: int
    PerimeterEdges: int
    Exposed: bool
    StepDepth: int
    Coords: int[][]
}

type LevelMetricsOutput = {
    TotalRooms: int
    CreatedRooms: int
    AllRoomsCreated: bool
    TotalHexels: int
    TotalTargetHexels: int
    TotalPerimeterEdges: int
    CompactnessIndex: float
    ExposedRooms: int
    ExposedPct: float
    ParentLinksMet: int
    ParentLinksTotal: int
    AllParentLinksMet: bool
    MeanStepDepth: float
    MaxStepDepth: int
    Overlaps: int
}

type LevelOutput = {
    Marker: string
    Sequence: string
    Orientation: string
    OuterVertices: int
    IslandCount: int
    InheritedFootprint: bool
    ScaleFactor: float
    AnchorCoord: int[]
    Metrics: LevelMetricsOutput
    Rooms: RoomOutput[]
    HexelChainSpine: int[][]
    HexelChainDirs: int[]
}

let private growRoomCells
    (offsets: (int * int)[])
    (allowed: (int * int) -> bool)
    (occupied: HashSet<int * int>)
    (reserved: HashSet<int * int>)
    (roomList: ResizeArray<int * int>)
    (ownSet: HashSet<int * int>)
    (target: int) =
    let mutable stuck = false
    while roomList.Count < target && not stuck do
        let mutable sumX = 0.0
        let mutable sumY = 0.0
        for rx, ry in roomList do
            sumX <- sumX + float rx
            sumY <- sumY + float ry
        let cnt = float (max 1 roomList.Count)
        let centX = sumX / cnt
        let centY = sumY / cnt
        let mutable bestFound = false
        let mutable bestCand = (0, 0)
        let mutable bestScore = Double.NegativeInfinity
        for cx, cy in roomList do
            for dx, dy in offsets do
                let cand = (cx + dx, cy + dy)
                if allowed cand && not (occupied.Contains(cand)) then
                    let nx, ny = cand
                    let mutable ownNbrs = 0
                    let mutable otherNbrs = 0
                    for dx2, dy2 in offsets do
                        let adj = (nx + dx2, ny + dy2)
                        if ownSet.Contains(adj) then ownNbrs <- ownNbrs + 1
                        elif occupied.Contains(adj) then otherNbrs <- otherNbrs + 1
                    let dxC = float nx - centX
                    let dyC = float ny - centY
                    let distSq = dxC * dxC + dyC * dyC
                    let resPenalty = if reserved.Contains(cand) then 12.0 else 0.0
                    let score = float ownNbrs * 10.0 - float otherNbrs - distSq * 0.05 - resPenalty
                    if not bestFound || score > bestScore || (score = bestScore && cand < bestCand) then
                        bestFound <- true
                        bestScore <- score
                        bestCand <- cand
        if bestFound then
            occupied.Add(bestCand) |> ignore
            roomList.Add(bestCand)
            ownSet.Add(bestCand) |> ignore
        else
            stuck <- true

/// Solves a full nested Hywe level recursively using a SINGLE global occupancy ledger
/// so every branch grows from the ACTUAL placed coordinates of its parent room.
/// Supports E=/B= anchors, L0->L1/N# footprint inheritance, X=/O= proportional site scaling,
/// and `variantIdx` for sampling distinct top-N quantum superposition alternatives (e.g. --top 24).
let private solveLevelRecursive (prevFootprint: HashSet<int * int> option) (variantIdx: int) (blk: HyweSyntax.LexelBlock) : LevelOutput * HashSet<int * int> =
    let data = match blk with HyweSyntax.Level d | HyweSyntax.Nest d -> d
    let flatTop = HyweSyntax.isFlatTopSequence data.Attributes.Sequence
    let orient = if flatTop then "HR (flat-top)" else "VR (pointy-top)"
    let offsets = neighborOffsets flatTop
    let outerPoly = HyweSyntax.parsePolygon data.Attributes.OuterBoundary
    let islands = HyweSyntax.parseIslands data.Attributes.Islands

    let isNest = match blk with HyweSyntax.Nest _ -> true | HyweSyntax.Level _ -> false
    let inheritFootprint =
        match prevFootprint with
        | Some fp when fp.Count > 0 && (outerPoly.Length < 3 || isNest) -> true
        | _ -> false

    let allowed (coord: int * int) =
        let polyOk = isCoordAllowed outerPoly islands coord
        if not polyOk then false
        elif inheritFootprint then prevFootprint.Value.Contains(coord)
        else true

    // --- #4: Site scaling (X= explicit scale + O=/footprint capacity fit) ---
    let rawSum =
        data.Tree
        |> List.collect id
        |> List.distinctBy (fun n -> n.Id)
        |> List.sumBy (fun n -> max 1 n.Area)

    let xScale = if data.Attributes.Scale > 0.0 then data.Attributes.Scale else 1.0
    let capacityOpt =
        if inheritFootprint then
            Some prevFootprint.Value.Count
        elif outerPoly.Length >= 3 then
            let xs = outerPoly |> Array.map fst
            let ys = outerPoly |> Array.map snd
            let minX, maxX = Array.min xs, Array.max xs
            let minY, maxY = Array.min ys, Array.max ys
            // Count actual valid parity hexels inside O= and outside I=
            let mutable cap = 0
            for y = minY to maxY do
                for x = minX to maxX do
                    let parityOk =
                        if flatTop then
                            let xm = ((x % 4) + 4) % 4
                            let ym = ((y % 2) + 2) % 2
                            (xm = 0 && ym = 0) || (xm = 2 && ym = 1)
                        else
                            let ym = ((y % 4) + 4) % 4
                            let xm = ((x % 2) + 2) % 2
                            (ym = 0 && xm = 0) || (ym = 2 && xm = 1)
                    if parityOk && allowed (x, y) then
                        cap <- cap + 1
            if cap > 0 then Some cap else None
        else
            None

    let scaledSum = float rawSum * xScale
    let autoFitFactor =
        match capacityOpt with
        | Some cap when scaledSum > 0.0 && (outerPoly.Length >= 3 || scaledSum > float cap) -> float cap / scaledSum
        | _ -> 1.0
    let effectiveScale = xScale * autoFitFactor
    let scaleArea (raw: int) = max 1 (int (Math.Round(float (max 1 raw) * effectiveScale)))

    // --- #2: Anchor selection from B= or E= ---
    let preferredAnchor =
        parseCoordOpt data.Attributes.Base
        |> Option.orElseWith (fun () -> parseCoordOpt data.Attributes.Entry)
        |> Option.defaultValue (0, 0)

    let snapToAllowed (target: int * int) =
        if allowed target then
            target
        elif inheritFootprint then
            let tx, ty = target
            prevFootprint.Value
            |> Seq.filter allowed
            |> Seq.sortBy (fun (x, y) -> (x - tx) * (x - tx) + (y - ty) * (y - ty))
            |> Seq.tryHead
            |> Option.defaultValue target
        else
            let ball, _ = buildHexBall flatTop 6
            let tx, ty = target
            ball
            |> Array.map (fun (dx, dy) -> (tx + dx, ty + dy))
            |> Array.tryFind allowed
            |> Option.orElseWith (fun () -> ball |> Array.tryFind allowed)
            |> Option.defaultValue target

    let rootAnchor = snapToAllowed preferredAnchor

    let occupied = HashSet<int * int>()
    let roomOrder = ResizeArray<string>()
    let roomCells = Dictionary<string, ResizeArray<int * int>>()
    let roomOwn = Dictionary<string, HashSet<int * int>>()
    let roomLabels = Dictionary<string, string>()
    let roomTargets = Dictionary<string, int>()
    let parentChildLinks = ResizeArray<string * string>()

    let ensureRoom (id: string) (label: string) (target: int) =
        if not (roomCells.ContainsKey(id)) then
            roomOrder.Add(id)
            roomCells.[id] <- ResizeArray<int * int>()
            roomOwn.[id] <- HashSet<int * int>()
            roomLabels.[id] <- label
            roomTargets.[id] <- scaleArea target

    let addCell (id: string) (coord: int * int) =
        if allowed coord && occupied.Add(coord) then
            roomCells.[id].Add(coord)
            roomOwn.[id].Add(coord) |> ignore
            true
        else
            false

    let findOpenNeighbors (parentId: string) =
        let candidates = ResizeArray<int * int>()
        let seen = HashSet<int * int>()
        for px, py in roomCells.[parentId] do
            for dx, dy in offsets do
                let nb = (px + dx, py + dy)
                if allowed nb && not (occupied.Contains(nb)) && seen.Add(nb) then
                    candidates.Add(nb)
        candidates.ToArray()

    // Register all nodes & ensure root starts cleanly inside O=/I=/inherited footprint
    for group in data.Tree do
        for n in group do
            ensureRoom n.Id n.Label n.Area

    // Precompute pending child counts for child-space reservation during Wave 1
    let pendingChildren = Dictionary<string, int>()
    for group in data.Tree do
        match group with
        | parent :: children ->
            let cur = match pendingChildren.TryGetValue(parent.Id) with true, v -> v | _ -> 0
            pendingChildren.[parent.Id] <- cur + children.Length
        | [] -> ()

    let coreTarget (id: string) =
        let t = roomTargets.[id]
        let minCore = if (match pendingChildren.TryGetValue(id) with true, c when c > 0 -> true | _ -> false) then 3 else 2
        min t (max minCore (int (Math.Ceiling(float t * 0.45))))

    let buildReservedFor (activeId: string) =
        let res = HashSet<int * int>()
        for kv in pendingChildren do
            if kv.Value > 0 && kv.Key <> activeId && roomCells.ContainsKey(kv.Key) then
                for px, py in roomCells.[kv.Key] do
                    for dx, dy in offsets do
                        let nb = (px + dx, py + dy)
                        if allowed nb && not (occupied.Contains(nb)) then
                            res.Add(nb) |> ignore
        res

    let emptyReserved = HashSet<int * int>()

    // Wave 1: Place root + all children seeds and grow each room to a compact core (child-space reserved)
    match data.Tree |> List.tryPick (function p :: _ -> Some p | [] -> None) with
    | None -> ()
    | Some root ->
        addCell root.Id rootAnchor |> ignore
        growRoomCells offsets allowed occupied emptyReserved roomCells.[root.Id] roomOwn.[root.Id] (coreTarget root.Id)

    // Process branches in tree order (parent is already placed in the global ledger!)
    for group in data.Tree do
        match group with
        | [] | [ _ ] -> ()
        | parent :: children ->
            // Ensure parent exists & has at least 1 cell
            if roomCells.[parent.Id].Count = 0 then
                let ball, _ = buildHexBall flatTop 6
                ball |> Array.tryFind (fun c -> allowed c && not (occupied.Contains(c)))
                |> Option.iter (fun c -> addCell parent.Id c |> ignore)

            let childArr = children |> List.toArray
            for c in childArr do
                parentChildLinks.Add((parent.Id, c.Id))

            let pCoords = roomCells.[parent.Id].ToArray()
            let pcx = if pCoords.Length = 0 then 0.0 else pCoords |> Array.averageBy (fst >> float)
            let pcy = if pCoords.Length = 0 then 0.0 else pCoords |> Array.averageBy (snd >> float)

            // Collect angularly ordered open frontier cells directly touching the ACTUAL placed parent
            let openFrontier =
                findOpenNeighbors parent.Id
                |> Array.sortBy (fun (x, y) -> Math.Atan2(float y - pcy, float x - pcx))

            let usedSeed = HashSet<int * int>()
            if childArr.Length <= 3 && openFrontier.Length >= childArr.Length then
                // Use core-fixed QAOA superposition rank `variantIdx` to sample distinct alternatives
                let topAngles = selectTopQaoaSectorAngles flatTop childArr.Length (max 1 (variantIdx + 1))
                let _, prefAngles = topAngles.[variantIdx % topAngles.Length]
                for ci = 0 to childArr.Length - 1 do
                    let targetAngle = prefAngles.[ci]
                    let pick =
                        openFrontier
                        |> Array.filter (fun c -> not (usedSeed.Contains(c)))
                        |> Array.minBy (fun (x, y) ->
                            angleDiff (Math.Atan2(float y - pcy, float x - pcx)) targetAngle)
                    if addCell childArr.[ci].Id pick then
                        usedSeed.Add(pick) |> ignore
            else
                // Angular sector selection rotated by `variantIdx` (BaseSelector pattern)
                let m = openFrontier.Length
                for ci = 0 to childArr.Length - 1 do
                    let cId = childArr.[ci].Id
                    if m > 0 then
                        let rot = variantIdx % m
                        let startIdx = (rot + (ci * m) / childArr.Length) % m
                        let mutable placed = false
                        for off = 0 to m - 1 do
                            if not placed then
                                let cand = openFrontier.[(startIdx + off) % m]
                                if not (usedSeed.Contains(cand)) && addCell cId cand then
                                    usedSeed.Add(cand) |> ignore
                                    placed <- true

            // This parent's direct children have now been seeded — release its reservation!
            pendingChildren.[parent.Id] <- 0

            // Grow sibling children round-robin up to their compact CORE sizes, avoiding other parents' frontiers
            let maxCore = childArr |> Array.map (fun c -> coreTarget c.Id) |> Array.max
            for step = 1 to maxCore do
                for c in childArr do
                    let t = min step (coreTarget c.Id)
                    if roomCells.[c.Id].Count > 0 && roomCells.[c.Id].Count < t then
                        let res = buildReservedFor c.Id
                        growRoomCells offsets allowed occupied res roomCells.[c.Id] roomOwn.[c.Id] t

    // Wave 2: Balanced full fill across ALL rooms (lowest fill ratio first) up to full targets
    let mutable grewWave2 = true
    while grewWave2 do
        grewWave2 <- false
        let needy =
            roomOrder
            |> Seq.filter (fun id -> roomCells.[id].Count > 0 && roomCells.[id].Count < roomTargets.[id])
            |> Seq.sortBy (fun id -> float roomCells.[id].Count / float (max 1 roomTargets.[id]), id)
            |> Seq.toArray
        for id in needy do
            let before = roomCells.[id].Count
            growRoomCells offsets allowed occupied emptyReserved roomCells.[id] roomOwn.[id] (before + 1)
            if roomCells.[id].Count > before then
                grewWave2 <- true

    // --- Compactness Polish: Fill Enclosed Gaps + Eliminate 1-Neighbor Tails/Bridges ---
    // Preserves internal room connectivity and EVERY currently adjacent parent-child link.
    let allIdsPre = roomOrder.ToArray()
    let idToIdxPre = Dictionary<string, int>()
    for i = 0 to allIdsPre.Length - 1 do idToIdxPre.[allIdsPre.[i]] <- i
    let ownerPre = Dictionary<int * int, int>()
    for i = 0 to allIdsPre.Length - 1 do
        for c in roomCells.[allIdsPre.[i]] do
            ownerPre.[c] <- i

    let treeAdj = Array.init allIdsPre.Length (fun _ -> HashSet<int>())
    for pId, cId in parentChildLinks do
        let pi, ci = idToIdxPre.[pId], idToIdxPre.[cId]
        treeAdj.[pi].Add(ci) |> ignore
        treeAdj.[ci].Add(pi) |> ignore

    let isConnectedWithout (own: HashSet<int * int>) (skip: (int * int) option) =
        let targetCount = match skip with Some s when own.Contains(s) -> own.Count - 1 | _ -> own.Count
        if targetCount <= 1 then true
        else
            let startOpt = own |> Seq.tryFind (fun c -> match skip with Some s -> c <> s | None -> true)
            match startOpt with
            | None -> true
            | Some start ->
                let vis = HashSet<int * int>()
                let q = Queue<int * int>()
                vis.Add(start) |> ignore
                q.Enqueue(start)
                while q.Count > 0 do
                    let cx, cy = q.Dequeue()
                    for dx, dy in offsets do
                        let nb = (cx + dx, cy + dy)
                        if own.Contains(nb) && (match skip with Some s -> nb <> s | None -> true) && vis.Add(nb) then
                            q.Enqueue(nb)
                vis.Count = targetCount

    let setsTouch (a: HashSet<int * int>) (b: HashSet<int * int>) =
        let small, large = if a.Count <= b.Count then a, b else b, a
        let mutable found = false
        for cx, cy in small do
            if not found then
                for dx, dy in offsets do
                    if not found && large.Contains((cx + dx, cy + dy)) then
                        found <- true
        found

    // Pass A: Fill enclosed voids AND boundary pockets (treating O=/I= walls as boundary support)
    // Assigns each void to the adjacent room with the most shared edges (ties broken by lowest fill ratio).
    for _ = 1 to 6 do
        let toAdd = ResizeArray<(int * int) * int>()
        let checkedEmpty = HashSet<int * int>()
        for kv in ownerPre do
            let cx, cy = kv.Key
            for dx, dy in offsets do
                let nb = (cx + dx, cy + dy)
                if allowed nb && not (ownerPre.ContainsKey(nb)) && checkedEmpty.Add(nb) then
                    let nx, ny = nb
                    let nbrCounts = Dictionary<int, int>()
                    let mutable occCnt = 0
                    let mutable wallCnt = 0
                    for dx2, dy2 in offsets do
                        let adj = (nx + dx2, ny + dy2)
                        let mutable o = -1
                        if ownerPre.TryGetValue(adj, &o) then
                            occCnt <- occCnt + 1
                            let cur = match nbrCounts.TryGetValue(o) with true, v -> v | _ -> 0
                            nbrCounts.[o] <- cur + 1
                        elif not (allowed adj) then
                            wallCnt <- wallCnt + 1
                    if occCnt >= 3 || (occCnt >= 2 && occCnt + wallCnt >= 4) then
                        let bestRoom =
                            nbrCounts
                            |> Seq.maxBy (fun kv ->
                                let rId = allIdsPre.[kv.Key]
                                let ratio = float roomCells.[rId].Count / float (max 1 roomTargets.[rId])
                                kv.Value, -ratio, -kv.Key)
                            |> fun kv -> kv.Key
                        toAdd.Add((nb, bestRoom))
        for coord, rIdx in toAdd do
            if not (ownerPre.ContainsKey(coord)) then
                let rId = allIdsPre.[rIdx]
                ownerPre.[coord] <- rIdx
                occupied.Add(coord) |> ignore
                roomCells.[rId].Add(coord)
                roomOwn.[rId].Add(coord) |> ignore

    // Pass B: Eliminate protruding 1-neighbor tails AND thin 2-neighbor bridges/lobes
    // Area-guarded so larger rooms cannot cannibalize smaller rooms; preserves connectivity & parent-child links.
    let minAllowedCells (rIdx: int) =
        let t = roomTargets.[allIdsPre.[rIdx]]
        max 3 (int (ceil (float t * 0.75)))
    let maxAllowedCells (rIdx: int) =
        let t = roomTargets.[allIdsPre.[rIdx]]
        int (floor (float t * 1.25)) + 1

    let mutable movedAny = true
    let mutable passLeft = 24
    while movedAny && passLeft > 0 do
        movedAny <- false
        passLeft <- passLeft - 1
        for fromIdx = 0 to allIdsPre.Length - 1 do
            let fromId = allIdsPre.[fromIdx]
            let fromOwn = roomOwn.[fromId]
            let fromMin = minAllowedCells fromIdx
            let snap = roomCells.[fromId].ToArray()
            for coord in snap do
                if fromOwn.Count > fromMin then
                    let cx, cy = coord
                    let mutable ownNbrs = 0
                    let otherCounts = Dictionary<int, int>()
                    for dx, dy in offsets do
                        let mutable o = -1
                        if ownerPre.TryGetValue((cx + dx, cy + dy), &o) then
                            if o = fromIdx then ownNbrs <- ownNbrs + 1
                            else
                                let cur = match otherCounts.TryGetValue(o) with true, v -> v | _ -> 0
                                otherCounts.[o] <- cur + 1
                    if ownNbrs <= 2 && otherCounts.Count > 0 then
                        let fromRatio = float fromOwn.Count / float (max 1 roomTargets.[fromId])
                        let cands =
                            otherCounts
                            |> Seq.filter (fun kv ->
                                let toId = allIdsPre.[kv.Key]
                                let toRatio = float roomOwn.[toId].Count / float (max 1 roomTargets.[toId])
                                roomOwn.[toId].Count < maxAllowedCells kv.Key
                                && ((ownNbrs <= 1 && kv.Value >= 2)
                                    || (ownNbrs = 2 && kv.Value >= 3)
                                    || (ownNbrs <= 2 && kv.Value >= 2 && fromRatio > toRatio + 0.25 && roomOwn.[toId].Count < roomTargets.[toId])))
                            |> Seq.sortByDescending (fun kv ->
                                let toId = allIdsPre.[kv.Key]
                                let ratio = float roomOwn.[toId].Count / float (max 1 roomTargets.[toId])
                                kv.Value, -ratio, -kv.Key)
                            |> Seq.toArray
                        let mutable transferred = false
                        for bestKv in cands do
                            if not transferred && isConnectedWithout fromOwn (Some coord) then
                                let toIdx = bestKv.Key
                                let toId = allIdsPre.[toIdx]
                                let toOwn = roomOwn.[toId]
                                // Snapshot adjacent tree links touching fromIdx
                                let touching =
                                    treeAdj.[fromIdx]
                                    |> Seq.filter (fun other -> other <> toIdx && setsTouch fromOwn roomOwn.[allIdsPre.[other]])
                                    |> Seq.toArray
                                fromOwn.Remove(coord) |> ignore
                                toOwn.Add(coord) |> ignore
                                let linksOk =
                                    touching |> Array.forall (fun other -> setsTouch fromOwn roomOwn.[allIdsPre.[other]])
                                if linksOk then
                                    ownerPre.[coord] <- toIdx
                                    roomCells.[fromId].Remove(coord) |> ignore
                                    roomCells.[toId].Add(coord)
                                    movedAny <- true
                                    transferred <- true
                                else
                                    toOwn.Remove(coord) |> ignore
                                    fromOwn.Add(coord) |> ignore

    // Pass C: Area-preserving pairwise frontier swaps to eliminate narrow bridges/snakes & reduce internal perimeter.
    // Preserves exact room areas, internal connectivity, and every currently adjacent parent-child link.
    let countSameNbrs (coord: int * int) (rIdx: int) =
        let cx, cy = coord
        let mutable cnt = 0
        for dx, dy in offsets do
            let mutable o = -1
            if ownerPre.TryGetValue((cx + dx, cy + dy), &o) && o = rIdx then
                cnt <- cnt + 1
        cnt

    let mutable swappedAny = true
    let mutable swapPasses = 16
    while swappedAny && swapPasses > 0 do
        swappedAny <- false
        swapPasses <- swapPasses - 1
        for aIdx = 0 to allIdsPre.Length - 1 do
            let aId = allIdsPre.[aIdx]
            let aOwn = roomOwn.[aId]
            let aSnap = roomCells.[aId].ToArray()
            for ca in aSnap do
                if ownerPre.[ca] = aIdx then
                    let ax, ay = ca
                    let aOwnNbrs = countSameNbrs ca aIdx
                    // Find neighboring rooms touching ca
                    let adjRooms = HashSet<int>()
                    for dx, dy in offsets do
                        let mutable o = -1
                        if ownerPre.TryGetValue((ax + dx, ay + dy), &o) && o > aIdx then
                            adjRooms.Add(o) |> ignore
                    let mutable didSwap = false
                    for bIdx in adjRooms do
                        if not didSwap then
                            let bId = allIdsPre.[bIdx]
                            let bOwn = roomOwn.[bId]
                            let caToB = countSameNbrs ca bIdx
                            // Candidate frontier cells in B touching A
                            let mutable bestGain = 0
                            let mutable bestCb = None
                            for cb in roomCells.[bId] do
                                let cbToA = countSameNbrs cb aIdx
                                if cbToA > 0 then
                                    let bOwnNbrs = countSameNbrs cb bIdx
                                    // Direct adjacency between ca and cb adjusts each count by -1 when swapped
                                    let adjacentPair =
                                        let bx, by = cb
                                        let mutable adj = false
                                        for dx, dy in offsets do
                                            if ax + dx = bx && ay + dy = by then adj <- true
                                        adj
                                    let adjPenalty = if adjacentPair then 2 else 0
                                    let gain = (caToB + cbToA - adjPenalty) - (aOwnNbrs + bOwnNbrs)
                                    if gain > bestGain then
                                        bestGain <- gain
                                        bestCb <- Some cb
                            match bestCb with
                            | Some cb when bestGain > 0 ->
                                // Check parent-child links & connectivity atomically
                                let touchA =
                                    treeAdj.[aIdx]
                                    |> Seq.filter (fun other -> other <> bIdx && setsTouch aOwn roomOwn.[allIdsPre.[other]])
                                    |> Seq.toArray
                                let touchB =
                                    treeAdj.[bIdx]
                                    |> Seq.filter (fun other -> other <> aIdx && setsTouch bOwn roomOwn.[allIdsPre.[other]])
                                    |> Seq.toArray
                                aOwn.Remove(ca) |> ignore
                                bOwn.Remove(cb) |> ignore
                                aOwn.Add(cb) |> ignore
                                bOwn.Add(ca) |> ignore
                                let ok =
                                    isConnectedWithout aOwn None
                                    && isConnectedWithout bOwn None
                                    && (touchA |> Array.forall (fun other -> setsTouch aOwn roomOwn.[allIdsPre.[other]]))
                                    && (touchB |> Array.forall (fun other -> setsTouch bOwn roomOwn.[allIdsPre.[other]]))
                                if ok then
                                    ownerPre.[ca] <- bIdx
                                    ownerPre.[cb] <- aIdx
                                    roomCells.[aId].Remove(ca) |> ignore
                                    roomCells.[aId].Add(cb)
                                    roomCells.[bId].Remove(cb) |> ignore
                                    roomCells.[bId].Add(ca)
                                    swappedAny <- true
                                    didSwap <- true
                                else
                                    aOwn.Remove(cb) |> ignore
                                    bOwn.Remove(ca) |> ignore
                                    aOwn.Add(ca) |> ignore
                                    bOwn.Add(cb) |> ignore
                            | _ -> ()

    // --- Compute Quantitative Metrics (Compactness, Exposure, Parent Links, Space Syntax Step Depth) ---
    let allIds = roomOrder.ToArray()
    let idToIdx = Dictionary<string, int>()
    for i = 0 to allIds.Length - 1 do idToIdx.[allIds.[i]] <- i
    let nRooms = allIds.Length

    let cellOwner = Dictionary<int * int, int>()
    let mutable overlaps = 0
    for i = 0 to nRooms - 1 do
        for c in roomCells.[allIds.[i]] do
            if not (cellOwner.TryAdd(c, i)) then
                overlaps <- overlaps + 1

    let adj = Array.init nRooms (fun _ -> HashSet<int>())
    let perims = Array.zeroCreate<int> nRooms
    let exposed = Array.zeroCreate<bool> nRooms
    let mutable totalPerim = 0

    for i = 0 to nRooms - 1 do
        let own = roomOwn.[allIds.[i]]
        for cx, cy in own do
            for dx, dy in offsets do
                let nb = (cx + dx, cy + dy)
                if not (own.Contains(nb)) then
                    perims.[i] <- perims.[i] + 1
                let mutable otherIdx = -1
                if cellOwner.TryGetValue(nb, &otherIdx) then
                    if otherIdx <> i then
                        adj.[i].Add(otherIdx) |> ignore
                        adj.[otherIdx].Add(i) |> ignore
                else
                    exposed.[i] <- true
                    totalPerim <- totalPerim + 1

    // BFS Step Depth from root room (index 0)
    let stepDepths = Array.create nRooms -1
    if nRooms > 0 then
        let q = Queue<int>()
        stepDepths.[0] <- 0
        q.Enqueue(0)
        while q.Count > 0 do
            let u = q.Dequeue()
            for v in adj.[u] do
                if stepDepths.[v] = -1 then
                    stepDepths.[v] <- stepDepths.[u] + 1
                    q.Enqueue(v)

    let totalHexels = cellOwner.Count
    let totalTargetHexels = allIds |> Array.sumBy (fun id -> roomTargets.[id])
    let createdRooms = allIds |> Array.filter (fun id -> roomCells.[id].Count > 0) |> Array.length
    let exposedRooms = exposed |> Array.filter id |> Array.length
    let compactnessIndex =
        if totalPerim = 0 then 0.0
        else (4.0 * Math.PI * float totalHexels) / float (totalPerim * totalPerim)

    let linksMet =
        parentChildLinks
        |> Seq.filter (fun (pId, cId) ->
            let pi = idToIdx.[pId]
            let ci = idToIdx.[cId]
            adj.[pi].Contains(ci))
        |> Seq.length

    let reachableDepths = stepDepths |> Array.filter (fun d -> d >= 0) |> Array.map float
    let meanStepDepth = if reachableDepths.Length = 0 then 0.0 else Array.average reachableDepths
    let maxStepDepth = if reachableDepths.Length = 0 then 0 else int (Array.max reachableDepths)

    // Bounded non-backtracking HexelChain spine (mirroring src/HexelChain.qs)
    let chainStart =
        if allowed (0, 0) then (0, 0)
        else
            let ball, _ = buildHexBall flatTop 6
            ball |> Array.tryFind allowed |> Option.defaultValue (0, 0)
    let visitedChain = HashSet<int * int>()
    let chainCoords = ResizeArray<int * int>()
    let chainDirs = ResizeArray<int>()
    visitedChain.Add(chainStart) |> ignore
    chainCoords.Add(chainStart)
    let mutable prevDir = -1
    let mutable cur = chainStart
    let mutable stuckChain = false
    while chainCoords.Count < 5 && not stuckChain do
        let cx, cy = cur
        let mutable chosen = -1
        for d = 0 to offsets.Length - 1 do
            if chosen = -1 && (prevDir = -1 || d <> (prevDir + 3) % 6) then
                let dx, dy = offsets.[d]
                let next = (cx + dx, cy + dy)
                if allowed next && not (visitedChain.Contains(next)) then
                    chosen <- d
                    cur <- next
        if chosen >= 0 then
            chainDirs.Add(chosen)
            visitedChain.Add(cur) |> ignore
            chainCoords.Add(cur)
            prevDir <- chosen
        else
            stuckChain <- true

    let roomsOut =
        Array.init nRooms (fun i ->
            let id = allIds.[i]
            let cells = roomCells.[id].ToArray()
            {
                Id = id
                Label = roomLabels.[id]
                TargetCells = roomTargets.[id]
                CellCount = cells.Length
                PerimeterEdges = perims.[i]
                Exposed = exposed.[i]
                StepDepth = stepDepths.[i]
                Coords = cells |> Array.map (fun (x, y) -> [| x; y |])
            })

    let metricsOut = {
        TotalRooms = nRooms
        CreatedRooms = createdRooms
        AllRoomsCreated = (createdRooms = nRooms)
        TotalHexels = totalHexels
        TotalTargetHexels = totalTargetHexels
        TotalPerimeterEdges = totalPerim
        CompactnessIndex = Math.Round(compactnessIndex, 4)
        ExposedRooms = exposedRooms
        ExposedPct = Math.Round((if nRooms = 0 then 0.0 else float exposedRooms / float nRooms * 100.0), 2)
        ParentLinksMet = linksMet
        ParentLinksTotal = parentChildLinks.Count
        AllParentLinksMet = (linksMet = parentChildLinks.Count)
        MeanStepDepth = Math.Round(meanStepDepth, 3)
        MaxStepDepth = maxStepDepth
        Overlaps = overlaps
    }

    let out = {
        Marker = data.Marker
        Sequence = data.Attributes.Sequence
        Orientation = orient
        OuterVertices = outerPoly.Length
        IslandCount = islands.Length
        InheritedFootprint = inheritFootprint
        ScaleFactor = Math.Round(effectiveScale, 3)
        AnchorCoord = [| fst rootAnchor; snd rootAnchor |]
        Metrics = metricsOut
        Rooms = roomsOut
        HexelChainSpine = chainCoords.ToArray() |> Array.map (fun (x, y) -> [| x; y |])
        HexelChainDirs = chainDirs.ToArray()
    }
    out, HashSet<int * int>(occupied)

let private writeSvg (path: string) (outputs: LevelOutput[]) (levelPolys: ((int * int)[] * (int * int)[][])[]) =
    let palette = [| "#4F46E5"; "#0D9488"; "#D97706"; "#DC2626"; "#7C3AED"; "#059669"; "#2563EB"; "#DB2777"; "#65A30D"; "#EA580C"; "#0891B2"; "#9333EA" |]
    let scale = 18.0
    let pad = 40.0
    let sb = System.Text.StringBuilder()

    // Compute combined bounding box across all levels (side-by-side layout)
    let mutable curOffsetX = 0.0
    let mutable maxH = 200.0
    let panels = ResizeArray<string>()

    for li = 0 to outputs.Length - 1 do
        let lvl = outputs.[li]
        let outerPoly, islands = levelPolys.[li]
        let isFlat = lvl.Orientation.StartsWith("HR")
        let allPts =
            [| yield! lvl.Rooms |> Array.collect (fun r -> r.Coords |> Array.map (fun c -> c.[0], c.[1]))
               yield! outerPoly |]
        if allPts.Length > 0 then
            let minX = (allPts |> Array.map fst |> Array.min |> float) * scale - pad
            let maxX = (allPts |> Array.map fst |> Array.max |> float) * scale + pad
            let minY = (allPts |> Array.map snd |> Array.min |> float) * scale - pad
            let maxY = (allPts |> Array.map snd |> Array.max |> float) * scale + pad
            let w = max 240.0 (maxX - minX)
            let h = max 240.0 (maxY - minY + 32.0)
            if h > maxH then maxH <- h

            let tx x = curOffsetX + (float x * scale - minX)
            let ty y = 32.0 + (maxY - float y * scale)
            let txf x = curOffsetX + (x * scale - minX)
            let tyf y = 32.0 + (maxY - y * scale)
            let psb = System.Text.StringBuilder()
            let orientTag = if isFlat then "HR" else "VR"
            psb.AppendLine($"""<text x="{curOffsetX + 12.0:F1}" y="20" font-family="sans-serif" font-size="13" font-weight="bold" fill="#1E293B">{lvl.Marker} ({orientTag}) — {lvl.Metrics.CreatedRooms}/{lvl.Metrics.TotalRooms} rooms, {lvl.Metrics.TotalHexels} hexels, CI={lvl.Metrics.CompactnessIndex:F4}, links={lvl.Metrics.ParentLinksMet}/{lvl.Metrics.ParentLinksTotal}</text>""") |> ignore

            // Outer boundary polygon (O=)
            if outerPoly.Length >= 3 then
                let pts = outerPoly |> Array.map (fun (x, y) -> $"{tx x:F1},{ty y:F1}") |> String.concat " "
                psb.AppendLine($"""<polygon points="{pts}" fill="#F8FAFC" stroke="#334155" stroke-width="1.5" stroke-dasharray="5,3"/>""") |> ignore

            // Island obstacle polygons (I=)
            for isl in islands do
                if isl.Length >= 3 then
                    let pts = isl |> Array.map (fun (x, y) -> $"{tx x:F1},{ty y:F1}") |> String.concat " "
                    psb.AppendLine($"""<polygon points="{pts}" fill="#CBD5E1" stroke="#475569" stroke-width="1.2"/>""") |> ignore

            // Draw exact tessellating integer-lattice Hygrid hexagons (zero gap / zero overlap):
            //   VR (pointy-top): (0,±1.5), (±1,±0.5)  — matches offsets (2,0), (±1,±2)
            //   HR (flat-top):   (±1.5,0), (±0.5,±1)  — matches offsets (0,2), (±2,±1)
            let hexOffsets =
                if isFlat then
                    [| (1.5, 0.0); (0.5, 1.0); (-0.5, 1.0); (-1.5, 0.0); (-0.5, -1.0); (0.5, -1.0) |]
                else
                    [| (0.0, 1.5); (1.0, 0.5); (1.0, -0.5); (0.0, -1.5); (-1.0, -0.5); (-1.0, 0.5) |]
            for ri = 0 to lvl.Rooms.Length - 1 do
                let room = lvl.Rooms.[ri]
                let color = palette.[ri % palette.Length]
                for c in room.Coords do
                    let hexPts =
                        hexOffsets
                        |> Array.map (fun (dx, dy) -> $"{txf (float c.[0] + dx):F1},{tyf (float c.[1] + dy):F1}")
                        |> String.concat " "
                    psb.AppendLine($"""<polygon points="{hexPts}" fill="{color}" fill-opacity="0.88" stroke="#FFFFFF" stroke-width="1.0"/>""") |> ignore
                if room.Coords.Length > 0 then
                    let lx = room.Coords |> Array.averageBy (fun c -> tx c.[0])
                    let ly = room.Coords |> Array.averageBy (fun c -> ty c.[1])
                    psb.AppendLine($"""<text x="{lx:F1}" y="{ly + 4.0:F1}" text-anchor="middle" font-family="sans-serif" font-size="9" font-weight="bold" fill="#FFFFFF">{room.Label}</text>""") |> ignore

            // Draw HexelChain spine overlay
            if lvl.HexelChainSpine.Length >= 2 then
                let sPts = lvl.HexelChainSpine |> Array.map (fun c -> $"{tx c.[0]:F1},{ty c.[1]:F1}") |> String.concat " "
                psb.AppendLine($"""<polyline points="{sPts}" fill="none" stroke="#FACC15" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"/>""") |> ignore
                for c in lvl.HexelChainSpine do
                    psb.AppendLine($"""<circle cx="{tx c.[0]:F1}" cy="{ty c.[1]:F1}" r="3.0" fill="#1E293B" stroke="#FACC15" stroke-width="1.2"/>""") |> ignore

            panels.Add(psb.ToString())
            curOffsetX <- curOffsetX + w + 24.0

    let totalW = max 300.0 curOffsetX
    sb.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" width="{totalW:F0}" height="{maxH:F0}" viewBox="0 0 {totalW:F0} {maxH:F0}" style="background:#FFFFFF">""") |> ignore
    for p in panels do sb.Append(p) |> ignore
    sb.AppendLine("</svg>") |> ignore
    System.IO.File.WriteAllText(path, sb.ToString())

[<EntryPoint>]
let main argv =
    let mutable patchIn : string option = None
    let mutable patchOut : string option = None
    let mutable pi = 0
    while pi < argv.Length do
        if argv.[pi] = "--patch-in" && pi + 1 < argv.Length then
            patchIn <- Some argv.[pi + 1]
            pi <- pi + 2
        elif argv.[pi] = "--patch-out" && pi + 1 < argv.Length then
            patchOut <- Some argv.[pi + 1]
            pi <- pi + 2
        else
            pi <- pi + 1
    match patchIn, patchOut with
    | Some inFile, Some outFile -> Hyquan.Cli.PatchHandoff.runFiles inFile outFile
    | Some inFile, None -> Hyquan.Cli.PatchHandoff.runFiles inFile (inFile.Replace(".json", ".response.json"))
    | _ ->
    let defaultSpec = "L0(Q=VRCCEE/L=0/W=30/H=30/O=-16,-16,16,-16,16,16,-16,16/I=1,-1,3,-1,3,1,1,1)(1/12/Foyer)(1.1/12/Living)(1.1.1/14/Dining)(1.1.1.1/12/Kitchen)(1.1.1.2/10/Bed-1)(1.1.1.3/10/Bed-2)(1.2/10/Study)"
    let emitJson = argv |> Array.exists (fun a -> a = "--json")
    let mutable svgPath : string option = None
    let mutable svgDir : string option = None
    let mutable topN = 1
    let filtered = ResizeArray<string>()
    let mutable i = 0
    while i < argv.Length do
        if argv.[i] = "--json" then
            i <- i + 1
        elif argv.[i] = "--svg" && i + 1 < argv.Length then
            svgPath <- Some argv.[i + 1]
            i <- i + 2
        elif argv.[i] = "--svg-dir" && i + 1 < argv.Length then
            svgDir <- Some argv.[i + 1]
            i <- i + 2
        elif argv.[i] = "--top" && i + 1 < argv.Length then
            match Int32.TryParse(argv.[i + 1]) with
            | true, n when n >= 1 -> topN <- n
            | _ -> ()
            i <- i + 2
        else
            filtered.Add(argv.[i])
            i <- i + 1
    let args = filtered.ToArray()
    let spec = if args.Length > 0 then String.concat " " args else defaultSpec

    let levels = HyweSyntax.processFullString spec
    if List.isEmpty levels then
        eprintfn "No levels found in input specification."
        1
    else
        let runVariant vIdx =
            let mutable prevFp : HashSet<int * int> option = None
            let outList = ResizeArray<LevelOutput>()
            let polyList = ResizeArray<(int * int)[] * (int * int)[][]>()
            for blk in levels do
                let data = match blk with HyweSyntax.Level d | HyweSyntax.Nest d -> d
                polyList.Add((HyweSyntax.parsePolygon data.Attributes.OuterBoundary, HyweSyntax.parseIslands data.Attributes.Islands))
                let out, fp = solveLevelRecursive prevFp vIdx blk
                outList.Add(out)
                prevFp <- Some fp
            outList.ToArray(), polyList.ToArray()

        if topN > 1 then
            let variants =
                [| for v = 0 to topN - 1 do
                    let useHr = (v % 2 = 1)
                    let rotIdx = v / 2
                    let mutable prevFp : HashSet<int * int> option = None
                    let outList = ResizeArray<LevelOutput>()
                    for blk in levels do
                        let data = match blk with HyweSyntax.Level d | HyweSyntax.Nest d -> d
                        let nextData = { data with Attributes = { data.Attributes with Sequence = if useHr then "HR" else "VR" } }
                        let nextBlk = match blk with HyweSyntax.Level _ -> HyweSyntax.Level nextData | HyweSyntax.Nest _ -> HyweSyntax.Nest nextData
                        let out, fp = solveLevelRecursive prevFp rotIdx nextBlk
                        outList.Add(out)
                        prevFp <- Some fp
                    let outs = outList.ToArray()
                    let score =
                        outs
                        |> Array.sumBy (fun o ->
                            let m = o.Metrics
                            float m.ParentLinksMet * 100.0 + float m.CreatedRooms * 50.0 + m.CompactnessIndex * 100.0 + m.ExposedPct * 0.5)
                    yield v, useHr, score, outs |]
                |> Array.sortByDescending (fun (_, _, s, _) -> s)
            if emitJson then
                let opts = JsonSerializerOptions(WriteIndented = true)
                let payload = variants |> Array.map (fun (v, useHr, s, outs) -> {| Variant = v + 1; Orientation = (if useHr then "HR" else "VR"); RankScore = Math.Round(s, 3); Levels = outs |})
                printfn "%s" (JsonSerializer.Serialize(payload, opts))
            else
                printfn "Hyquan.Cli — Top %d Quantum Superposition Variants (Both VR + HR, ranked together)" topN
                printfn "Input: %s" spec
                printfn ""
                printfn "%-4s | %-3s | %-6s | %-7s | %-7s | %-6s | %-6s | %-7s | %s"
                    "Var" "Ori" "Rooms" "Hexels" "Links" "CI" "Exp%" "Depth" "Overlaps"
                printfn "%s" (String.replicate 80 "-")
                for v, useHr, _, outs in variants do
                    let m = outs.[0].Metrics
                    let ori = if useHr then "HR" else "VR"
                    printfn "#%-3d | %-3s | %2d/%-2d  | %3d/%-3d | %2d/%-2d   | %.4f | %5.1f%% | %.2f/%-2d | %d"
                        (v + 1) ori m.CreatedRooms m.TotalRooms m.TotalHexels m.TotalTargetHexels
                        m.ParentLinksMet m.ParentLinksTotal m.CompactnessIndex m.ExposedPct m.MeanStepDepth m.MaxStepDepth m.Overlaps
                let runVariantOri (vIdx: int) (useHr: bool) =
                    let rotIdx = vIdx / 2
                    let mutable prevFp : HashSet<int * int> option = None
                    let outList = ResizeArray<LevelOutput>()
                    let polyList = ResizeArray<(int * int)[] * (int * int)[][]>()
                    for blk in levels do
                        let data = match blk with HyweSyntax.Level d | HyweSyntax.Nest d -> d
                        let nextData = { data with Attributes = { data.Attributes with Sequence = if useHr then "HR" else "VR" } }
                        let nextBlk = match blk with HyweSyntax.Level _ -> HyweSyntax.Level nextData | HyweSyntax.Nest _ -> HyweSyntax.Nest nextData
                        polyList.Add((HyweSyntax.parsePolygon nextData.Attributes.OuterBoundary, HyweSyntax.parseIslands nextData.Attributes.Islands))
                        let out, fp = solveLevelRecursive prevFp rotIdx nextBlk
                        outList.Add(out)
                        prevFp <- Some fp
                    outList.ToArray(), polyList.ToArray()
                // Write SVG for the top-ranked variant if requested
                svgPath |> Option.iter (fun p ->
                    let bestV, bestHr, _, _ = variants.[0]
                    let bestOuts, bestPolys = runVariantOri bestV bestHr
                    writeSvg p bestOuts bestPolys
                    printfn "SVG (best variant #%d %s) written: %s" (bestV + 1) (if bestHr then "HR" else "VR") p)
                // Write SVGs + index.html gallery for ALL variants if --svg-dir is requested
                svgDir |> Option.iter (fun dir ->
                    System.IO.Directory.CreateDirectory(dir) |> ignore
                    let html = System.Text.StringBuilder()
                    html.AppendLine("<!doctype html><html><head><meta charset='utf-8'><title>Hyquan Variants Gallery</title>") |> ignore
                    html.AppendLine("<style>body{font-family:sans-serif;background:#f1f5f9;margin:20px;color:#0f172a}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(380px,1fr));gap:16px}.card{background:#fff;border-radius:8px;padding:12px;box-shadow:0 1px 3px rgba(0,0,0,.1)}.card img{width:100%;height:auto;border:1px solid #e2e8f0;border-radius:4px}.meta{font-size:12px;color:#475569;margin-top:6px}</style></head><body>") |> ignore
                    html.AppendLine($"<h1>Hyquan.Cli — {variants.Length} Generated Variants (VR + HR)</h1><div class='grid'>") |> ignore
                    variants
                    |> Array.iteri (fun rank (v, useHr, _, _) ->
                        let vOuts, vPolys = runVariantOri v useHr
                        let ori = if useHr then "HR" else "VR"
                        let fname = sprintf "rank_%02d_%s_var_%02d.svg" (rank + 1) ori (v + 1)
                        let fpath = System.IO.Path.Combine(dir, fname)
                        writeSvg fpath vOuts vPolys
                        let m = vOuts.[0].Metrics
                        html.AppendLine($"<div class='card'><strong>Rank #{rank + 1} ({ori} &bull; Variant #{v + 1})</strong><img src='{fname}' alt='{fname}'/><div class='meta'>Rooms: {m.CreatedRooms}/{m.TotalRooms} | Hexels: {m.TotalHexels}/{m.TotalTargetHexels} | Links: {m.ParentLinksMet}/{m.ParentLinksTotal} | CI: {m.CompactnessIndex:F4} | Exp: {m.ExposedPct:F1}%% | Depth: {m.MeanStepDepth:F2}/{m.MaxStepDepth} | Overlaps: {m.Overlaps}</div></div>") |> ignore)
                    html.AppendLine("</div></body></html>") |> ignore
                    let indexPath = System.IO.Path.Combine(dir, "index.html")
                    System.IO.File.WriteAllText(indexPath, html.ToString())
                    printfn "Wrote %d SVGs + gallery: %s" variants.Length indexPath)
            0
        else
            let outputs, polys = runVariant 0
            svgPath |> Option.iter (fun p -> writeSvg p outputs polys)
            if emitJson then
                let opts = JsonSerializerOptions(WriteIndented = true)
                printfn "%s" (JsonSerializer.Serialize(outputs, opts))
            else
                printfn "Hyquan.Cli — Recursive Global-Ledger Hygrid Generator"
                printfn "Input: %s" spec
                svgPath |> Option.iter (fun p -> printfn "SVG written: %s" p)
                printfn ""
                for lvl in outputs do
                    let m = lvl.Metrics
                    printfn "=== %s | %s (%s) | O=%dv I=%d | inherit=%b | scale=%.3f | anchor=(%d,%d) ==="
                        lvl.Marker lvl.Sequence lvl.Orientation lvl.OuterVertices lvl.IslandCount
                        lvl.InheritedFootprint lvl.ScaleFactor lvl.AnchorCoord.[0] lvl.AnchorCoord.[1]
                    printfn "Metrics: created=%d/%d hexels=%d/%d perim=%d CI=%.4f exposed=%d/%d (%.1f%%) parentLinks=%d/%d stepDepth(mean=%.2f max=%d) overlaps=%d"
                        m.CreatedRooms m.TotalRooms m.TotalHexels m.TotalTargetHexels m.TotalPerimeterEdges
                        m.CompactnessIndex m.ExposedRooms m.TotalRooms m.ExposedPct
                        m.ParentLinksMet m.ParentLinksTotal m.MeanStepDepth m.MaxStepDepth m.Overlaps
                    for r in lvl.Rooms do
                        let coordStr = r.Coords |> Array.map (fun c -> $"({c.[0]},{c.[1]})") |> String.concat " "
                        printfn "  [%-10s] %-10s %2d/%2d perim=%2d exp=%-5b depth=%2d coords: %s"
                            r.Id r.Label r.CellCount r.TargetCells r.PerimeterEdges r.Exposed r.StepDepth coordStr
                    let spineStr = lvl.HexelChainSpine |> Array.map (fun c -> $"({c.[0]},{c.[1]})") |> String.concat " -> "
                    let dirStr = lvl.HexelChainDirs |> Array.map string |> String.concat ","
                    printfn "  HexelChain spine (dirs=[%s]): %s" dirStr spineStr
                    printfn ""
            0
