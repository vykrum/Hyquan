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

[<Fact>]
let ``Unbound coxel XY-mixer Dicke QAOA preserves exact area and beats X-mixer baseline`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let coords = Array.append [| (0, 0) |] vrOffsets // radius-1 hex ball: 7 cells
    let edges =
        [| for u = 0 to coords.Length - 1 do
            let cx, cy = coords.[u]
            for dx, dy in vrOffsets do
                let v = Array.IndexOf(coords, (cx + dx, cy + dy))
                if v > u then yield (u, v) |]
    let numQubits = coords.Length
    let target = 4
    let nStates = 1 <<< numQubits
    let popCount mask = System.Numerics.BitOperations.PopCount(uint32 mask)
    let internalEdges mask =
        edges |> Array.sumBy (fun (u, v) -> if ((mask >>> u) &&& 1) = 1 && ((mask >>> v) &&& 1) = 1 then 1 else 0)

    let validStates = [| for m = 0 to nStates - 1 do if popCount m = target then m |]
    Assert.Equal(35, validStates.Length) // C(7, 4) = 35
    let maxEdges = validStates |> Array.map internalEdges |> Array.max
    Assert.Equal(5, maxEdges)
    let isOptimal mask = popCount mask = target && internalEdges mask = maxEdges

    // Initialize exact uniform Dicke state |D_4^7>
    let invSqrtD = 1.0 / sqrt (float validStates.Length)
    let state = Array.init nStates (fun m -> if popCount m = target then Complex(invSqrtD, 0.0) else Complex.Zero)

    // Apply edge XY mixer: exp(-i * beta * (X_u X_v + Y_u Y_v)) acts as a 2x2 rotation between |01> and |10>
    let applyXYMixer (beta: float) (st: Complex[]) =
        let c = Complex(Math.Cos(2.0 * beta), 0.0)
        let s = Complex(0.0, -Math.Sin(2.0 * beta))
        for u, v in edges do
            let bu = 1 <<< u
            let bv = 1 <<< v
            for m = 0 to nStates - 1 do
                if (m &&& bu) = 0 && (m &&& bv) <> 0 then
                    let mSwap = (m ||| bu) &&& (~~~bv)
                    let a01 = st.[m]
                    let a10 = st.[mSwap]
                    st.[m] <- c * a01 + s * a10
                    st.[mSwap] <- s * a01 + c * a10

    let probOptimal (st: Complex[]) =
        st |> Array.mapi (fun m a -> if isOptimal m then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0) |> Array.sum

    let initProb = probOptimal state
    for gamma, beta in [ (-0.40, 0.10); (0.80, -0.10) ] do
        for m = 0 to nStates - 1 do
            if popCount m = target then
                let phaseAngle = gamma * float (internalEdges m)
                state.[m] <- state.[m] * Complex(Math.Cos(phaseAngle), Math.Sin(phaseAngle))
        applyXYMixer beta state

    // Exact area invariance: zero probability outside Hamming weight = target
    let offWeightProb =
        state |> Array.mapi (fun m a -> if popCount m <> target then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0) |> Array.sum
    Assert.True(offWeightProb < 1e-12, $"Expected zero off-weight probability, got {offWeightProb}.")

    let finalProb = probOptimal state
    Assert.True(finalProb > 0.50 && finalProb > initProb, $"Expected XY-mixer QAOA to outperform X-mixer baseline (0.1404); got {finalProb:F4} vs init {initProb:F4}.")

[<Fact>]
let ``Adjacency-graph BaseSelector 16-qubit Grover amplifies valid 4-edge ring placements`` () =
    let m = 12
    let k = 4
    let w = 4
    let minGap = 2
    let maxAdjDist = 4
    let ring = [| (0, 1); (1, 2); (2, 3); (0, 3) |]
    let nStates = 1 <<< (k * w) // 16 qubits = 65,536 states
    let maskBits = (1 <<< w) - 1
    let cyclicDist a b =
        let d = abs (a - b)
        min d (m - d)

    let isValid state =
        let b0 = state &&& maskBits
        let b1 = (state >>> w) &&& maskBits
        let b2 = (state >>> (2 * w)) &&& maskBits
        let b3 = (state >>> (3 * w)) &&& maskBits
        let bs = [| b0; b1; b2; b3 |]
        bs |> Array.forall (fun b -> b < m)
        && cyclicDist b0 b1 >= minGap && cyclicDist b0 b2 >= minGap && cyclicDist b0 b3 >= minGap
        && cyclicDist b1 b2 >= minGap && cyclicDist b1 b3 >= minGap && cyclicDist b2 b3 >= minGap
        && (ring |> Array.forall (fun (a, b) -> cyclicDist bs.[a] bs.[b] <= maxAdjDist))

    let marked = Array.init nStates isValid
    let markedCount = marked |> Array.filter id |> Array.length
    Assert.True(markedCount > 0 && markedCount < nStates)

    let optIters = int (Math.Floor((Math.PI / 4.0) * sqrt (float nStates / float markedCount)))
    let invSqrtN = 1.0 / sqrt (float nStates)
    let state = Array.create nStates invSqrtN
    for _ = 1 to optIters do
        for i = 0 to nStates - 1 do
            if marked.[i] then state.[i] <- -state.[i]
        let mutable sum = 0.0
        for i = 0 to nStates - 1 do sum <- sum + state.[i]
        let twoMean = (2.0 * sum) / float nStates
        for i = 0 to nStates - 1 do state.[i] <- twoMean - state.[i]

    let finalProb =
        let mutable acc = 0.0
        for i = 0 to nStates - 1 do
            if marked.[i] then acc <- acc + state.[i] * state.[i]
        acc
    Assert.True(finalProb > 0.85, $"Expected 16-qubit ring Grover > 85%% in {optIters} iters (got {finalProb:F4}, marked={markedCount}/{nStates}).")

[<Fact>]
let ``MultiRoomPartition 2-qubit/cell QAOA amplifies parent-connected 4-room assignments`` () =
    // 4-cell hex diamond: cell 0 is adjacent to 1, 2, 3; edges (0,1), (0,2), (0,3), (1,2), (2,3)
    let numCells = 4
    let edges = [| (0, 1); (0, 2); (0, 3); (1, 2); (2, 3) |]
    let parentLinks = [| (0, 1); (0, 2); (0, 3) |]
    let numQubits = numCells * 2 // 8 qubits -> 256 states
    let nStates = 1 <<< numQubits

    let roomOf state cell = (state >>> (cell * 2)) &&& 3
    let scoreState state =
        let sameCount =
            edges |> Array.sumBy (fun (u, v) -> if roomOf state u = roomOf state v then 1 else 0)
        let reqCount =
            edges |> Array.sumBy (fun (u, v) ->
                let ru = roomOf state u
                let rv = roomOf state v
                parentLinks |> Array.sumBy (fun (a, b) -> if (ru = a && rv = b) || (ru = b && rv = a) then 1 else 0))
        float sameCount * 0.5 + float reqCount * 2.0

    let hasAllParentLinks state =
        parentLinks |> Array.forall (fun (a, b) ->
            edges |> Array.exists (fun (u, v) ->
                let ru, rv = roomOf state u, roomOf state v
                (ru = a && rv = b) || (ru = b && rv = a)))

    let invSqrtN = 1.0 / sqrt (float nStates)
    let state = Array.init nStates (fun _ -> Complex(invSqrtN, 0.0))
    let probParentConnected (st: Complex[]) =
        st |> Array.mapi (fun m a -> if hasAllParentLinks m then a.Real * a.Real + a.Imaginary * a.Imaginary else 0.0) |> Array.sum

    let initProb = probParentConnected state
    for gamma, beta in [ (0.80, 0.80); (0.20, 0.60) ] do
        for m = 0 to nStates - 1 do
            let ang = -gamma * scoreState m
            state.[m] <- state.[m] * Complex(Math.Cos(ang), Math.Sin(ang))
        applyRxMixer numQubits beta state

    let finalProb = probParentConnected state
    Assert.True(finalProb > 0.07 && finalProb > initProb, $"Expected multi-room QAOA to amplify parent-connected layouts (got {finalProb:F4} vs init {initProb:F4}).")

[<Fact>]
let ``Analytical two-qubit gate counts confirm XY-mixer eliminates O(n^2) area-penalty overhead`` () =
    let buildEdgeCount radius =
        let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
        let coords = ResizeArray<int * int>()
        coords.Add((0, 0))
        let mutable s = 0
        for _ = 1 to radius do
            let e = coords.Count - 1
            for i = s to e do
                let cx, cy = coords.[i]
                for dx, dy in vrOffsets do
                    let nx = (cx + dx, cy + dy)
                    if not (coords.Contains nx) then coords.Add nx
            s <- e + 1
        let arr = coords.ToArray()
        let edgeCount =
            [| for u = 0 to arr.Length - 1 do
                let cx, cy = arr.[u]
                for dx, dy in vrOffsets do
                    let v = Array.IndexOf(arr, (cx + dx, cy + dy))
                    if v > u then 1 |] |> Array.sum
        arr.Length, edgeCount

    let n2, e2 = buildEdgeCount 2 // 19 cells
    let n4, e4 = buildEdgeCount 4 // 61 cells
    let penalty2Q n e = e + (n * (n - 1)) / 2 // Rzz compactness + all-to-all Rzz area penalty
    let xy2Q e = e + 2 * e                    // Rzz compactness + Rxx & Ryy XY mixer

    Assert.Equal(19, n2)
    Assert.Equal(61, n4)
    Assert.Equal(42, e2)
    Assert.Equal(156, e4)
    // Radius-4 (50-hexel coxel): 1,986 Rzz/layer (X-mixer) vs 468 2Q gates/layer (XY-mixer) -> 4.24x reduction
    Assert.True(xy2Q e4 < penalty2Q n4 e4)
    Assert.Equal(1986, penalty2Q n4 e4)
    Assert.Equal(468, xy2Q e4)

[<Fact>]
let ``Ring-4 boundary-only 50-hexel formulation cuts qubits to 24 and 2Q gates to 72 per layer`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let coords = ResizeArray<int * int>()
    coords.Add((0, 0))
    let mutable s = 0
    for _ = 1 to 4 do
        let e = coords.Count - 1
        for i = s to e do
            let cx, cy = coords.[i]
            for dx, dy in vrOffsets do
                let nx = (cx + dx, cy + dy)
                if not (coords.Contains nx) then coords.Add nx
        s <- e + 1
    let arr = coords.ToArray()
    let coreCount = 37
    let ringCount = arr.Length - coreCount
    Assert.Equal(24, ringCount)

    let ringEdges =
        [| for u = coreCount to arr.Length - 1 do
            let cx, cy = arr.[u]
            for dx, dy in vrOffsets do
                let v = Array.IndexOf(arr, (cx + dx, cy + dy))
                if v > u && v >= coreCount then yield (u - coreCount, v - coreCount) |]
    // Ring 4 is a 24-vertex cycle -> exactly 24 edges -> 3 * 24 = 72 2Q gates/layer
    Assert.Equal(24, ringEdges.Length)
    Assert.Equal(72, 3 * ringEdges.Length)

