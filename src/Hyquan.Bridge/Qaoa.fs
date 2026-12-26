namespace Hyquan.Bridge

open System
open System.Numerics

/// <summary>
/// Summary of a QAOA statevector simulation run.
/// </summary>
type QaoaResult =
    { Layers: int
      BestGammas: float[]
      BestBetas: float[]
      ExpectedEnergy: float
      TopSamples: (int * float * float)[] }

/// <summary>
/// Pure-F# statevector simulator for QAOA over QUBO Hamiltonians.
/// </summary>
module Qaoa =
    /// <summary>
    /// Applies the diagonal cost unitary exp(-i * gamma * E(x)) to the statevector.
    /// </summary>
    let applyCostUnitary (energies: float[]) (gamma: float) (state: Complex[]) =
        for m in 0 .. state.Length - 1 do
            let angle = -gamma * energies.[m]
            let phase = Complex(Math.Cos(angle), Math.Sin(angle))
            state.[m] <- state.[m] * phase

    /// <summary>
    /// Applies the transverse-field mixer unitary prod_q Rx(2 * beta) to the statevector.
    /// </summary>
    let applyMixerUnitary (numQubits: int) (beta: float) (state: Complex[]) =
        let c = Math.Cos(beta)
        let s = Complex(0.0, -Math.Sin(beta))
        let nStates = state.Length
        for q in 0 .. numQubits - 1 do
            let bit = 1 <<< q
            let step = bit <<< 1
            let mutable baseIdx = 0
            while baseIdx < nStates do
                for offset in 0 .. bit - 1 do
                    let i0 = baseIdx + offset
                    let i1 = i0 + bit
                    let a0 = state.[i0]
                    let a1 = state.[i1]
                    state.[i0] <- Complex(c, 0.0) * a0 + s * a1
                    state.[i1] <- s * a0 + Complex(c, 0.0) * a1
                baseIdx <- baseIdx + step

    /// <summary>
    /// Evaluates the QAOA circuit for given (gammas, betas) and returns (finalState, expectedEnergy).
    /// </summary>
    let evaluateCircuit (numQubits: int) (energies: float[]) (gammas: float[]) (betas: float[]) : Complex[] * float =
        if gammas.Length <> betas.Length then
            invalidArg (nameof betas) "gammas and betas must have the same length."
        let nStates = 1 <<< numQubits
        let amp = 1.0 / Math.Sqrt(float nStates)
        let state = Array.create nStates (Complex(amp, 0.0))

        for p in 0 .. gammas.Length - 1 do
            applyCostUnitary energies gammas.[p] state
            applyMixerUnitary numQubits betas.[p] state

        let mutable expected = 0.0
        for m in 0 .. nStates - 1 do
            let mag2 = state.[m].Real * state.[m].Real + state.[m].Imaginary * state.[m].Imaginary
            expected <- expected + mag2 * energies.[m]

        state, expected

    /// <summary>
    /// Optimizes QAOA angles using a simple multi-scale coordinate search on the statevector simulator.
    /// </summary>
    let optimize (layers: int) (restarts: int) (seed: int) (topK: int) (qubo: QuboProblem) : QaoaResult =
        if layers <= 0 then
            invalidArg (nameof layers) "layers must be positive."
        let energies = Qubo.allEnergies qubo
        let maxAbsEnergy =
            energies
            |> Array.fold (fun acc e -> max acc (abs e)) 1.0
        let gammaScale = 1.0 / maxAbsEnergy
        let rng = Random(seed)

        let mutable bestGammas = Array.zeroCreate layers
        let mutable bestBetas = Array.zeroCreate layers
        let mutable bestExpected = Double.PositiveInfinity

        let eval g b =
            let _, expVal = evaluateCircuit qubo.Size energies g b
            expVal

        for _ in 1 .. max 1 restarts do
            let gammas = Array.init layers (fun _ -> rng.NextDouble() * Math.PI * gammaScale)
            let betas = Array.init layers (fun _ -> rng.NextDouble() * (Math.PI * 0.5))
            let mutable current = eval gammas betas

            for stepSize in [ 0.4; 0.15; 0.05; 0.015 ] do
                let gStep = stepSize * gammaScale
                let mutable improved = true
                let mutable sweeps = 0
                while improved && sweeps < 6 do
                    improved <- false
                    sweeps <- sweeps + 1
                    for p in 0 .. layers - 1 do
                        for delta in [ -gStep; gStep ] do
                            let origG = gammas.[p]
                            gammas.[p] <- origG + delta
                            let candidate = eval gammas betas
                            if candidate < current then
                                current <- candidate
                                improved <- true
                            else
                                gammas.[p] <- origG

                        for delta in [ -stepSize; stepSize ] do
                            let origB = betas.[p]
                            betas.[p] <- origB + delta
                            let candidate = eval gammas betas
                            if candidate < current then
                                current <- candidate
                                improved <- true
                            else
                                betas.[p] <- origB

            if current < bestExpected then
                bestExpected <- current
                bestGammas <- Array.copy gammas
                bestBetas <- Array.copy betas

        let finalState, expected = evaluateCircuit qubo.Size energies bestGammas bestBetas
        let topSamples =
            finalState
            |> Array.mapi (fun mask amp ->
                let prob = amp.Real * amp.Real + amp.Imaginary * amp.Imaginary
                mask, prob, energies.[mask])
            |> Array.sortByDescending (fun (_, prob, _) -> prob)
            |> Array.truncate (max 1 topK)

        { Layers = layers
          BestGammas = bestGammas
          BestBetas = bestBetas
          ExpectedEnergy = expected
          TopSamples = topSamples }
