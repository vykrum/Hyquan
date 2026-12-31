namespace Hyquan.Quantum {
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Math;
    open Microsoft.Quantum.Measurement;

    /// Applies an anisotropic compactness cost over weighted edges (u, v, w):
    ///   -sum_{(u,v,w) in E} w * x_u * x_v
    /// where x_u = (1 - Z_u) / 2. Edges with weight 0.0 (e.g., Diag2 at stagger s = 1.0)
    /// are skipped to save gates.
    operation ApplyWeightedCompactnessCost(
        qs : Qubit[],
        weightedEdges : (Int, Int, Double)[],
        gamma : Double
    ) : Unit is Adj + Ctl {
        for (u, v, w) in weightedEdges {
            if w > 0.0 {
                let theta = 0.25 * gamma * w;
                Rz(2.0 * theta, qs[u]);
                Rz(2.0 * theta, qs[v]);
                Rzz(-2.0 * theta, qs[u], qs[v]);
            }
        }
    }

    /// Runs a Hamming-weight-preserving Dicke + XY-mixer QAOA with anisotropic edge weights.
    operation RunAnisotropicXYQaoa(
        edges : (Int, Int)[],
        weightedEdges : (Int, Int, Double)[],
        numCells : Int,
        target : Int,
        gammas : Double[],
        betas : Double[]
    ) : Result[] {
        use qs = Qubit[numCells];
        PrepareDickeState(qs, target);
        for layer in 0 .. Length(gammas) - 1 {
            ApplyWeightedCompactnessCost(qs, weightedEdges, gammas[layer]);
            ApplyXYMixer(qs, edges, betas[layer]);
        }
        return MResetEachZ(qs);
    }

    /// Pure Q# summary of a measured anisotropic cluster on a pointy-top (VR) patch.
    function ComputeAnisotropicBondScore(
        patch : PointyPatch,
        selected : PointyCoord[],
        stagger : Double
    ) : (Double, Int, Int, Int) {
        let (coords, edges) = patch!;
        let weighted = BuildAnisotropicPointyEdges(patch, stagger);
        mutable occupied = [false, size = Length(coords)];
        for sel in selected {
            let (sx, sy) = sel!;
            for i in 0 .. Length(coords) - 1 {
                let (cx, cy) = coords[i]!;
                if cx == sx and cy == sy {
                    occupied w/= i <- true;
                }
            }
        }

        mutable totalWeight = 0.0;
        mutable orthCount = 0;
        mutable diag1Count = 0;
        mutable diag2Count = 0;

        for idx in 0 .. Length(edges) - 1 {
            let (u, v, w) = weighted[idx];
            if occupied[u] and occupied[v] {
                totalWeight += w;
                let kind = ClassifyPointyEdge(coords[u], coords[v]);
                if kind == 0 {
                    orthCount += 1;
                } elif kind == 1 {
                    diag1Count += 1;
                } else {
                    diag2Count += 1;
                }
            }
        }
        return (totalWeight, orthCount, diag1Count, diag2Count);
    }

    /// Local runnable 7-cell VR patch choosing 4 modules at stagger s in [0.0, 1.0]:
    ///   s = 0.0 -> running-bond 2x2 block  (Orth 2.0, Diag1 1.0, Diag2 1.0)
    ///   s = 0.5 -> chiral half-staggered   (Orth 2.0, Diag1 1.5, Diag2 0.5)
    ///   s = 1.0 -> S/Z-tetromino           (Orth 2.0, Diag1 2.0, Diag2 0.0)
    operation SampleStaggeredSquareSweep7(stagger : Double) : (PointyCoord[], Double, Int, Int, Int) {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let weighted = BuildAnisotropicPointyEdges(patch, stagger);
        let bits = RunAnisotropicXYQaoa(edges, weighted, Length(coords), 4, [-0.35, 0.70], [0.10, -0.10]);
        let selected = DecodePointySelection(patch, bits);
        let (totalWeight, orth, d1, d2) = ComputeAnisotropicBondScore(patch, selected, stagger);
        return (selected, totalWeight, orth, d1, d2);
    }

    /// Convenience entry point for the chiral half-staggered module (s = 0.5) on a 7-cell VR patch.
    operation SampleChiralStaggered7() : (PointyCoord[], Double, Int, Int, Int) {
        return SampleStaggeredSquareSweep7(0.5);
    }

    /// Resource-estimation entry point: 19-cell radius-2 VR patch choosing 10 modules at stagger s.
    operation EstimateStaggeredSquare19(stagger : Double) : PointyCoord[] {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        let weighted = BuildAnisotropicPointyEdges(patch, stagger);
        let bits = RunAnisotropicXYQaoa(edges, weighted, Length(coords), 10, [-0.35, 0.70], [0.10, -0.10]);
        return DecodePointySelection(patch, bits);
    }
}