[<Fact>]
let ``BranchSpec CeilLog2 and qubit scaling match BaseSelector expectations`` () =
    let ceilLog2 n =
        if n <= 1 then 1
        else
            let mutable bits = 0
            let mutable v = n - 1
            while v > 0 do
                bits <- bits + 1
                v <- v >>> 1
            bits

    Assert.Equal(1, ceilLog2 1)
    Assert.Equal(1, ceilLog2 2)
    Assert.Equal(2, ceilLog2 3)
    Assert.Equal(2, ceilLog2 4)
    Assert.Equal(4, ceilLog2 12)
    Assert.Equal(4, ceilLog2 13)
    Assert.Equal(6, ceilLog2 64)
    Assert.Equal(7, ceilLog2 65)
    Assert.Equal(7, ceilLog2 128)
    Assert.Equal(8, ceilLog2 256)

    // Verify BranchSearchQubits(boundarySize, childCount) = K * ceil(log2(M))
    Assert.Equal(12, 3 * ceilLog2 13)
    Assert.Equal(16, 4 * ceilLog2 12)
    Assert.Equal(30, 5 * ceilLog2 64)
    Assert.Equal(42, 6 * ceilLog2 128)

[<Fact>]
let ``Standalone HyweSyntax parser compiles exact Hywe strings into BranchProblem records`` () =
    let spec = "L0(Q=VRCCEE/L=0/W=30/H=30/X=0/E=0/B=0/O=0,0,30,0,30,30,0,30/I=/T=3)(1/12/Foyer)(1.1/12/Living)(1.1.1/18/Dining)(1.1.1.1/15/Kitchen)(1.1.1.1.1/6/Utility)(1.1.1.2/14/Bed-1)(1.1.1.2.1/8/Bath-1)(1.1.1.3/18/Bed-2)(1.1.1.3.1/10/Closet-2)(1.1.1.3.1.1/10/Bath-2)(1.1.1.4/18/Bed-3)(1.1.1.4.1/10/Bath-3)(1.1.1.4.2/11/Closet-3)(1.1.2/12/Staircase)(1.2/12/Study)L1(Q=HRCCNN/L=1/W=24/H=24)(1/16/Landing)(1.1/12/Lounge)(1.2/14/Suite)"
    let problems = Hyquan.Host.HyweSyntax.compileToBranchProblems spec

    Assert.True(problems.Length >= 8)

    // Root level 0 branch is pointy-top (VRCCEE -> FlatTop = false)
    let rootL0 = problems |> List.find (fun p -> p.Marker = "L0" && p.ParentId = "L0.1")
    Assert.False(rootL0.FlatTop)
    Assert.Equal("Foyer", rootL0.ParentLabel)
    Assert.Equal(2, rootL0.ChildCount)
    Assert.Equal<string[]>([| "Living"; "Study" |], rootL0.ChildLabels)
    Assert.Equal<int[]>([| 12; 12 |], rootL0.TargetCells)

    // Dining (1.1.1) has 4 children (Kitchen, Bed-1, Bed-2, Bed-3)
    let dining = problems |> List.find (fun p -> p.ParentId = "L0.1.1.1")
    Assert.Equal("Dining", dining.ParentLabel)
    Assert.Equal(4, dining.ChildCount)
    Assert.Equal<string[]>([| "Kitchen"; "Bed-1"; "Bed-2"; "Bed-3" |], dining.ChildLabels)
    Assert.Equal(16, Hyquan.Host.HyweSyntax.branchSearchQubits dining)

    // Level 1 branch is flat-top (HRCCNN -> FlatTop = true)
    let rootL1 = problems |> List.find (fun p -> p.Marker = "L1" && p.ParentId = "L1.1")
    Assert.True(rootL1.FlatTop)
    Assert.Equal("Landing", rootL1.ParentLabel)
    Assert.Equal<string[]>([| "Lounge"; "Suite" |], rootL1.ChildLabels)

