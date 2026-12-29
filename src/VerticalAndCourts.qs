namespace Hyquan.Quantum {
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Models two additional Hywe spatial problems directly on integer Hygrid patches:
    ///   1. Multi-level vertical core/stair alignment (L0 <-> L1) via ferromagnetic Rzz coupling.
    ///   2. Lightwell / courtyard placement via antiferromagnetic (max-cut) XY-mixer QAOA,
    ///      maximizing exposed court-to-room boundary edges for a fixed courtyard cell count.

    // --- 1. Multi-Level Vertical Core Alignment (L0 <-> L1) ---

    /// Rewards stacking vertical circulation/core cells at identical (x, y) indices across L0 and L1:
    ///   -weight * sum_i (x_i^(0) * x_i^(1))
    /// Uses pure Rz + Rzz rotations (zero ancillas).
    operation ApplyVerticalAlignmentCost(
        lower : Qubit[],
        upper : Qubit[],
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        let theta = 0.25 * gamma * weight;
        for i in 0 .. Length(lower) - 1 {
            Rz(2.0 * theta, lower[i]);
            Rz(2.0 * theta, upper[i]);
            Rzz(-2.0 * theta, lower[i], upper[i]);
        }
    }

    /// Two-layer radius-1 vertical alignment QAOA (7 cells/layer * 2 layers = 14 qubits, zero ancillas).
    /// Each layer uses Dicke + XY-mixer so both L0 and L1 cores keep exact area = 2 cells while aligning.
    operation SampleVerticalCoreAlignment7() : (PointyCoord[], PointyCoord[]) {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let n = Length(coords);
        use lower = Qubit[n];
        use upper = Qubit[n];

        PrepareDickeState(lower, 2);
        PrepareDickeState(upper, 2);

        let gammas = [0.45, 0.35];
        let betas = [0.25, 0.15];
        for layer in 0 .. Length(gammas) - 1 {
            let g = gammas[layer];
            let b = betas[layer];
            ApplyCompactnessCost(lower, edges, g, 1.0);
            ApplyCompactnessCost(upper, edges, g, 1.0);
            ApplyVerticalAlignmentCost(lower, upper, g, 2.0);
            ApplyXYMixer(lower, edges, b);
            ApplyXYMixer(upper, edges, b);
        }

        let lowerBits = MResetEachZ(lower);
        let upperBits = MResetEachZ(upper);
        return (DecodePointySelection(patch, lowerBits), DecodePointySelection(patch, upperBits));
    }

    // --- 2. Lightwell / Courtyard Placement (Antiferromagnetic Max-Cut with Fixed Court Size) ---

    /// Rewards edges bridging a courtyard void cell (|1⟩) and a solid room cell (|0⟩):
    ///   -weight * sum_{(u,v) in E} (x_u + x_v - 2 x_u x_v) = const - (weight/2) * sum_{(u,v)} (1 - Z_u Z_v)
    /// Exact opposite sign of ApplyCompactnessCost: spreads daylighting edges instead of clumping.
    operation ApplyCourtyardCutCost(
        qs : Qubit[],
        edges : (Int, Int)[],
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        let theta = 0.5 * gamma * weight;
        for (u, v) in edges {
            Rzz(2.0 * theta, qs[u], qs[v]);
        }
    }

    /// Places `target` courtyard void cells on a radius-2 Hygrid patch (19 qubits) via exact-area
    /// Dicke + XY-mixer QAOA maximizing court-to-room daylighting edges (zero ancillas).
    operation SampleCourtyardPlacement19() : PointyCoord[] {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        use qs = Qubit[Length(coords)];

        PrepareDickeState(qs, 2);
        let gammas = [0.40, 0.30];
        let betas = [0.20, 0.15];
        for layer in 0 .. Length(gammas) - 1 {
            ApplyCourtyardCutCost(qs, edges, gammas[layer], 1.0);
            ApplyXYMixer(qs, edges, betas[layer]);
        }

        let bits = MResetEachZ(qs);
        return DecodePointySelection(patch, bits);
    }
}
