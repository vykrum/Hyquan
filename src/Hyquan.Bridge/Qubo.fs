namespace Hyquan.Bridge

open System

/// <summary>
/// Quadratic Unconstrained Binary Optimization (QUBO) problem:
/// minimize E(x) = Offset + sum_i Q[i,i] x_i + sum_{i &lt; j} Q[i,j] x_i x_j, x_i in {0, 1}.
/// </summary>
type QuboProblem =
    { Size: int
      Weights: float[,]
      Offset: float }

/// <summary>
/// Classical evaluation, exact brute-force, and simulated annealing solvers for QUBO problems.
/// </summary>
module Qubo =
    /// <summary>
    /// Creates an empty QUBO problem of the given variable count.
    /// </summary>
    let create (size: int) (offset: float) : QuboProblem =
        if size <= 0 then
            invalidArg (nameof size) "QUBO size must be positive."
        { Size = size
          Weights = Array2D.zeroCreate size size
          Offset = offset }

    /// <summary>
    /// Adds a linear weight to variable i.
    /// </summary>
    let addLinear (i: int) (weight: float) (qubo: QuboProblem) =
        qubo.Weights.[i, i] <- qubo.Weights.[i, i] + weight

    /// <summary>
    /// Adds a quadratic coupling weight between variables i and j (stored upper-triangularly).
    /// </summary>
    let addQuadratic (i: int) (j: int) (weight: float) (qubo: QuboProblem) =
        if i = j then
            addLinear i weight qubo
        else
            let a, b = if i < j then i, j else j, i
            qubo.Weights.[a, b] <- qubo.Weights.[a, b] + weight

    /// <summary>
    /// Evaluates the QUBO energy for a bitmask where bit i corresponds to variable i.
    /// </summary>
    let evaluateMask (qubo: QuboProblem) (mask: int) : float =
        let mutable energy = qubo.Offset
        for i in 0 .. qubo.Size - 1 do
            if ((mask >>> i) &&& 1) = 1 then
                energy <- energy + qubo.Weights.[i, i]
                for j in i + 1 .. qubo.Size - 1 do
                    if ((mask >>> j) &&& 1) = 1 then
                        energy <- energy + qubo.Weights.[i, j]
        energy

    /// <summary>
    /// Evaluates the QUBO energy for an explicit 0/1 bit array.
    /// </summary>
    let evaluateBits (qubo: QuboProblem) (bits: int[]) : float =
        if bits.Length <> qubo.Size then
            invalidArg (nameof bits) "Bit array length must match QUBO size."
        let mutable energy = qubo.Offset
        for i in 0 .. qubo.Size - 1 do
            if bits.[i] <> 0 then
                energy <- energy + qubo.Weights.[i, i]
                for j in i + 1 .. qubo.Size - 1 do
                    if bits.[j] <> 0 then
                        energy <- energy + qubo.Weights.[i, j]
        energy

    /// <summary>
    /// Precomputes energies for all 2^n computational basis states (n <= 20).
    /// </summary>
    let allEnergies (qubo: QuboProblem) : float[] =
        if qubo.Size > 20 then
            invalidArg (nameof qubo) "Exact enumeration supports at most 20 variables."
        let nStates = 1 <<< qubo.Size
        Array.init nStates (evaluateMask qubo)

    /// <summary>
    /// Returns the top-k lowest-energy bitmasks via exact brute-force enumeration (n <= 20).
    /// </summary>
    let solveBruteForce (topK: int) (qubo: QuboProblem) : (int * float)[] =
        let energies = allEnergies qubo
        energies
        |> Array.mapi (fun mask e -> mask, e)
        |> Array.sortBy snd
        |> Array.truncate (max 1 topK)

    /// <summary>
    /// Solves a QUBO problem using classical simulated annealing and returns (bestBits, bestEnergy).
    /// </summary>
    let solveSimulatedAnnealing (steps: int) (seed: int) (qubo: QuboProblem) : int[] * float =
        let rng = Random(seed)
        let current = Array.init qubo.Size (fun _ -> rng.Next(2))
        let mutable currentE = evaluateBits qubo current
        let best = Array.copy current
        let mutable bestE = currentE

        let tStart = 10.0
        let tEnd = 0.01
        let totalSteps = max 1 steps

        for step in 0 .. totalSteps - 1 do
            let progress = float step / float totalSteps
            let temp = tStart * Math.Pow(tEnd / tStart, progress)
            let flipIdx = rng.Next(qubo.Size)
            current.[flipIdx] <- 1 - current.[flipIdx]
            let nextE = evaluateBits qubo current
            let delta = nextE - currentE

            if delta <= 0.0 || rng.NextDouble() < Math.Exp(-delta / temp) then
                currentE <- nextE
                if currentE < bestE then
                    bestE <- currentE
                    Array.blit current 0 best 0 qubo.Size
            else
                current.[flipIdx] <- 1 - current.[flipIdx]

        best, bestE