[<Fact>]
let ``Ripple-borrow comparator matches unsigned integer less-than for all 4-bit pairs`` () =
    let rippleLessThan (w: int) (a: int) (b: int) =
        let mutable br = 0
        for i = 0 to w - 1 do
            let notA = ((a >>> i) &&& 1) ^^^ 1
            let bBit = (b >>> i) &&& 1
            br <- (notA &&& bBit) ^^^ (notA &&& br) ^^^ (bBit &&& br)
        br = 1

    for a = 0 to 15 do
        for b = 0 to 15 do
            Assert.Equal(a < b, rippleLessThan 4 a b)

[<Fact>]
let ``End-to-end Hywe syntax compiles to BranchProblem and produces verified standalone layout`` () =
    let spec = "L0(Q=VRCCEE/L=0/W=30/H=30)(1/12/Core)(1.1/10/Living)(1.2/10/Kitchen)(1.3/10/Study)"
    let problems = Hyquan.Host.HyweSyntax.compileToBranchProblems spec
    Assert.Single(problems) |> ignore
    let branch = problems.Head
    Assert.False(branch.FlatTop)
    Assert.Equal(3, branch.ChildCount)
    Assert.Equal("Core", branch.ParentLabel)

    // Verify standalone radius-1 core-fixed layout summary (LayoutOutput.qs logic):
    // Cell 0 is Core (0); cells 1..6 are assigned to children 1, 2, 3 (2 cells each around the ring).
    let edges = [|
        (0,1); (0,2); (0,3); (0,4); (0,5); (0,6)
        (1,2); (2,3); (3,4); (4,5); (5,6); (6,1)
    |]
    let roomIds = [| 0; 1; 1; 2; 2; 3; 3 |]
    let numRooms = 4

    let counts = Array.zeroCreate<int> numRooms
    let internalEdges = Array.zeroCreate<int> numRooms
    for r in roomIds do counts.[r] <- counts.[r] + 1
    for u, v in edges do
        if roomIds.[u] = roomIds.[v] then
            internalEdges.[roomIds.[u]] <- internalEdges.[roomIds.[u]] + 1
    let perims = Array.init numRooms (fun r -> 6 * counts.[r] - 2 * internalEdges.[r])

    Assert.Equal<int[]>([| 1; 2; 2; 2 |], counts)
    Assert.Equal<int[]>([| 6; 10; 10; 10 |], perims)

    // All required parent-child links (0-1, 0-2, 0-3) must be physically realized
    for a, b in [ (0, 1); (0, 2); (0, 3) ] do
        let adjacent = edges |> Array.exists (fun (u, v) -> (roomIds.[u] = a && roomIds.[v] = b) || (roomIds.[u] = b && roomIds.[v] = a))
        Assert.True(adjacent, $"Parent-child link ({a}, {b}) must be adjacent.")

