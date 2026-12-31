namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Canon;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Materializes a 2-cell sibling onto a 4-site arc register `occ[0..3]`
    /// conditioned on a 2-qubit `sqnChoice` (0..3) selecting from 4 Q24 sequences:
    /// - choice 0 -> site 0 & 1 (e.g. VRCWEE-style CW pair)
    /// - choice 1 -> site 1 & 2
    /// - choice 2 -> site 2 & 3
    /// - choice 3 -> site 3 & 0
    operation MaterializeArcSibling(sqnChoice : Qubit[], occ : Qubit[]) : Unit is Adj + Ctl {
        let nSites = Length(occ);
        for c in 0 .. 3 {
            ApplyOnInt(c, X, sqnChoice, occ[c % nSites]);
            ApplyOnInt(c, X, sqnChoice, occ[(c + 1) % nSites]);
        }
    }

    /// Marks `target` as |1> if ANY qubit in `bits` is |1> (logical OR).
    operation ApplyOr(bits : Qubit[], target : Qubit) : Unit is Adj + Ctl {
        within {
            ApplyToEachCA(X, bits);
        } apply {
            X(target);
            Controlled X(bits, target);
        }
    }

    /// Grover phase-flip oracle: flips the phase by -1 iff the two siblings
    /// have ZERO overlapping sites on the 4-site arc.
    operation ApplyCollisionFreeOracle(
        sqn1 : Qubit[],
        sqn2 : Qubit[],
        occ1 : Qubit[],
        occ2 : Qubit[],
        col : Qubit[],
        hasCollision : Qubit
    ) : Unit is Adj + Ctl {
        within {
            MaterializeArcSibling(sqn1, occ1);
            MaterializeArcSibling(sqn2, occ2);
            for k in 0 .. Length(occ1) - 1 {
                CCNOT(occ1[k], occ2[k], col[k]);
            }
            ApplyOr(col, hasCollision);
        } apply {
            // Flip phase when `hasCollision == 0` (no overlapping hexels).
            within {
                X(hasCollision);
            } apply {
                Z(hasCollision);
            }
        }
    }

    /// Standard Grover diffusion operator over `qubits`: reflects about |+...+>.
    operation ApplyDiffusion(qubits : Qubit[]) : Unit is Adj + Ctl {
        within {
            ApplyToEachCA(H, qubits);
            ApplyToEachCA(X, qubits);
        } apply {
            Controlled Z(Most(qubits), Tail(qubits));
        }
    }

    /// Maps the 2-bit choice (0..3) to a canonical Q24 sequence index in `Axioms.qs`
    /// and returns its decoded 2-hexel coordinates on the parent's ring.
    function DecodeArcSqnChoice(choice : Int) : (String, (Int, Int)[]) {
        let sqnTable = [0, 2, 4, 6]; // VRCWEE, VRCWSE, VRCWSW, VRCWWW
        let sqn = sqnTable[choice];
        let ring = AdjacentHexels(sqn, 0, 0);
        (SqnName(sqn), [ring[1], ring[2]])
    }

    /// Milestone 5: Amplitude amplification (Grover search) over 2-sibling Q24 choices.
    /// Finds collision-free sibling pairs on a 4-site arc in 17 qubits total.
    operation SampleSiblingGrover() : ((String, (Int, Int)[]), (String, (Int, Int)[])) {
        use sqn1 = Qubit[2];
        use sqn2 = Qubit[2];
        use occ1 = Qubit[4];
        use occ2 = Qubit[4];
        use col = Qubit[4];
        use hasCollision = Qubit();

        let decisionQubits = sqn1 + sqn2;
        ApplyToEach(H, decisionQubits);

        // With 4 valid collision-free states out of 16, 1 Grover iteration is optimal.
        ApplyCollisionFreeOracle(sqn1, sqn2, occ1, occ2, col, hasCollision);
        ApplyDiffusion(decisionQubits);

        let c1 = MeasureInteger(sqn1);
        let c2 = MeasureInteger(sqn2);
        ResetAll(sqn1);
        ResetAll(sqn2);

        return (DecodeArcSqnChoice(c1), DecodeArcSqnChoice(c2));
    }
}
