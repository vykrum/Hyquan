namespace Hyquan.Cli

open System
open System.Collections.Generic
open System.IO
open System.Text.Json
open System.Text.Json.Serialization

module PatchHandoff =

    type RoomSpec = {
        id: int
        label: string
        targetCells: int
    }

    type PatchCell = {
        x: int
        y: int
        roomId: int
        frozen: bool
    }

    type BorderCell = {
        x: int
        y: int
        roomId: int
    }

    type PatchRequest = {
        schemaVersion: string
        patchId: string
        orientation: string
        level: int
        rooms: RoomSpec[]
        requiredLinks: int[][]
        cells: PatchCell[]
        frozenBorder: BorderCell[]
    }

    type PatchMetrics = {
        internalBoundaryEdges: int
        tailCells: int
        linksMet: int
        linksTotal: int
        allConnected: bool
    }

    type PatchResponse = {
        schemaVersion: string
        patchId: string
        engine: string
        orientation: string
        accepted: bool
        reason: string
        metricsBefore: PatchMetrics
        metricsAfter: PatchMetrics
        cells: PatchCell[]
    }

    let private offsetsFor (orientation: string) =
        if not (String.IsNullOrWhiteSpace(orientation)) && orientation.Trim().ToUpperInvariant().StartsWith("H") then
            [| (0, 2); (-2, 1); (-2, -1); (0, -2); (2, -1); (2, 1) |] // HRCCNN
        else
            [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |] // VRCCEE

    let private evaluate (offsets: (int * int)[]) (req: PatchRequest) (assigns: int[]) : PatchMetrics =
        let owner = Dictionary<int * int, int>()
        let roomSets = Dictionary<int, HashSet<int * int>>()
        for r in req.rooms do
            roomSets.[r.id] <- HashSet<int * int>()
        for i = 0 to req.cells.Length - 1 do
            let c = req.cells.[i]
            let rid = assigns.[i]
            owner.[(c.x, c.y)] <- rid
            if not (roomSets.ContainsKey(rid)) then roomSets.[rid] <- HashSet<int * int>()
            roomSets.[rid].Add((c.x, c.y)) |> ignore
        if not (isNull req.frozenBorder) then
            for b in req.frozenBorder do
                owner.[(b.x, b.y)] <- b.roomId
                if not (roomSets.ContainsKey(b.roomId)) then roomSets.[b.roomId] <- HashSet<int * int>()
                roomSets.[b.roomId].Add((b.x, b.y)) |> ignore

        // Internal boundary edges between different rooms across the patch + border
        let mutable boundary = 0
        for kv in owner do
            let (cx, cy), rid = kv.Key, kv.Value
            for dx, dy in offsets do
                let nb = (cx + dx, cy + dy)
                let mutable nRid = -1
                if owner.TryGetValue(nb, &nRid) && nRid > rid then
                    boundary <- boundary + 1

        // Protruding 1-neighbor tails (same-room degree <= 1 for rooms with >= 3 cells)
        let mutable tails = 0
        for i = 0 to req.cells.Length - 1 do
            let c = req.cells.[i]
            let rid = assigns.[i]
            let rSet = roomSets.[rid]
            if rSet.Count >= 3 then
                let mutable sameDeg = 0
                for dx, dy in offsets do
                    let mutable nRid = -1
                    if owner.TryGetValue((c.x + dx, c.y + dy), &nRid) && nRid = rid then
                        sameDeg <- sameDeg + 1
                if sameDeg <= 1 then tails <- tails + 1

        // Required parent-child / neighbor links
        let links = if isNull req.requiredLinks then [||] else req.requiredLinks
        let mutable linksMet = 0
        for pair in links do
            if pair.Length >= 2 then
                let a, b = pair.[0], pair.[1]
                let mutable hit = false
                if roomSets.ContainsKey(a) && roomSets.ContainsKey(b) then
                    for cx, cy in roomSets.[a] do
                        if not hit then
                            for dx, dy in offsets do
                                if not hit && roomSets.[b].Contains((cx + dx, cy + dy)) then
                                    hit <- true
                if hit then linksMet <- linksMet + 1

        // Internal connectivity per room (including frozen border cells)
        let mutable allConn = true
        for r in req.rooms do
            let rSet = roomSets.[r.id]
            if rSet.Count > 1 then
                let start = Seq.head rSet
                let vis = HashSet<int * int>()
                let q = Queue<int * int>()
                vis.Add(start) |> ignore
                q.Enqueue(start)
                while q.Count > 0 do
                    let cx, cy = q.Dequeue()
                    for dx, dy in offsets do
                        let nb = (cx + dx, cy + dy)
                        if rSet.Contains(nb) && vis.Add(nb) then
                            q.Enqueue(nb)
                if vis.Count <> rSet.Count then
                    allConn <- false

        { internalBoundaryEdges = boundary
          tailCells = tails
          linksMet = linksMet
          linksTotal = links.Length
          allConnected = allConn }

    let optimizePatch (req: PatchRequest) : PatchResponse =
        let offsets = offsetsFor req.orientation
        let initial = req.cells |> Array.map (fun c -> c.roomId)
        let before = evaluate offsets req initial
        let best = Array.copy initial
        let mutable bestMetrics = before

        let mutable improved = true
        let mutable pass = 0
        while improved && pass < 24 do
            improved <- false
            pass <- pass + 1
            for i = 0 to req.cells.Length - 1 do
                if not req.cells.[i].frozen then
                    for j = i + 1 to req.cells.Length - 1 do
                        if not req.cells.[j].frozen && best.[i] <> best.[j] then
                            // Area-preserving pairwise swap between active cells i and j
                            let tmp = best.[i]
                            best.[i] <- best.[j]
                            best.[j] <- tmp
                            let m = evaluate offsets req best
                            let valid = m.allConnected && m.linksMet >= before.linksMet
                            let better =
                                m.internalBoundaryEdges < bestMetrics.internalBoundaryEdges
                                || (m.internalBoundaryEdges = bestMetrics.internalBoundaryEdges && m.tailCells < bestMetrics.tailCells)
                            if valid && better then
                                bestMetrics <- m
                                improved <- true
                            else
                                // Rollback
                                best.[j] <- best.[i]
                                best.[i] <- tmp

        let accepted =
            bestMetrics.allConnected
            && bestMetrics.linksMet >= before.linksMet
            && (bestMetrics.internalBoundaryEdges < before.internalBoundaryEdges
                || (bestMetrics.internalBoundaryEdges = before.internalBoundaryEdges && bestMetrics.tailCells < before.tailCells))

        let finalCells =
            if accepted then
                Array.init req.cells.Length (fun i -> { req.cells.[i] with roomId = best.[i] })
            else
                req.cells

        let finalMetrics = if accepted then bestMetrics else before
        let reason =
            if accepted then
                $"Accepted: internal boundary edges {before.internalBoundaryEdges} -> {finalMetrics.internalBoundaryEdges}, tails {before.tailCells} -> {finalMetrics.tailCells} (exact areas, connectivity, and {finalMetrics.linksMet}/{finalMetrics.linksTotal} links preserved)."
            else
                "Rejected: no feasible area-preserving swap improved boundary edges or tail count while preserving connectivity and required links."

        { schemaVersion = "1.0"
          patchId = req.patchId
          engine = "Hyquan.Cli PatchHandoff (exact-area frontier swap / QAOA mirror)"
          orientation = req.orientation
          accepted = accepted
          reason = reason
          metricsBefore = before
          metricsAfter = finalMetrics
          cells = finalCells }

    let runFiles (inPath: string) (outPath: string) : int =
        let opts = JsonSerializerOptions(PropertyNameCaseInsensitive = true, WriteIndented = true)
        let req = JsonSerializer.Deserialize<PatchRequest>(File.ReadAllText(inPath), opts)
        let resp = optimizePatch req
        let outDir = Path.GetDirectoryName(outPath)
        if not (String.IsNullOrEmpty(outDir)) then
            Directory.CreateDirectory(outDir) |> ignore
        File.WriteAllText(outPath, JsonSerializer.Serialize(resp, opts))
        printfn "PatchHandoff [%s]: accepted=%b" resp.patchId resp.accepted
        printfn "  Before: boundary=%d tails=%d links=%d/%d connected=%b"
            resp.metricsBefore.internalBoundaryEdges resp.metricsBefore.tailCells resp.metricsBefore.linksMet resp.metricsBefore.linksTotal resp.metricsBefore.allConnected
        printfn "  After:  boundary=%d tails=%d links=%d/%d connected=%b"
            resp.metricsAfter.internalBoundaryEdges resp.metricsAfter.tailCells resp.metricsAfter.linksMet resp.metricsAfter.linksTotal resp.metricsAfter.allConnected
        printfn "  Reason: %s" resp.reason
        printfn "  Wrote:  %s" outPath
        0