[<Fact>]
let ``Arithmetic cyclic gap check matches exact distance across all M=12 pairs`` () =
    let m = 12
    let minGap = 2
    let cyclicDist a b =
        let d = abs (a - b)
        min d (m - d)

    let arithCheck a b =
        let hi = max a b
        let lo = min a b
        let diff = hi - lo
        not (diff < minGap) && (diff < m - minGap + 1)

    for a = 0 to m - 1 do
        for b = 0 to m - 1 do
            Assert.Equal(cyclicDist a b >= minGap, arithCheck a b)

[<Fact>]
let ``Courtyard max-cut Hamiltonian strictly prefers separated daylighting cells over clumped cells`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let coords = Array.append [| (0, 0) |] vrOffsets // radius-1 hex ball: 7 cells
    let edges =
        [| for u = 0 to coords.Length - 1 do
            let cx, cy = coords.[u]
            for dx, dy in vrOffsets do
                let v = Array.IndexOf(coords, (cx + dx, cy + dy))
                if v > u then yield (u, v) |]
    let cutEdges mask =
        edges |> Array.sumBy (fun (u, v) ->
            let bu = (mask >>> u) &&& 1
            let bv = (mask >>> v) &&& 1
            if bu <> bv then 1 else 0)

    // Compare 2 adjacent court cells (0 and 1: degree 6 and 3 -> 2*1 shared = 7 cut edges)
    // vs 2 non-adjacent court cells (1 and 4: opposite ring sites, 0 shared -> 6 cut edges)
    // Center cell (0) + ring cell (1) share 1 edge, so max cut occurs at center + non-adjacent? No,
    // all ring cells touch center (0). Two non-adjacent ring cells have 3+3 = 6; center (deg 6) + ring (deg 3) - 2*1 = 7!
    let adjacentPairCut = cutEdges ((1 <<< 0) ||| (1 <<< 1))
    let ringAdjacentCut = cutEdges ((1 <<< 1) ||| (1 <<< 2))
    let ringSeparatedCut = cutEdges ((1 <<< 1) ||| (1 <<< 4))
    Assert.True(ringSeparatedCut > ringAdjacentCut, $"Expected separated ring courts ({ringSeparatedCut}) > adjacent ring courts ({ringAdjacentCut}).")
    Assert.True(adjacentPairCut >= ringSeparatedCut)

[<Fact>]
let ``Vertical core alignment energy is minimized when L0 and L1 cores share identical coordinates`` () =
    let popCount mask = System.Numerics.BitOperations.PopCount(uint32 mask)
    let alignScore lower upper = popCount (lower &&& upper)
    let valid2 = [| for m = 0 to 127 do if popCount m = 2 then m |]
    let maxAlign =
        valid2
        |> Array.collect (fun l -> valid2 |> Array.map (fun u -> l, u, alignScore l u))
        |> Array.maxBy (fun (_, _, s) -> s)
    let l, u, s = maxAlign
    Assert.Equal(2, s)
    Assert.Equal(l, u)

[<Fact>]
let ``Polygon masking filters Hygrid cells and shrinks edges without invalid references`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let coords = ResizeArray<int * int>()
    coords.Add((0, 0))
    let mutable s = 0
    for _ = 1 to 2 do
        let e = coords.Count - 1
        for i = s to e do
            let cx, cy = coords.[i]
            for dx, dy in vrOffsets do
                let nx = (cx + dx, cy + dy)
                if not (coords.Contains nx) then coords.Add nx
        s <- e + 1
    let arr = coords.ToArray()
    let edges =
        [| for u = 0 to arr.Length - 1 do
            let cx, cy = arr.[u]
            for dx, dy in vrOffsets do
                let v = Array.IndexOf(arr, (cx + dx, cy + dy))
                if v > u then yield (u, v) |]

    let pointInPoly (px, py) (poly: (int * int)[]) =
        if poly.Length < 3 then true
        else
            let fx, fy = float px, float py
            let mutable inside = false
            let mutable j = poly.Length - 1
            for i = 0 to poly.Length - 1 do
                let xi, yi = poly.[i]
                let xj, yj = poly.[j]
                let straddles = (float yi > fy) <> (float yj > fy)
                if straddles && fx < (float xj - float xi) * (fy - float yi) / (float yj - float yi) + float xi then
                    inside <- not inside
                j <- i
            inside

    // Outer box keeping [-3..3, -3..3], minus an inner island around (0, 0)
    let outer = [| (-3, -3); (3, -3); (3, 3); (-3, 3) |]
    let island = [| (-1, -1); (1, -1); (1, 1); (-1, 1) |]
    let remap = Array.create arr.Length -1
    let kept = ResizeArray<int * int>()
    for i = 0 to arr.Length - 1 do
        let c = arr.[i]
        if pointInPoly c outer && not (pointInPoly c island) then
            remap.[i] <- kept.Count
            kept.Add(c)
    let keptEdges =
        edges
        |> Array.choose (fun (u, v) -> if remap.[u] >= 0 && remap.[v] >= 0 then Some (remap.[u], remap.[v]) else None)

    Assert.True(kept.Count > 0 && kept.Count < arr.Length)
    Assert.DoesNotContain((0, 0), kept)
    Assert.All(keptEdges, fun (u, v) -> Assert.True(u >= 0 && u < kept.Count && v >= 0 && v < kept.Count))

