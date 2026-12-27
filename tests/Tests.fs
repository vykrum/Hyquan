module HyquanTests

open System
open System.Numerics
open Xunit

/// Exact statevector Rx(2 * beta) mixer across all qubits.
let applyRxMixer (numQubits: int) (beta: float) (state: Complex[]) =
    let c = Math.Cos(beta)
    let s = Complex(0.0, -Math.Sin(beta))
    for q in 0 .. numQubits - 1 do
        let bit = 1 <<< q
        let step = bit <<< 1
        let mutable baseIdx = 0
        while baseIdx < state.Length do
            for offset in 0 .. bit - 1 do
                let i0 = baseIdx + offset
                let i1 = i0 + bit
                let a0 = state.[i0]
                let a1 = state.[i1]
                state.[i0] <- Complex(c, 0.0) * a0 + s * a1
                state.[i1] <- s * a0 + Complex(c, 0.0) * a1
            baseIdx <- baseIdx + step

/// Exact 6-ring sibling cell indices matching SiblingClusters.qs MaterializeRingSibling.
let ringCells (baseIdx: int) (stepDir: int) =
    let second = if stepDir = 0 then (baseIdx + 1) % 6 else (baseIdx + 5) % 6
    baseIdx, second

let isRingAdjacent (a: int) (b: int) =
    (a + 1) % 6 = b || (b + 1) % 6 = a

[<Fact>]
let ``Axioms: Q24 parity and neighbor offsets are consistent`` () =
    let absMod n m =
        let r = n % m
        if r < 0 then r + m else r

    let isValidVertical x y =
        let y4 = absMod y 4
        let x2 = absMod x 2
        (y4 = 0 && x2 = 0) || (y4 = 2 && x2 = 1)

    let vrcweeOffsets = [| (0,0); (2,0); (1,-2); (-1,-2); (-2,0); (-1,2); (1,2) |]
    for dx, dy in vrcweeOffsets do
        Assert.True(isValidVertical dx dy, $"Offset ({dx},{dy}) should be a valid vertical hexel.")

    Assert.False(isValidVertical 1 0)
    Assert.False(isValidVertical 0 2)

[<Fact>]
let ``SiblingClusters QAOA boosts non-overlapping adjacent sibling pairs`` () =
    let numQubits = 6
    let nStates = 1 <<< numQubits
    let amp = 1.0 / Math.Sqrt(float nStates)
    let state = Array.create nStates (Complex(amp, 0.0))

    let decode mask =
        let b1 = mask &&& 3
        let d1 = (mask >>> 2) &&& 1
        let b2 = (mask >>> 3) &&& 3
        let d2 = (mask >>> 5) &&& 1
        let c1a, c1b = ringCells b1 d1
        let c2a, c2b = ringCells b2 d2
        [| c1a; c1b |], [| c2a; c2b |]

    let overlapAndAdj mask =
        let s1, s2 = decode mask
        let overlaps =
            [| for x in s1 do
                for y in s2 do
                    if x = y then 1 |]
            |> Array.sum
        let adjPairs =
            [| for x in s1 do
                for y in s2 do
                    if isRingAdjacent x y then 1 |]
            |> Array.sum
        overlaps, adjPairs

    let isOptimalValid mask =
        let ov, adj = overlapAndAdj mask
        ov = 0 && adj > 0

    let probOptimal (st: Complex[]) =
        st
        |> Array.mapi (fun m a -> if isOptimalValid m then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0)
        |> Array.sum

    let initialProb = probOptimal state

    // Apply the same tuned two QAOA layers as SampleSiblingClusters() in SiblingClusters.qs
    for gamma, beta in [ (0.8903, 0.7652); (0.8366, 0.4690) ] do
        for m in 0 .. nStates - 1 do
            let ov, adj = overlapAndAdj m
            let phaseAngle = 3.0 * gamma * float ov - 0.8 * gamma * float adj
            let phase = Complex(Math.Cos(phaseAngle), Math.Sin(phaseAngle))
            state.[m] <- state.[m] * phase
        applyRxMixer numQubits beta state

    let finalProb = probOptimal state
    Assert.True(finalProb > 0.85, $"Expected tuned QAOA to exceed 85%% valid adjacent probability (got {finalProb:F4} vs init {initialProb:F4}).")

