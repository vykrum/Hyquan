namespace Hyquan.Quantum {
    open Microsoft.Quantum.Canon;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Math;
    open Microsoft.Quantum.Measurement;

    /// Materializes a 2-cell sibling coxel onto a 6-site ring register `occ`:
    /// - `base` (2 qubits) selects starting ring index 0..3 around the parent.
    /// - `stepDir` (1 qubit) selects the second cell: +1 (CW) if 0, or -1 (CCW) if 1.
    /// Note: Because `occ` starts in |0...0>, XORing distinct sites sets both to |1>.
    operation MaterializeRingSibling(
        base : Qubit[],
        stepDir : Qubit,
        occ : Qubit[]
    ) : Unit is Adj + Ctl {
        let nSites = Length(occ);
        for b in 0 .. 3 {
            // Mark the chosen base site on the ring.
            ApplyOnInt(b, X, base, occ[b]);

            // Mark the adjacent second site conditioned on (base == b, stepDir).
            // In little-endian `base + [stepDir]`, `stepDir == 1` adds 4 to `b`.
            let cwSite = (b + 1) % nSites;
            let ccwSite = (b + nSites - 1) % nSites;
            ApplyOnInt(b + 4, X, base + [stepDir], occ[ccwSite]); // stepDir == 1 -> CCW
            within {
                X(stepDir);
            } apply {
                ApplyOnInt(b + 4, X, base + [stepDir], occ[cwSite]); // stepDir == 0 -> CW
            }
        }
    }

    /// Applies a phase penalty `angle` whenever both siblings claim the same ring site.
    /// Controlled-R1 applies exp(i * angle) exclusively to the |11> collision state.
    operation ApplyCollisionPenalty(
        occ1 : Qubit[],
        occ2 : Qubit[],
        angle : Double
    ) : Unit is Adj + Ctl {
        for k in 0 .. Length(occ1) - 1 {
            Controlled R1([occ1[k]], (angle, occ2[k]));
        }
    }

    /// Rewards sibling adjacency by applying a negative phase `-angle` whenever
    /// sibling 1 occupies site k and sibling 2 occupies an adjacent ring neighbor (k +/- 1).
    operation ApplyAdjacencyReward(
        occ1 : Qubit[],
        occ2 : Qubit[],
        angle : Double
    ) : Unit is Adj + Ctl {
        let nSites = Length(occ1);
        for k in 0 .. nSites - 1 {
            let next = (k + 1) % nSites;
            Controlled R1([occ1[k]], (-angle, occ2[next]));
            Controlled R1([occ2[k]], (-angle, occ1[next]));
        }
    }

    /// One QAOA layer over the 2-sibling ring problem:
    /// 1. `within`: materialize both siblings onto scratch lattice registers `occ1`, `occ2`.
    /// 2. `apply`: apply collision penalties and adjacency rewards as phases.
    /// 3. Uncompute `occ1`, `occ2` automatically before applying the Rx mixer.
    operation ApplySiblingQaoaLayer(
        base1 : Qubit[],
        dir1 : Qubit,
        base2 : Qubit[],
        dir2 : Qubit,
        gamma : Double,
        beta : Double
    ) : Unit {
        use occ1 = Qubit[6];
        use occ2 = Qubit[6];

        within {
            MaterializeRingSibling(base1, dir1, occ1);
            MaterializeRingSibling(base2, dir2, occ2);
        } apply {
            // Large positive phase on overlaps; smaller negative phase on desired adjacency.
            ApplyCollisionPenalty(occ1, occ2, 3.0 * gamma);
            ApplyAdjacencyReward(occ1, occ2, 0.8 * gamma);
        }

        let decisionQubits = base1 + [dir1] + base2 + [dir2];
        ApplyToEach(Rx(2.0 * beta, _), decisionQubits);
    }

    /// Decodes a sibling's (baseIndex, stepDir) into concrete (x, y) coordinates
    /// on the parent's 6-neighbor ring using the classical axioms in `Axioms.qs`.
    function DecodeRingSibling(sqn : Int, baseIdx : Int, stepDir : Int) : (Int, Int)[] {
        let ring = AdjacentHexels(sqn, 0, 0); // index 0 = parent, 1..6 = 6 neighbors
        let secondIdx = if stepDir == 0 { (baseIdx + 1) % 6 } else { (baseIdx + 5) % 6 };
        [ring[1 + baseIdx], ring[1 + secondIdx]]
    }

    /// Milestones 3 & 4: 2-sibling cluster QAOA on a 6-hexel ring around a parent (0, 0).
    /// Returns (sibling1Coords, sibling2Coords) for the given Q24 sequence index (0..23).
    @EntryPoint()
    operation SampleSiblingClusters() : ((Int, Int)[], (Int, Int)[]) {
        use base1 = Qubit[2];
        use dir1 = Qubit();
        use base2 = Qubit[2];
        use dir2 = Qubit();

        let decisionQubits = base1 + [dir1] + base2 + [dir2];
        ApplyToEach(H, decisionQubits);

        // Two QAOA layers with tuned angles (gamma, beta) (~88.5% optimal-pair probability).
        ApplySiblingQaoaLayer(base1, dir1, base2, dir2, 0.8903, 0.7652);
        ApplySiblingQaoaLayer(base1, dir1, base2, dir2, 0.8366, 0.4690);

        let b1 = MeasureInteger(base1);
        let d1 = MResetZ(dir1) == One ? 1 | 0;
        let b2 = MeasureInteger(base2);
        let d2 = MResetZ(dir2) == One ? 1 | 0;
        ResetAll(base1);
        ResetAll(base2);

        let sqn = 0; // VRCWEE
        return (DecodeRingSibling(sqn, b1, d1), DecodeRingSibling(sqn, b2, d2));
    }
}