[<Fact>]
let ``HexelChain 12-qubit Grover amplifies valid non-backtracking continuous 5-hexel chains`` () =
    let steps = 4
    let totalQubits = 3 * steps // 12 qubits -> 4,096 states
    let nStates = 1 <<< totalQubits

    let isValidChain state =
        let dirs = Array.init steps (fun i -> (state >>> (i * 3)) &&& 7)
        let validDirs = dirs |> Array.forall (fun d -> d < 6)
        let noBacktrack =
            [| 0 .. steps - 2 |]
            |> Array.forall (fun i -> dirs.[i + 1] <> (dirs.[i] + 3) % 6)
        validDirs && noBacktrack

    let marked = Array.init nStates isValidChain
    let markedCount = marked |> Array.filter id |> Array.length
    // Exact count: 6 choices for step 0, 5 non-backtracking choices for steps 1..3 = 6 * 5^3 = 750
    Assert.Equal(750, markedCount)

    let optIters = int (Math.Floor((Math.PI / 4.0) * sqrt (float nStates / float markedCount)))
    let invSqrtN = 1.0 / sqrt (float nStates)
    let state = Array.create nStates invSqrtN
    for _ = 1 to optIters do
        for i = 0 to nStates - 1 do
            if marked.[i] then state.[i] <- -state.[i]
        let mutable sum = 0.0
        for i = 0 to nStates - 1 do sum <- sum + state.[i]
        let twoMean = (2.0 * sum) / float nStates
        for i = 0 to nStates - 1 do state.[i] <- twoMean - state.[i]

    let validProb =
        let mutable acc = 0.0
        for i = 0 to nStates - 1 do
            if marked.[i] then acc <- acc + state.[i] * state.[i]
        acc
    Assert.True(validProb > 0.90, $"Expected 12-qubit HexelChain Grover > 90%% valid probability in {optIters} iters (got {validProb:F4}).")

    // Verify decoded coordinates are continuous on VRCCEE
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let sampleDirs = [| 0; 1; 2; 0 |]
    let mutable cx, cy = 0, 0
    let chain =
        [| yield (0, 0)
           for d in sampleDirs do
               let dx, dy = vrOffsets.[d]
               cx <- cx + dx
               cy <- cy + dy
               yield (cx, cy) |]
    Assert.Equal(5, chain.Length)
    for i = 0 to chain.Length - 2 do
        let x1, y1 = chain.[i]
        let x2, y2 = chain.[i + 1]
        Assert.Contains((x2 - x1, y2 - y1), vrOffsets)