[<Fact>]
let ``SiblingSearch Grover finds collision-free Q24 pairs with 100% probability in 1 iteration`` () =
    let numQubits = 4
    let nStates = 1 <<< numQubits
    let amp = 1.0 / Math.Sqrt(float nStates)
    let state = Array.create nStates (Complex(amp, 0.0))

    let arcCells c = Set.ofList [ c % 4; (c + 1) % 4 ]

    let isCollisionFree mask =
        let c1 = mask &&& 3
        let c2 = (mask >>> 2) &&& 3
        Set.isEmpty (Set.intersect (arcCells c1) (arcCells c2))

    // 1. Collision-free phase-flip oracle (exact match to ApplyCollisionFreeOracle)
    for m in 0 .. nStates - 1 do
        if isCollisionFree m then
            state.[m] <- -state.[m]

    // 2. Grover diffusion operator (exact match to ApplyDiffusion)
    let mean = (state |> Array.fold (+) Complex.Zero) / Complex(float nStates, 0.0)
    for m in 0 .. nStates - 1 do
        state.[m] <- Complex(2.0, 0.0) * mean - state.[m]

    let validProb =
        state
        |> Array.mapi (fun m a -> if isCollisionFree m then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0)
        |> Array.sum

    Assert.Equal(1.0, validProb, 6)

[<Fact>]
let ``ConvexSiblingClusters QAOA boosts compact non-overlapping adjacent 3-cell triangles`` () =
    let numQubits = 6
    let nStates = 1 <<< numQubits
    let amp = 1.0 / Math.Sqrt(float nStates)
    let state = Array.create nStates (Complex(amp, 0.0))

    let threeCells baseIdx isChain =
        let pairs = [| (0, 1); (1, 2); (2, 3); (2, 3) |]
        let outerCaps = [| 4; 5; 6; 6 |]
        let chainExts = [| 2; 3; 1; 1 |]
        let s0, s1 = pairs.[baseIdx]
        let s2 = if isChain = 0 then outerCaps.[baseIdx] else chainExts.[baseIdx]
        [| s0; s1; s2 |]

    let scoreState mask =
        let b1 = mask &&& 3
        let c1 = (mask >>> 2) &&& 1
        let b2 = (mask >>> 3) &&& 3
        let c2 = (mask >>> 5) &&& 1
        let s1 = threeCells b1 c1
        let s2 = threeCells b2 c2
        let overlaps =
            [| for x in s1 do
                for y in s2 do
                    if x = y then 1 |]
            |> Array.sum
        let adjPairs =
            [| for k in 0 .. 2 do
                if Array.contains k s1 && Array.contains (k + 1) s2 then 1
                if Array.contains k s2 && Array.contains (k + 1) s1 then 1 |]
            |> Array.sum
        let compactCount = (if c1 = 0 then 1 else 0) + (if c2 = 0 then 1 else 0)
        overlaps, adjPairs, compactCount

    let isOptimalCompact mask =
        let ov, adj, compact = scoreState mask
        ov = 0 && adj > 0 && compact = 2

    let probOptimal (st: Complex[]) =
        st
        |> Array.mapi (fun m a -> if isOptimalCompact m then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0)
        |> Array.sum

    let initialProb = probOptimal state

    for gamma, beta in [ (2.1628, 0.7128); (0.3036, 0.3015) ] do
        for m in 0 .. nStates - 1 do
            let ov, adj, compact = scoreState m
            let phaseAngle = 3.5 * gamma * float ov - 0.8 * gamma * float adj - 1.2 * gamma * float compact
            let phase = Complex(Math.Cos(phaseAngle), Math.Sin(phaseAngle))
            state.[m] <- state.[m] * phase
        applyRxMixer numQubits beta state

    let finalProb = probOptimal state
    Assert.True(finalProb > 0.30 && finalProb > initialProb, $"Expected tuned convexity QAOA to exceed 30%% (got {finalProb:F4} vs init {initialProb:F4}).")

