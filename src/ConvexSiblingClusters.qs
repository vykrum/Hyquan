namespace Hyquan.Quantum {
    open Microsoft.Quantum.Canon;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Materializes a 3-cell sibling coxel onto a 7-site 2-ring patch `occ[0..6]`
    /// anchored to parent (0, 0) under VRCWEE:
    /// - Inner ring (parent neighbors): 0=(2,0), 1=(1,-2), 2=(-1,-2), 3=(-2,0)
    /// - Outer ring (2nd-ring caps):    4=(3,-2), 5=(0,-4), 6=(-3,-2)
    ///
    /// Decision encoding:
    /// - `base` (2 qubits, 0..2 valid, 3 maps to 2): starting inner-ring anchor
    /// - `isChain` (1 qubit): 0 = compact triangle (3 internal edges),
    ///                        1 = elongated 3-cell chain (2 internal edges)
    operation MaterializeThreeCellSibling(
        base : Qubit[],
        isChain : Qubit,
        occ : Qubit[]
    ) : Unit is Adj + Ctl {
        // Every valid 3-cell cluster starts with two adjacent inner-ring cells:
        // base 0 -> {0,1}, base 1 -> {1,2}, base 2 or 3 -> {2,3}.
        let pairs = [(0, 1), (1, 2), (2, 3), (2, 3)];
        let outerCaps = [4, 5, 6, 6];
        let chainExts = [2, 3, 1, 1];

        for b in 0 .. 3 {
            let (s0, s1) = pairs[b];
            ApplyOnInt(b, X, base, occ[s0]);
            ApplyOnInt(b, X, base, occ[s1]);

            // 3rd cell: outer cap when isChain == 0 (compact triangle),
            // or inner-ring extension when isChain == 1 (elongated chain).
            ApplyOnInt(b + 4, X, base + [isChain], occ[chainExts[b]]);
            within {
                X(isChain);
            } apply {
                ApplyOnInt(b + 4, X, base + [isChain], occ[outerCaps[b]]);
            }
        }
    }

    /// Rewards compact/convex 3-cell triangles (`isChain == 0`) with a negative phase `-angle`.
    operation ApplyConvexityReward(isChain : Qubit, angle : Double) : Unit is Adj + Ctl {
        within {
            X(isChain);
        } apply {
            R1(-angle, isChain);
        }
    }

    /// One QAOA layer for two 3-cell siblings on the 7-site 2-ring patch:
    /// optimizes simultaneously for non-overlap, sibling adjacency, and shape convexity.
    operation ApplyConvexSiblingQaoaLayer(
        base1 : Qubit[],
        chain1 : Qubit,
        base2 : Qubit[],
        chain2 : Qubit,
        gamma : Double,
        beta : Double
    ) : Unit {
        use occ1 = Qubit[7];
        use occ2 = Qubit[7];

        within {
            MaterializeThreeCellSibling(base1, chain1, occ1);
            MaterializeThreeCellSibling(base2, chain2, occ2);
        } apply {
            // 1. Collision penalty across all 7 sites
            ApplyCollisionPenalty(occ1, occ2, 3.5 * gamma);

            // 2. Sibling adjacency reward along inner-ring neighbors (0-1, 1-2, 2-3)
            for k in 0 .. 2 {
                Controlled R1([occ1[k]], (-0.8 * gamma, occ2[k + 1]));
                Controlled R1([occ2[k]], (-0.8 * gamma, occ1[k + 1]));
            }

            // 3. Shape convexity reward (prefer 3-edge triangles over 2-edge chains)
            ApplyConvexityReward(chain1, 1.2 * gamma);
            ApplyConvexityReward(chain2, 1.2 * gamma);
        }

        let decisionQubits = base1 + [chain1] + base2 + [chain2];
        ApplyToEach(Rx(2.0 * beta, _), decisionQubits);
    }

    /// Decodes a 3-cell sibling into VRCWEE (x, y) coordinates on the 2-ring patch.
    function DecodeThreeCellSibling(baseIdx : Int, isChain : Int) : (Int, Int)[] {
        let patch = [(2,0), (1,-2), (-1,-2), (-2,0), (3,-2), (0,-4), (-3,-2)];
        let pairs = [(0, 1), (1, 2), (2, 3), (2, 3)];
        let outerCaps = [4, 5, 6, 6];
        let chainExts = [2, 3, 1, 1];
        let (s0, s1) = pairs[baseIdx];
        let s2 = if isChain == 0 { outerCaps[baseIdx] } else { chainExts[baseIdx] };
        [patch[s0], patch[s1], patch[s2]]
    }

    /// Refined 2-ring 3-cell sibling cluster QAOA (20 qubits total).
    /// Returns (sibling1Coords, sibling2Coords) anchored around parent (0, 0).
    operation SampleConvexSiblingClusters() : ((Int, Int)[], (Int, Int)[]) {
        use base1 = Qubit[2];
        use chain1 = Qubit();
        use base2 = Qubit[2];
        use chain2 = Qubit();

        let decisionQubits = base1 + [chain1] + base2 + [chain2];
        ApplyToEach(H, decisionQubits);

        // Two QAOA layers with tuned angles (gamma, beta) (~41.2% vs 3.1% uniform baseline).
        ApplyConvexSiblingQaoaLayer(base1, chain1, base2, chain2, 2.1628, 0.7128);
        ApplyConvexSiblingQaoaLayer(base1, chain1, base2, chain2, 0.3036, 0.3015);

        let b1 = MeasureInteger(base1);
        let c1 = MResetZ(chain1) == One ? 1 | 0;
        let b2 = MeasureInteger(base2);
        let c2 = MResetZ(chain2) == One ? 1 | 0;
        ResetAll(base1);
        ResetAll(base2);

        return (DecodeThreeCellSibling(b1, c1), DecodeThreeCellSibling(b2, c2));
    }
}