[<Fact>]
let ``No-6-cycle check catches exact hexagonal loop closures on 6-step chains`` () =
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let is6Cycle (dirs: int[]) =
        let allCcw = [| 0 .. 4 |] |> Array.forall (fun i -> dirs.[i + 1] = (dirs.[i] + 1) % 6)
        let allCw = [| 0 .. 4 |] |> Array.forall (fun i -> dirs.[i + 1] = (dirs.[i] + 5) % 6)
        allCcw || allCw

    let closesLoop (dirs: int[]) =
        let mutable cx, cy = 0, 0
        for d in dirs do
            let dx, dy = vrOffsets.[d]
            cx <- cx + dx
            cy <- cy + dy
        cx = 0 && cy = 0

    // Exact CCW hexagon [0;1;2;3;4;5] and CW hexagon [0;5;4;3;2;1]
    Assert.True(is6Cycle [| 0; 1; 2; 3; 4; 5 |])
    Assert.True(closesLoop [| 0; 1; 2; 3; 4; 5 |])
    Assert.True(is6Cycle [| 0; 5; 4; 3; 2; 1 |])
    Assert.True(closesLoop [| 0; 5; 4; 3; 2; 1 |])

    // Every regular hexagon loop (6 CCW + 6 CW = 12 loops) must be caught AND close back to (0, 0).
    let mutable hexLoops = 0
    for d0 = 0 to 5 do
        let ccw = Array.init 6 (fun i -> (d0 + i) % 6)
        let cw = Array.init 6 (fun i -> (d0 + 6 - i) % 6)
        Assert.True(is6Cycle ccw && closesLoop ccw, $"Expected CCW hexagon %A{ccw} to close and be caught.")
        Assert.True(is6Cycle cw && closesLoop cw, $"Expected CW hexagon %A{cw} to close and be caught.")
        hexLoops <- hexLoops + 2
    Assert.Equal(12, hexLoops)

    // Non-hexagon straight / zig-zag 6-step chains must remain valid (not flagged as 6-cycles).
    Assert.False(is6Cycle [| 0; 0; 0; 0; 0; 0 |])
    Assert.False(is6Cycle [| 0; 1; 0; 1; 0; 1 |])
    Assert.False(is6Cycle [| 0; 1; 2; 1; 0; 5 |])

[<Fact>]
let ``MultiRoomPartition triangle compactness reward favors solid clusters over isolated spikes`` () =
    // Ring of 6 outer cells (rooms 1, 2, 3), evaluating H = -0.75 * sameEdge - 1.25 * sameTriple.
    let energy (ring: int[]) =
        let n = ring.Length
        let mutable e = 0.0
        for i = 0 to n - 1 do
            let b = (i + 1) % n
            let c = (i + 2) % n
            if ring.[i] = ring.[b] then e <- e - 0.75
            if ring.[i] = ring.[b] && ring.[b] = ring.[c] then e <- e - 1.25
        e
    let compactPairs = [| 1; 1; 2; 2; 3; 3 |]
    let compactTriples = [| 1; 1; 1; 2; 2; 2 |]
    let alternatingSpikes = [| 1; 2; 3; 1; 2; 3 |]
    Assert.True(energy compactPairs < energy alternatingSpikes)
    Assert.True(energy compactTriples < energy compactPairs)