[<Fact>]
let ``Typed Hygrid patches preserve parity, counts, and transpose isomorphism`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let absMod n m =
        let r = n % m
        if r < 0 then r + m else r
    let isValidVR (x, y) =
        let ym = absMod y 4
        let xm = absMod x 2
        (ym = 0 && xm = 0) || (ym = 2 && xm = 1)
    let isValidHR (x, y) =
        let xm = absMod x 4
        let ym = absMod y 2
        (xm = 0 && ym = 0) || (xm = 2 && ym = 1)

    let buildCanonicalBall radius =
        let coords = ResizeArray<int * int>()
        coords.Add((0, 0))
        let mutable frontierStart = 0
        for _ = 1 to radius do
            let frontierEnd = coords.Count - 1
            for idx = frontierStart to frontierEnd do
                let cx, cy = coords.[idx]
                for dx, dy in vrOffsets do
                    let next = (cx + dx, cy + dy)
                    if not (coords.Contains(next)) then coords.Add(next)
            frontierStart <- frontierEnd + 1
        let arr = coords.ToArray()
        let edges =
            [| for u = 0 to arr.Length - 1 do
                let cx, cy = arr.[u]
                for dx, dy in vrOffsets do
                    let v = Array.IndexOf(arr, (cx + dx, cy + dy))
                    if v > u then yield (u, v) |]
        arr, edges

    for radius, expectedCells in [ (1, 7); (2, 19); (3, 37); (4, 61) ] do
        let pointy, edges = buildCanonicalBall radius
        let flat = pointy |> Array.map (fun (x, y) -> (y, x))
        Assert.Equal(expectedCells, pointy.Length)
        Assert.Equal(expectedCells, (pointy |> Array.distinct).Length)
        Assert.All(pointy, fun c -> Assert.True(isValidVR c))
        Assert.All(flat, fun c -> Assert.True(isValidHR c))
        Assert.All(edges, fun (u, v) -> Assert.True(u >= 0 && u < v && v < pointy.Length))
        Assert.Equal(edges.Length, (edges |> Array.distinct).Length)

[<Fact>]
let ``Unbound coxel QAOA Hamiltonian amplifies compact connected target state`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let coords = Array.append [| (0, 0) |] vrOffsets // radius-1 hex ball: 7 cells (7 qubits)
    let edges =
        [| for u = 0 to coords.Length - 1 do
            let cx, cy = coords.[u]
            for dx, dy in vrOffsets do
                let v = Array.IndexOf(coords, (cx + dx, cy + dy))
                if v > u then yield (u, v) |]

    let numQubits = coords.Length
    let target = 4
    let nStates = 1 <<< numQubits
    let internalEdges mask =
        edges |> Array.sumBy (fun (u, v) -> if ((mask >>> u) &&& 1) = 1 && ((mask >>> v) &&& 1) = 1 then 1 else 0)
    let popCount mask = System.Numerics.BitOperations.PopCount(uint32 mask)
    let energy mask =
        let diff = float (popCount mask - target)
        4.0 * diff * diff - 1.0 * float (internalEdges mask)

    let minEnergy = [| 0 .. nStates - 1 |] |> Array.minBy energy |> energy
    let isOptimal mask = abs (energy mask - minEnergy) < 1e-9
    // Ground state for 4 cells on a 7-cell hex ball has exact size 4 and 5 internal edges (energy = -5.0).
    Assert.Equal(-5.0, minEnergy)
    let optMasks = [| 0 .. nStates - 1 |] |> Array.filter isOptimal
    Assert.All(optMasks, fun m ->
        Assert.Equal(target, popCount m)
        Assert.Equal(5, internalEdges m))

    let invSqrtN = 1.0 / sqrt (float nStates)
    let state = Array.init nStates (fun _ -> Complex(invSqrtN, 0.0))
    let probOptimal (st: Complex[]) =
        st |> Array.mapi (fun m a -> if isOptimal m then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0) |> Array.sum
    let initProb = probOptimal state

    for gamma, beta in [ (0.50, 0.80); (0.50, 0.80) ] do
        for m = 0 to nStates - 1 do
            let phaseAngle = -gamma * energy m
            state.[m] <- state.[m] * Complex(Math.Cos(phaseAngle), Math.Sin(phaseAngle))
        applyRxMixer numQubits beta state

    let finalProb = probOptimal state
    Assert.True(finalProb > 0.12 && finalProb > initProb, $"Expected QAOA to amplify compact target probability (got {finalProb:F4} vs init {initProb:F4}).")

