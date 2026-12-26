module Tests

open Xunit
open Hywe.Core
open Hyquan.Bridge

[<Fact>]
let ``Brute force, simulated annealing, and QAOA solve a 6-qubit QUBO`` () =
    let qubo = Qubo.create 6 0.0
    // Ground state: bits 0, 2, 4 ON (mask = 0b010101 = 21)
    Qubo.addLinear 0 -3.0 qubo
    Qubo.addLinear 1 2.0 qubo
    Qubo.addLinear 2 -3.0 qubo
    Qubo.addLinear 3 2.0 qubo
    Qubo.addLinear 4 -3.0 qubo
    Qubo.addLinear 5 2.0 qubo
    Qubo.addQuadratic 0 2 -1.0 qubo
    Qubo.addQuadratic 2 4 -1.0 qubo

    let exactTop = Qubo.solveBruteForce 1 qubo
    let bestMask, bestE = exactTop.[0]
    Assert.Equal(21, bestMask)
    Assert.Equal(-11.0, bestE, 6)

    let _, saEnergy = Qubo.solveSimulatedAnnealing 2000 42 qubo
    Assert.Equal(-11.0, saEnergy, 6)

    let qaoa = Qaoa.optimize 2 3 42 5 qubo
    Assert.True(qaoa.TopSamples.Length > 0)
    let topSampleMask, _, _ = qaoa.TopSamples.[0]
    Assert.Equal(21, topSampleMask)

[<Fact>]
let ``HyweQuboBridge builds and solves a 9-qubit 3-room layout QUBO`` () =
    let sqn = Hexel.Sqn.VRCWEE
    let specs =
        [ { Name = "Entry"
            TargetCount = 4
            CandidateSeeds = [ (0, 0, 0); (20, 0, 0); (40, 0, 0) ]
            Sqn = sqn }
          { Name = "Hall"
            TargetCount = 4
            CandidateSeeds = [ (0, 0, 0); (4, 0, 0); (60, 0, 0) ]
            Sqn = sqn }
          { Name = "Study"
            TargetCount = 4
            CandidateSeeds = [ (0, 0, 0); (8, 0, 0); (80, 0, 0) ]
            Sqn = sqn } ]

    let adjacencies = [ (0, 1); (1, 2) ]
    let candidates, qubo = HyweQuboBridge.buildCandidateQubo specs adjacencies 10.0 20.0 5.0

    Assert.Equal(9, qubo.Size)
    let exact = Qubo.solveBruteForce 1 qubo
    let bestMask, _ = exact.[0]
    let summary = HyweQuboBridge.decodeAndValidate specs adjacencies candidates bestMask

    Assert.True(summary.HasOnePerRoom)
    Assert.True(summary.HasNoOverlap)
    Assert.True(summary.AllConnected)
    Assert.Equal(3, summary.Selected.Length)
    Assert.Equal(12, summary.TotalCells)

    let qaoa = Qaoa.optimize 2 4 7 5 qubo
    let qaoaMask, _, _ = qaoa.TopSamples.[0]
    let qaoaSummary = HyweQuboBridge.decodeAndValidate specs adjacencies candidates qaoaMask
    Assert.True(qaoaSummary.HasOnePerRoom)
    Assert.True(qaoaSummary.HasNoOverlap)

[<Fact>]
let ``Axioms exposes all 24 Sqn operators and 7-hexel local ring`` () =
    Assert.Equal(24, Axioms.allSqns.Length)
    let ring = Axioms.localRing Hexel.Sqn.VRCWEE (0, 0, 0)
    Assert.Equal(7, ring.Length)