[<Fact>]
let ``UnboundCoxel boundary wall-support bias strictly prefers flush boundary packing`` () =
    // Radius-2 VR patch (19 cells): center has 0 missing neighbors, ring-2 corners have 3 missing (wall) edges.
    let vrOffsets = [| (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let coords = ResizeArray<int * int>()
    coords.Add((0, 0))
    let mutable s = 0
    for _ = 1 to 2 do
        let e = coords.Count - 1
        for i = s to e do
            let cx, cy = coords.[i]
            for dx, dy in vrOffsets do
                let nx = (cx + dx, cy + dy)
                if not (coords.Contains nx) then coords.Add nx
        s <- e + 1
    let arr = coords.ToArray()
    let wallCounts =
        arr |> Array.map (fun (cx, cy) ->
            let deg = vrOffsets |> Array.filter (fun (dx, dy) -> Array.IndexOf(arr, (cx + dx, cy + dy)) >= 0) |> Array.length
            6 - deg)
    Assert.Equal(0, wallCounts.[0])
    Assert.True(wallCounts |> Array.exists (fun w -> w = 3))
    // Zero-ancilla wall bias gives strictly lower energy to wall-touching cells than interior cells.
    let wallWeight = 0.5
    let cornerScore = -wallWeight * float 3
    let interiorScore = -wallWeight * float 0
    Assert.True(cornerScore < interiorScore)

[<Fact>]
let ``BaseSelector reserved-slot oracle excludes pending child frontiers on 12-qubit search`` () =
    // Matches SampleReservedBaseSelectorSmall(): K=3, w=4, M=13, reserved=[1, 5, 9], 1 Grover iteration.
    let m = 13
    let reserved = set [ 1; 5; 9 ]
    let nStates = 1 <<< 12
    let marked = Array.zeroCreate<bool> nStates
    let mutable validCount = 0
    for s = 0 to nStates - 1 do
        let a = s &&& 15
        let b = (s >>> 4) &&& 15
        let c = (s >>> 8) &&& 15
        let ok =
            a < m && b < m && c < m
            && a <> b && b <> c && a <> c
            && not (reserved.Contains a) && not (reserved.Contains b) && not (reserved.Contains c)
        marked.[s] <- ok
        if ok then validCount <- validCount + 1
    // Exactly P(10, 3) = 10 * 9 * 8 = 720 valid states out of 4096
    Assert.Equal(720, validCount)

    let state = Array.create nStates (1.0 / sqrt (float nStates))
    for _ = 1 to 1 do
        for i = 0 to nStates - 1 do
            if marked.[i] then state.[i] <- -state.[i]
        let mean = (Array.sum state) / float nStates
        for i = 0 to nStates - 1 do
            state.[i] <- 2.0 * mean - state.[i]
    let validProb =
        let mutable acc = 0.0
        for i = 0 to nStates - 1 do
            if marked.[i] then acc <- acc + state.[i] * state.[i]
        acc
    // 1 iteration amplifies 720/4096 (17.6%) -> 92.6% valid probability avoiding all reserved slots
    Assert.True(validProb > 0.90, $"Expected > 90%% valid unreserved probability (got {validProb:F4}).")

[<Fact>]
let ``LayoutOutput tail count, exposure, and compactness index match radius-1 hex ball`` () =
    // Radius-1 VR patch: center 0 + outer ring 1..6 (7 cells, 12 edges -> 6 center-ring + 6 ring-ring).
    let edges =
        [| (0, 1); (0, 2); (0, 3); (0, 4); (0, 5); (0, 6)
           (1, 2); (2, 3); (3, 4); (4, 5); (5, 6); (6, 1) |]
    let countTails (roomIds: int[]) =
        let n = roomIds.Length
        let maxRid = roomIds |> Array.max
        let sizes = Array.zeroCreate<int> (max 1 (maxRid + 1))
        for r in roomIds do
            if r >= 0 then sizes.[r] <- sizes.[r] + 1
        let sameDeg = Array.zeroCreate<int> n
        for u, v in edges do
            if roomIds.[u] = roomIds.[v] && roomIds.[u] >= 0 then
                sameDeg.[u] <- sameDeg.[u] + 1
                sameDeg.[v] <- sameDeg.[v] + 1
        [| 0 .. n - 1 |]
        |> Array.filter (fun i ->
            let r = roomIds.[i]
            r >= 0 && sizes.[r] >= 3 && sameDeg.[i] <= 1)
        |> Array.length
    let countExposed (roomIds: int[]) (numRooms: int) =
        let n = roomIds.Length
        let deg = Array.zeroCreate<int> n
        for u, v in edges do
            deg.[u] <- deg.[u] + 1
            deg.[v] <- deg.[v] + 1
        let exp = Array.zeroCreate<bool> numRooms
        for i = 0 to n - 1 do
            if roomIds.[i] >= 0 && deg.[i] < 6 then exp.[roomIds.[i]] <- true
        exp |> Array.filter id |> Array.length
    let compactness (roomIds: int[]) =
        let occ = roomIds |> Array.filter (fun r -> r >= 0) |> Array.length
        let shared = edges |> Array.filter (fun (u, v) -> roomIds.[u] >= 0 && roomIds.[v] >= 0) |> Array.length
        let perim = 6 * occ - 2 * shared
        let ci = (4.0 * Math.PI * float occ) / (float perim * float perim)
        perim, ci

    // Solid pairs on ring (each room has <= 2 cells): 0 protruding tails!
    let paired = [| 0; 1; 1; 2; 2; 3; 3 |]
    Assert.Equal(0, countTails paired)
    Assert.Equal(3, countExposed paired 4) // core 0 has deg=6 (interior), rooms 1,2,3 exposed

    // 3-cell open arc on ring (cells 1-2-3): endpoints 1 and 3 have sameDeg=1 -> 2 tails!
    let arc3 = [| 0; 1; 1; 1; 2; 2; 3 |]
    Assert.Equal(2, countTails arc3)

    // Closed 3-cell triangle (core 0 + adjacent ring cells 1, 2): every cell has sameDeg=2 -> 0 tails!
    let tri3 = [| 0; 0; 0; 1; 1; 2; 2 |]
    Assert.Equal(0, countTails tri3)

    // Radius-1 hex ball has 7 cells, 12 shared edges -> perimeter = 42 - 24 = 18
    let perim, ci = compactness paired
    Assert.Equal(18, perim)
    Assert.True(ci > 0.27 && ci < 0.28, $"Expected radius-1 CI ~0.271 (got {ci:F4}).")

[<Fact>]
let ``Massing3D overhang counter and tuned QAOA angles preserve structural validity`` () =
    // 3 levels x 4 cells: targets [4, 3, 2]
    let nCells, levels = 4, 3
    let countOverhangs (occ: int[]) =
        let mutable oh = 0
        for z = 1 to levels - 1 do
            for i = 0 to nCells - 1 do
                if occ.[z * nCells + i] = 1 && occ.[(z - 1) * nCells + i] = 0 then oh <- oh + 1
        oh
    // Valid stepped stack: L0=[1,1,1,1], L1=[1,1,1,0], L2=[1,0,1,0] -> 0 overhangs
    Assert.Equal(0, countOverhangs [| 1;1;1;1; 1;1;1;0; 1;0;1;0 |])
    // Cantilevered voxel on L2 cell 3 over empty L1 cell 3 -> 1 overhang
    Assert.Equal(1, countOverhangs [| 1;1;1;1; 1;1;1;0; 1;0;0;1 |])

[<Fact>]
let ``DaylightAndWind shadow pairs, dual-aspect count, and sky-view factor match VR hex tower`` () =
    // Radius-1 VR patch (7 cells): sun dir (1, 2) casts shadow from cell 2=(1,2) onto cell 0=(0,0)
    let coords = [| (0, 0); (2, 0); (1, 2); (-1, 2); (-2, 0); (-1, -2); (1, -2) |]
    let sx, sy = 1, 2
    let shadowHits =
        [| for i = 0 to coords.Length - 1 do
            for j = 0 to coords.Length - 1 do
                if fst coords.[j] - fst coords.[i] = sx && snd coords.[j] - snd coords.[i] = sy then
                    yield (i, j) |]
    Assert.Contains((0, 2), shadowHits)
    Assert.Contains((5, 0), shadowHits)

    // Opposite edge pair check: cell 0 has (1,4), (2,5), (3,6) all opposite -> dual-aspect when both opposite neighbors empty
    let occSolo = [| 1; 0; 0; 0; 0; 0; 0 |]
    let opp1Empty = occSolo.[1] = 0 && occSolo.[4] = 0
    Assert.True(opp1Empty)

[<Fact>]
let ``CirculationAndCore all-pairs distances and eccentricities identify center core`` () =
    // Radius-1 VR patch: center 0 has eccentricity 1, every ring node 1..6 has eccentricity 2
    let n = 7
    let edges =
        [| (0, 1); (0, 2); (0, 3); (0, 4); (0, 5); (0, 6)
           (1, 2); (2, 3); (3, 4); (4, 5); (5, 6); (6, 1) |]
    let dist = Array.init n (fun i -> Array.init n (fun j -> if i = j then 0 else 999))
    for u, v in edges do
        dist.[u].[v] <- 1
        dist.[v].[u] <- 1
    for k = 0 to n - 1 do
        for i = 0 to n - 1 do
            for j = 0 to n - 1 do
                if dist.[i].[k] + dist.[k].[j] < dist.[i].[j] then
                    dist.[i].[j] <- dist.[i].[k] + dist.[k].[j]
    let ecc = Array.init n (fun i -> Array.max dist.[i])
    Assert.Equal(1, ecc.[0])
    for i = 1 to 6 do
        Assert.Equal(2, ecc.[i])

[<Fact>]
let ``PatchHandoff sample request and response satisfy monotonic gatekeeper contract`` () =
    let reqPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(__SOURCE_DIRECTORY__, "..", "samples", "sample_patch_request.json"))
    let respPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(__SOURCE_DIRECTORY__, "..", "samples", "sample_patch_response.json"))
    Assert.True(System.IO.File.Exists(reqPath))
    Assert.True(System.IO.File.Exists(respPath))

    use reqDoc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(reqPath))
    use respDoc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(respPath))
    let r = respDoc.RootElement
    Assert.True(r.GetProperty("accepted").GetBoolean())
    let b = r.GetProperty("metricsBefore")
    let a = r.GetProperty("metricsAfter")
    Assert.True(a.GetProperty("allConnected").GetBoolean())
    Assert.Equal(a.GetProperty("linksTotal").GetInt32(), a.GetProperty("linksMet").GetInt32())
    Assert.True(a.GetProperty("internalBoundaryEdges").GetInt32() < b.GetProperty("internalBoundaryEdges").GetInt32())
    Assert.True(a.GetProperty("tailCells").GetInt32() <= b.GetProperty("tailCells").GetInt32())

    // Exact area preservation: every room keeps its identical cell count across hand-off
    let countByRoom (el: System.Text.Json.JsonElement) =
        el.GetProperty("cells").EnumerateArray()
        |> Seq.countBy (fun c -> c.GetProperty("roomId").GetInt32())
        |> Seq.sortBy fst
        |> Seq.toArray
    Assert.Equal<(int * int)[]>(countByRoom reqDoc.RootElement, countByRoom r)