[<Fact>]
let ``BaseSelector 12-qubit Grover amplifies valid well-spaced triples on M=13 boundary`` () =
    let m = 13
    let k = 3
    let w = 4
    let minGap = 3
    let totalQubits = k * w // 12 qubits -> 4,096 states
    let nStates = 1 <<< totalQubits
    let maskBits = (1 <<< w) - 1

    let cyclicDist a b =
        let d = abs (a - b)
        min d (m - d)

    let isValid state =
        let b0 = state &&& maskBits
        let b1 = (state >>> w) &&& maskBits
        let b2 = (state >>> (2 * w)) &&& maskBits
        b0 < m && b1 < m && b2 < m
        && cyclicDist b0 b1 >= minGap
        && cyclicDist b1 b2 >= minGap
        && cyclicDist b0 b2 >= minGap

    let marked = Array.init nStates isValid
    let markedCount = marked |> Array.filter id |> Array.length
    Assert.True(markedCount > 0 && markedCount < nStates)

    // Optimal Grover iteration count: floor(pi/4 * sqrt(N / M))
    let optIters = int (Math.Floor((Math.PI / 4.0) * sqrt (float nStates / float markedCount)))
    Assert.True(optIters >= 1)

    // Exact 12-qubit Grover statevector simulation (real amplitudes suffice since oracle & diffusion are real).
    let invSqrtN = 1.0 / sqrt (float nStates)
    let state = Array.create nStates invSqrtN
    let probValid (st: float[]) =
        let mutable acc = 0.0
        for i = 0 to nStates - 1 do
            if marked.[i] then acc <- acc + st.[i] * st.[i]
        acc

    let initProb = probValid state
    for _ = 1 to optIters do
        // Phase oracle
        for i = 0 to nStates - 1 do
            if marked.[i] then state.[i] <- -state.[i]
        // Diffusion about uniform superposition |s>
        let mutable sum = 0.0
        for i = 0 to nStates - 1 do
            sum <- sum + state.[i]
        let twoMean = (2.0 * sum) / float nStates
        for i = 0 to nStates - 1 do
            state.[i] <- twoMean - state.[i]

    let finalProb = probValid state
    Assert.True(finalProb > 0.85, $"Expected 12-qubit Grover to exceed 85%% valid probability in {optIters} iters (got {finalProb:F4} vs init {initProb:F4}, marked={markedCount}/{nStates}).")

[<Fact>]
let ``BaseSelector qubit count scales logarithmically with parent perimeter size`` () =
    let qubitsFor m k =
        let w = int (Math.Ceiling(Math.Log2(float m)))
        k * w
    Assert.Equal(12, qubitsFor 13 3)
    Assert.Equal(30, qubitsFor 64 5)
    Assert.Equal(42, qubitsFor 128 6)
    Assert.Equal(64, qubitsFor 256 8)
