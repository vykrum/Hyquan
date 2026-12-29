namespace Hyquan.Host

open System
open System.Globalization
open System.Text.RegularExpressions

/// Standalone Hywe syntax parser borrowed from Hywe.Core.Lexel (zero Hywe.Core dependency).
/// Compiles exact Hywe strings like "L0(Q=VRCCEE/...)(1/24/Core)(1.1/25/C0)..." directly
/// into typed BranchProblem records matching src/BranchSpec.qs 1-to-1.
module HyweSyntax =

    type LexelAttributes = {
        Sequence: string
        Level: int
        Base: string
        Scale: float
        Entry: string
        OuterBoundary: string
        Islands: string
        Thickness: float
        Width: float option
        Height: float option
        AutoCourts: bool
    }

    type LexelNode = {
        Id: string
        Area: int
        Label: string
        Extrusion: float option
        Base: string option
    }

    type LexelBlockData = {
        Marker: string
        Attributes: LexelAttributes
        Tree: LexelNode list list
    }

    type LexelBlock =
        | Level of LexelBlockData
        | Nest of LexelBlockData

    /// Mirrors Hyquan.Quantum.BranchProblem in src/BranchSpec.qs 1-to-1.
    type BranchProblemRecord = {
        Marker: string
        ParentId: string
        ParentLabel: string
        FlatTop: bool
        BoundarySize: int
        ChildCount: int
        TargetCells: int[]
        ChildIds: string[]
        ChildLabels: string[]
        RequiredSiblingEdges: (int * int)[]
        MinGap: int
        MaxAdjDist: int
    }

    let private (|Int|_|) (s: string) =
        match Int32.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture) with
        | true, v -> Some v
        | _ -> None

    let private (|Float|_|) (s: string) =
        match Double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) with
        | true, v -> Some v
        | _ -> None

    let isFlatTopSequence (sqn: string) : bool =
        sqn.Trim().StartsWith("HR", StringComparison.OrdinalIgnoreCase)

    /// Parses a comma-separated polygon string "x0,y0,x1,y1,..." into integer (x, y) vertices.
    let parsePolygon (raw: string) : (int * int)[] =
        if String.IsNullOrWhiteSpace(raw) then
            [||]
        else
            let nums =
                raw.Split(',', StringSplitOptions.RemoveEmptyEntries)
                |> Array.choose (fun t ->
                    match Double.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) with
                    | true, v -> Some (int (Math.Round(v)))
                    | _ -> None)
            [| for i = 0 to (nums.Length / 2) - 1 do
                yield (nums.[i * 2], nums.[i * 2 + 1]) |]

    /// Parses semicolon-delimited island polygons "x0,y0,...;x0,y0,..." into an array of polygons.
    let parseIslands (raw: string) : (int * int)[][] =
        if String.IsNullOrWhiteSpace(raw) then
            [||]
        else
            raw.Split(';', StringSplitOptions.RemoveEmptyEntries)
            |> Array.map parsePolygon
            |> Array.filter (fun p -> p.Length >= 3)

    let parseAttributes (block: string) : LexelAttributes =
        let attrs =
            block.Trim('(', ')').Split('/', StringSplitOptions.RemoveEmptyEntries)
            |> Array.choose (fun t ->
                match t.Split('=', 2) with
                | [| k; v |] -> Some (k.Trim(), v.Trim())
                | _ -> None)
            |> Map.ofArray

        let getVal k f d = attrs |> Map.tryFind k |> Option.bind f |> Option.defaultValue d

        {
            Sequence = attrs |> Map.tryFind "Q" |> Option.defaultValue "VRCCNE"
            Level = getVal "L" (|Int|_|) 0
            Base = attrs |> Map.tryFind "B" |> Option.defaultValue "0"
            Scale = getVal "X" (|Float|_|) 1.0
            Entry = attrs |> Map.tryFind "E" |> Option.defaultValue "0"
            OuterBoundary = attrs |> Map.tryFind "O" |> Option.defaultValue ""
            Islands = attrs |> Map.tryFind "I" |> Option.defaultValue ""
            Thickness = getVal "T" (|Float|_|) 3.0
            Width = attrs |> Map.tryFind "W" |> Option.bind (|Float|_|)
            Height = attrs |> Map.tryFind "H" |> Option.bind (|Float|_|)
            AutoCourts =
                match attrs |> Map.tryFind "C" with
                | Some "1" | Some "true" -> true
                | _ -> false
        }

    let parseNodes (markerPrefix: string) (blocks: string list) : LexelNode list list =
        let nodes =
            blocks
            |> List.choose (fun b ->
                let bits = b.Trim('(', ')').Split('/')
                match bits.Length with
                | 3 ->
                    match bits.[1] with
                    | Int area -> Some { Id = $"{markerPrefix}.{bits.[0].Trim()}"; Area = area; Label = bits.[2].Trim(); Extrusion = None; Base = None }
                    | _ -> None
                | 4 ->
                    match bits.[1], bits.[3] with
                    | Int area, Float extr -> Some { Id = $"{markerPrefix}.{bits.[0].Trim()}"; Area = area; Label = bits.[2].Trim(); Extrusion = Some extr; Base = None }
                    | Int area, s when s.StartsWith "B=" -> Some { Id = $"{markerPrefix}.{bits.[0].Trim()}"; Area = area; Label = bits.[2].Trim(); Extrusion = None; Base = Some (s.Substring(2)) }
                    | _ -> None
                | 5 ->
                    match bits.[1], bits.[3], bits.[4] with
                    | Int area, Float extr, s when s.StartsWith "B=" ->
                        Some { Id = $"{markerPrefix}.{bits.[0].Trim()}"; Area = area; Label = bits.[2].Trim(); Extrusion = Some extr; Base = Some (s.Substring(2)) }
                    | _ -> None
                | _ -> None)

        let isChild (p: string) (c: string) =
            c.StartsWith(p + ".") && not (c.Substring(p.Length + 1).Contains("."))

        nodes
        |> List.choose (fun n ->
            let children = nodes |> List.filter (fun c -> isChild n.Id c.Id)
            let origId = n.Id.Substring(markerPrefix.Length + 1)
            match children, origId = "1", origId.Contains(".") with
            | [], true, false -> Some (n :: children)
            | [], _, _ -> None
            | _ -> Some (n :: children))
        |> List.sortBy (fun g -> g.[0].Id)

    let processXyxel (markerPrefix: string) (input: string) =
        Regex.Matches(input.Trim(), @"\(([^)]*)\)")
        |> Seq.cast<Match>
        |> Seq.map (fun m -> m.Value)
        |> Seq.toList
        |> function
            | [] -> None
            | attrBlock :: nodeBlocks ->
                Some {|
                    Attributes = parseAttributes attrBlock
                    Tree = parseNodes markerPrefix nodeBlocks
                |}

    let processFullString (input: string) : LexelBlock list =
        Regex.Matches(input.Trim(), @"([^()]*?)((?:\([^)]*\))+(?=(?:[^()]*\(|$)))")
        |> Seq.cast<Match>
        |> Seq.choose (fun m ->
            let markerRaw = m.Groups.[1].Value.Trim()
            let marker = if String.IsNullOrEmpty(markerRaw) then "L0" else markerRaw
            let content = m.Groups.[2].Value.Trim()
            processXyxel marker content
            |> Option.map (fun parsed ->
                let data = { Marker = marker; Attributes = parsed.Attributes; Tree = parsed.Tree }
                if marker.StartsWith("N", StringComparison.OrdinalIgnoreCase) then Nest data else Level data))
        |> Seq.toList

    /// Estimates outer boundary ring size M for a compact hex cluster of `area` cells.
    /// Exact formula for a filled hex ball of radius r is 3r(r+1)+1 with outer ring 6r.
    let estimateBoundarySize (parentArea: int) (childCount: int) : int =
        let area = max 1 parentArea
        let approx = max 6 (int (Math.Ceiling(sqrt (float area) * 3.0)))
        max approx (childCount * 2)

    let ceilLog2 (n: int) : int =
        if n <= 1 then 1
        else
            let mutable bits = 0
            let mutable v = n - 1
            while v > 0 do
                bits <- bits + 1
                v <- v >>> 1
            bits

    let branchSearchQubits (p: BranchProblemRecord) : int =
        p.ChildCount * ceilLog2 p.BoundarySize

    /// Compiles an exact Hywe specification string into typed BranchProblemRecord entries
    /// ready to feed directly into Hyquan.Quantum.SolveBranchGrover.
    let compileToBranchProblems (hyweSpec: string) : BranchProblemRecord list =
        processFullString hyweSpec
        |> List.collect (fun block ->
            let data = match block with Level d | Nest d -> d
            let flatTop = isFlatTopSequence data.Attributes.Sequence
            data.Tree
            |> List.choose (function
                | [] | [ _ ] -> None
                | parent :: children ->
                    let childArr = children |> List.toArray
                    let boundarySize = estimateBoundarySize parent.Area childArr.Length
                    Some {
                        Marker = data.Marker
                        ParentId = parent.Id
                        ParentLabel = parent.Label
                        FlatTop = flatTop
                        BoundarySize = boundarySize
                        ChildCount = childArr.Length
                        TargetCells = childArr |> Array.map (fun c -> c.Area)
                        ChildIds = childArr |> Array.map (fun c -> c.Id)
                        ChildLabels = childArr |> Array.map (fun c -> c.Label)
                        RequiredSiblingEdges = [||]
                        MinGap = max 1 (boundarySize / max 2 (childArr.Length * 2))
                        MaxAdjDist = max 2 (boundarySize / max 2 childArr.Length)
                    }))
