namespace Hyquan.Quantum {
    open Microsoft.Quantum.Canon;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Prepares a uniform superposition over 3 direction qubits (8 basis states:
    /// 0..5 map to the 6 hexel ring neighbors; 6..7 represent "stay / no-op").
    operation PrepareSixDirections(dir : Qubit[]) : Unit is Adj + Ctl {
        ApplyToEachCA(H, dir);
    }

    /// Marks the target lattice cell corresponding to a 3-bit direction choice
    /// on an 8-cell patch register (0..5 = 6 neighbors, 6..7 = center/stay).
    operation ApplyStepToPatch(dir : Qubit[], patch : Qubit[]) : Unit is Adj + Ctl {
        for idx in 0 .. Length(patch) - 1 {
            ApplyOnInt(idx, X, dir, patch[idx]);
        }
    }
    
    /// Milestone 2: Single-step quantum walk over a 1-hexel neighborhood.
    /// Demonstrates superposition over direction choices, controlled patch update,
    /// and measurement collapse into one concrete hexel occupation state.
    operation SampleSingleStepWalk() : (Int, Result[]) {
        use dir = Qubit[3];
        use patch = Qubit[8];

        PrepareSixDirections(dir);
        ApplyStepToPatch(dir, patch);

        let dirOutcome = MeasureInteger(dir);
        let patchOutcome = MeasureEachZ(patch);
        ResetAll(dir);
        ResetAll(patch);
        return (dirOutcome, patchOutcome);
    }
}
