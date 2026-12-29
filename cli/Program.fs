open System
open Hyquan.Cli

[<EntryPoint>]
let main argv =
    let mutable patchIn : string option = None
    let mutable patchOut : string option = None
    let mutable i = 0
    while i < argv.Length do
        if argv.[i] = "--patch-in" && i + 1 < argv.Length then
            patchIn <- Some argv.[i + 1]
            i <- i + 2
        elif argv.[i] = "--patch-out" && i + 1 < argv.Length then
            patchOut <- Some argv.[i + 1]
            i <- i + 2
        else
            i <- i + 1

    match patchIn, patchOut with
    | Some inFile, Some outFile ->
        PatchHandoff.runFiles inFile outFile
    | Some inFile, None ->
        PatchHandoff.runFiles inFile (inFile.Replace(".json", ".response.json"))
    | None, _ ->
        eprintfn "Hyquan.Cli — Zero-coupling JSON patch optimizer for Hywe.Core <-> Hyquan"
        eprintfn "Usage:"
        eprintfn "  dotnet run --project cli/Hyquan.Cli.fsproj -- --patch-in <request.json> [--patch-out <response.json>]"
        eprintfn "For interactive Hywe syntax -> SVG + live Q# WASM, open https://vykrum.github.io/Hyquan/"
        1
