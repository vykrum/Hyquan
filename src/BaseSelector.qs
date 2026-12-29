namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Computes cyclic perimeter distance between two indices on a ring of size `boundarySize`.
    function CyclicPerimeterDistance(a : Int, b : Int, boundarySize : Int) : Int {
        let diff = if a >= b { a - b } else { b - a };
        let wrap = boundarySize - diff;
        if diff < wrap { diff } else { wrap }
    }

    /// Flips `flag` if and only if two equal-length registers encode distinct integers.
    /// Uses O(w) CNOTs and one multi-controlled X (purely reversible via within/apply).
    operation ApplyRegistersDistinct(regA : Qubit[], regB : Qubit[], flag : Qubit) : Unit is Adj + Ctl {
        let w = Length(regA);
        use diff = Qubit[w];
        within {
            for i in 0 .. w - 1 {
                CNOT(regA[i], diff[i]);
                CNOT(regB[i], diff[i]);
            }
            ApplyToEachCA(X, diff);
        } apply {
            // `flag` starts |0⟩: flip to |1⟩ for distinct, then flip back if all diff bits were 0 (equal).
            X(flag);
            Controlled X(diff, flag);
        }
    }

    /// Flips `flag` if and only if `reg` encodes an integer strictly less than `boundarySize`.
    /// When `boundarySize == 2^w`, every state is valid and zero gates are emitted.
    operation ApplyInBoundsCheck(reg : Qubit[], boundarySize : Int, flag : Qubit) : Unit is Adj + Ctl {
        let maxStates = 1 <<< Length(reg);
        if boundarySize >= maxStates {
            X(flag);
        } else {
            // Mark valid first, then unmark the unused tail [boundarySize .. maxStates - 1].
            X(flag);
            for invalidVal in boundarySize .. maxStates - 1 {
                ApplyOnInt(invalidVal, X, reg, flag);
            }
        }
    }

    /// Flips `flag` if and only if two base registers satisfy cyclic distance >= `minGap`
    /// on a parent perimeter ring of size `boundarySize`.
    operation ApplyPairSeparationCheck(
        regA : Qubit[],
        regB : Qubit[],
        boundarySize : Int,
        minGap : Int,
        flag : Qubit
    ) : Unit is Adj + Ctl {
        if minGap <= 1 {
            ApplyRegistersDistinct(regA, regB, flag);
        } else {
            let w = Length(regA);
            let combined = regA + regB;
            let maxStates = 1 <<< w;
            // Mark valid first, then flip back every pair (a, b) that is too close.
            X(flag);
            for a in 0 .. boundarySize - 1 {
                for b in 0 .. boundarySize - 1 {
                    if a < maxStates and b < maxStates {
                        if CyclicPerimeterDistance(a, b, boundarySize) < minGap {
                            let packed = a + (b <<< w);
                            ApplyOnInt(packed, X, combined, flag);
                        }
                    }
                }
            }
        }
    }

    /// Phase oracle marking valid child base tuples (b_0, ..., b_{K-1}) where:
    ///   1. Every index is strictly within [0 .. boundarySize - 1].
    ///   2. Every pair of bases is distinct and separated by at least `minGap` perimeter cells.
    /// Uses `within / apply` so all ancilla check qubits are cleanly uncomputed.
    operation ApplyBaseSelectorOracle(
        regs : Qubit[][],
        boundarySize : Int,
        minGap : Int
    ) : Unit is Adj + Ctl {
        let k = Length(regs);
        let numPairs = (k * (k - 1)) / 2;
        use inBoundsFlags = Qubit[k];
        use pairFlags = Qubit[numPairs];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. k - 1 {
                ApplyInBoundsCheck(regs[i], boundarySize, inBoundsFlags[i]);
            }
            for i in 0 .. k - 1 {
                for j in i + 1 .. k - 1 {
                    let p = i * k - (i * (i + 1)) / 2 + (j - i - 1);
                    ApplyPairSeparationCheck(regs[i], regs[j], boundarySize, minGap, pairFlags[p]);
                }
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(inBoundsFlags + pairFlags, phaseTarget);
        }
    }

    /// Standard Grover diffusion operator reflecting about |s⟩ = H^{\otimes n}|0⟩.
    operation ApplyBaseGroverDiffusion(allQubits : Qubit[]) : Unit is Adj + Ctl {
        within {
            ApplyToEachCA(H, allQubits);
            ApplyToEachCA(X, allQubits);
        } apply {
            let last = Length(allQubits) - 1;
            let controls = allQubits[0 .. last - 1];
            Controlled Z(controls, allQubits[last]);
        }
    }

    /// Runs Grover search over K = `numBases` child base indices of `indexBits` qubits each
    /// (total qubits = K * ceil(log2(M)), logarithmic in parent perimeter size M).
    operation RunBaseSelectorGrover(
        numBases : Int,
        indexBits : Int,
        boundarySize : Int,
        minGap : Int,
        iterations : Int
    ) : Int[] {
        let totalQubits = numBases * indexBits;
        use allQubits = Qubit[totalQubits];
        let regs = Chunks(indexBits, allQubits);

        ApplyToEachCA(H, allQubits);
        for _ in 1 .. iterations {
            ApplyBaseSelectorOracle(regs, boundarySize, minGap);
            ApplyBaseGroverDiffusion(allQubits);
        }

        mutable chosen = [];
        for reg in regs {
            let bits = MResetEachZ(reg);
            chosen += [ResultArrayAsInt(bits)];
        }
        return chosen;
    }

    /// Local runnable prototype: 20-hexel parent (M = 13 perimeter cells), K = 3 children.
    /// Total search qubits: 3 * 4 = 12 qubits (2^12 = 4,096 states).
    operation SampleBaseSelectorSmall() : Int[] {
        return RunBaseSelectorGrover(3, 4, 13, 3, 2);
    }

    /// Resource-estimation entry point: large parent (M = 64 perimeter cells), K = 5 children.
    /// Classical space P(64, 5) ~ 9.1e8; quantum register: 5 * 6 = 30 qubits.
    /// Uses minGap = 1 (distinct check only) for shallow O(K^2 * w) reversible circuit depth.
    operation EstimateBaseSelectorMedium() : Int[] {
        return RunBaseSelectorGrover(5, 6, 64, 1, 1);
    }

    /// Resource-estimation entry point: very large parent (M = 128 perimeter cells), K = 6 children.
    /// Classical space P(128, 6) ~ 3.8e12; quantum register: 6 * 7 = 42 qubits.
    operation EstimateBaseSelectorLarge() : Int[] {
        return RunBaseSelectorGrover(6, 7, 128, 1, 1);
    }

    // --- O(w) Reversible Ripple-Borrow Comparator (replaces O(M^2) enumerated ApplyOnInt tables) ---

    /// Flips `flag` if and only if the unsigned little-endian register `reg` is strictly less than
    /// the classical constant `threshold`, using O(w) gates and w ancilla qubits (no ApplyOnInt loops).
    operation ApplyLessThanConst(reg : Qubit[], threshold : Int, flag : Qubit) : Unit is Adj + Ctl {
        let w = Length(reg);
        let maxStates = 1 <<< w;
        if threshold <= 0 {
            // Never less than 0.
        } elif threshold >= maxStates {
            X(flag);
        } else {
            use brw = Qubit[w + 1];
            within {
                for i in 0 .. w - 1 {
                    let tBit = (threshold >>> i) &&& 1;
                    // brw[i+1] = MAJ(~reg[i], tBit, brw[i])
                    if tBit == 1 {
                        // ~reg[i] & 1 ^ ~reg[i] & brw[i] ^ 1 & brw[i]
                        within { X(reg[i]); } apply {
                            CNOT(reg[i], brw[i + 1]);
                            CNOT(brw[i], brw[i + 1]);
                            CCNOT(reg[i], brw[i], brw[i + 1]);
                        }
                    } else {
                        // tBit == 0 -> brw[i+1] = ~reg[i] & brw[i]
                        within { X(reg[i]); } apply {
                            CCNOT(reg[i], brw[i], brw[i + 1]);
                        }
                    }
                }
            } apply {
                CNOT(brw[w], flag);
            }
        }
    }

    /// Flips `flag` if and only if unsigned little-endian `regA` < `regB`, using O(w) gates and w+1 ancillas.
    operation ApplyLessThanRegs(regA : Qubit[], regB : Qubit[], flag : Qubit) : Unit is Adj + Ctl {
        let w = Length(regA);
        use brw = Qubit[w + 1];
        within {
            for i in 0 .. w - 1 {
                // brw[i+1] = MAJ(~regA[i], regB[i], brw[i])
                within { X(regA[i]); } apply {
                    CCNOT(regA[i], regB[i], brw[i + 1]);
                    CCNOT(regA[i], brw[i], brw[i + 1]);
                    CCNOT(regB[i], brw[i], brw[i + 1]);
                }
            }
        } apply {
            CNOT(brw[w], flag);
        }
    }

    /// Phase oracle using O(w) arithmetic bounds checking (`ApplyLessThanConst`) and O(K^2 * w)
    /// distinctness checks — scales cleanly to non-power-of-two large parent boundaries M.
    operation ApplyArithmeticBaseOracle(
        regs : Qubit[][],
        boundarySize : Int
    ) : Unit is Adj + Ctl {
        let k = Length(regs);
        let numPairs = (k * (k - 1)) / 2;
        use inBoundsFlags = Qubit[k];
        use pairFlags = Qubit[numPairs];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. k - 1 {
                ApplyLessThanConst(regs[i], boundarySize, inBoundsFlags[i]);
            }
            for i in 0 .. k - 1 {
                for j in i + 1 .. k - 1 {
                    let p = i * k - (i * (i + 1)) / 2 + (j - i - 1);
                    ApplyRegistersDistinct(regs[i], regs[j], pairFlags[p]);
                }
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(inBoundsFlags + pairFlags, phaseTarget);
        }
    }

    /// Resource-estimation target: non-power-of-two parent boundary (M = 100, K = 5, 35 qubits)
    /// using O(w) arithmetic bounds checking instead of enumerating [100..127].
    operation EstimateBaseSelectorArithmetic100() : Int[] {
        let totalQubits = 5 * 7; // 35 qubits
        use allQubits = Qubit[totalQubits];
        let regs = Chunks(7, allQubits);
        ApplyToEachCA(H, allQubits);
        ApplyArithmeticBaseOracle(regs, 100);
        ApplyBaseGroverDiffusion(allQubits);
        mutable chosen = [];
        for reg in regs {
            let bits = MResetEachZ(reg);
            chosen += [ResultArrayAsInt(bits)];
        }
        return chosen;
    }

    // --- O(w) Arithmetic Cyclic Distance Check (replaces remaining O(M^2) ApplyOnInt loops) ---

    /// Computes diff = regA - regB (mod 2^w) into zero-initialized `diff` via O(w) ripple-borrow subtraction.
    operation ApplyRippleSub(regA : Qubit[], regB : Qubit[], diff : Qubit[]) : Unit is Adj + Ctl {
        let w = Length(regA);
        use brw = Qubit[w + 1];
        within {
            for i in 0 .. w - 1 {
                // brw[i+1] = MAJ(~regA[i], regB[i], brw[i])
                within { X(regA[i]); } apply {
                    CCNOT(regA[i], regB[i], brw[i + 1]);
                    CCNOT(regA[i], brw[i], brw[i + 1]);
                    CCNOT(regB[i], brw[i], brw[i + 1]);
                }
            }
        } apply {
            for i in 0 .. w - 1 {
                CNOT(regA[i], diff[i]);
                CNOT(regB[i], diff[i]);
                CNOT(brw[i], diff[i]);
            }
        }
    }

    /// Flips `flag` if and only if cyclic perimeter distance min(|a-b|, M-|a-b|) >= `minGap`
    /// using strictly O(w) gates and O(w) ancillas (zero enumerated ApplyOnInt loops).
    operation ApplyCyclicGapCheckArithmetic(
        regA : Qubit[],
        regB : Qubit[],
        boundarySize : Int,
        minGap : Int,
        flag : Qubit
    ) : Unit is Adj + Ctl {
        if minGap <= 1 {
            ApplyRegistersDistinct(regA, regB, flag);
        } else {
            let w = Length(regA);
            use lt = Qubit();
            use diff = Qubit[w];
            use tooClose = Qubit();
            use wrapOk = Qubit();

            within {
                ApplyLessThanRegs(regA, regB, lt);
                // Conditionally swap so regA >= regB, making diff = |a - b| >= 0.
                for i in 0 .. w - 1 {
                    Controlled SWAP([lt], (regA[i], regB[i]));
                }
                ApplyRippleSub(regA, regB, diff);
                // Valid iff not (diff < minGap) AND (diff < boundarySize - minGap + 1).
                ApplyLessThanConst(diff, minGap, tooClose);
                ApplyLessThanConst(diff, boundarySize - minGap + 1, wrapOk);
                X(tooClose);
            } apply {
                CCNOT(tooClose, wrapOk, flag);
            }
        }
    }

    /// Phase oracle using strictly O(w) arithmetic checks for bounds AND cyclic minGap separation.
    operation ApplyFullArithmeticBaseOracle(
        regs : Qubit[][],
        boundarySize : Int,
        minGap : Int
    ) : Unit is Adj + Ctl {
        let k = Length(regs);
        let numPairs = (k * (k - 1)) / 2;
        use inBoundsFlags = Qubit[k];
        use pairFlags = Qubit[numPairs];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. k - 1 {
                ApplyLessThanConst(regs[i], boundarySize, inBoundsFlags[i]);
            }
            for i in 0 .. k - 1 {
                for j in i + 1 .. k - 1 {
                    let p = i * k - (i * (i + 1)) / 2 + (j - i - 1);
                    ApplyCyclicGapCheckArithmetic(regs[i], regs[j], boundarySize, minGap, pairFlags[p]);
                }
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(inBoundsFlags + pairFlags, phaseTarget);
        }
    }

    /// Resource-estimation target: M = 12, K = 4, minGap = 2 (16 qubits, 1 iter) using strictly O(w)
    /// arithmetic bounds + cyclic distance checks (no ApplyOnInt lookup tables).
    operation EstimateBaseSelectorArithmeticGap16() : Int[] {
        let totalQubits = 4 * 4; // 16 qubits
        use allQubits = Qubit[totalQubits];
        let regs = Chunks(4, allQubits);
        ApplyToEachCA(H, allQubits);
        ApplyFullArithmeticBaseOracle(regs, 12, 2);
        ApplyBaseGroverDiffusion(allQubits);
        mutable chosen = [];
        for reg in regs {
            let bits = MResetEachZ(reg);
            chosen += [ResultArrayAsInt(bits)];
        }
        return chosen;
    }

    // --- Adjacency-Graph-Aware Base Selector (e.g. 4-edge ring [(0,1),(1,2),(2,3),(0,3)]) ---

    /// Flips `flag` if and only if two base registers encode distinct indices within cyclic
    /// perimeter distance <= `maxAdjDist` (so the corresponding child wedges can meet around the parent).
    operation ApplyPairAdjacencyCheck(
        regA : Qubit[],
        regB : Qubit[],
        boundarySize : Int,
        maxAdjDist : Int,
        flag : Qubit
    ) : Unit is Adj + Ctl {
        let w = Length(regA);
        let combined = regA + regB;
        let maxStates = 1 <<< w;
        for a in 0 .. boundarySize - 1 {
            for b in 0 .. boundarySize - 1 {
                if a < maxStates and b < maxStates and a != b {
                    if CyclicPerimeterDistance(a, b, boundarySize) <= maxAdjDist {
                        let packed = a + (b <<< w);
                        ApplyOnInt(packed, X, combined, flag);
                    }
                }
            }
        }
    }

    /// Phase oracle marking child base tuples where:
    ///   1. Every index is strictly in [0 .. boundarySize - 1] (touches the parent boundary).
    ///   2. Every pair is distinct with cyclic distance >= `minGap`.
    ///   3. Every required sibling edge (a, b) in `requiredEdges` has cyclic distance <= `maxAdjDist`.
    operation ApplyAdjacencyGraphBaseOracle(
        regs : Qubit[][],
        boundarySize : Int,
        minGap : Int,
        requiredEdges : (Int, Int)[],
        maxAdjDist : Int
    ) : Unit is Adj + Ctl {
        let k = Length(regs);
        let numPairs = (k * (k - 1)) / 2;
        let numReq = Length(requiredEdges);
        use inBoundsFlags = Qubit[k];
        use pairFlags = Qubit[numPairs];
        use adjFlags = Qubit[numReq];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. k - 1 {
                ApplyInBoundsCheck(regs[i], boundarySize, inBoundsFlags[i]);
            }
            for i in 0 .. k - 1 {
                for j in i + 1 .. k - 1 {
                    let p = i * k - (i * (i + 1)) / 2 + (j - i - 1);
                    ApplyPairSeparationCheck(regs[i], regs[j], boundarySize, minGap, pairFlags[p]);
                }
            }
            for e in 0 .. numReq - 1 {
                let (a, b) = requiredEdges[e];
                ApplyPairAdjacencyCheck(regs[a], regs[b], boundarySize, maxAdjDist, adjFlags[e]);
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(inBoundsFlags + pairFlags + adjFlags, phaseTarget);
        }
    }

    /// Runs Grover search for base tuples satisfying both spacing (`minGap`) and a required sibling
    /// adjacency graph (`requiredEdges` within `maxAdjDist` along the parent boundary ring).
    operation RunAdjacencyGraphBaseSelectorGrover(
        numBases : Int,
        indexBits : Int,
        boundarySize : Int,
        minGap : Int,
        requiredEdges : (Int, Int)[],
        maxAdjDist : Int,
        iterations : Int
    ) : Int[] {
        let totalQubits = numBases * indexBits;
        use allQubits = Qubit[totalQubits];
        let regs = Chunks(indexBits, allQubits);

        ApplyToEachCA(H, allQubits);
        for _ in 1 .. iterations {
            ApplyAdjacencyGraphBaseOracle(regs, boundarySize, minGap, requiredEdges, maxAdjDist);
            ApplyBaseGroverDiffusion(allQubits);
        }

        mutable chosen = [];
        for reg in regs {
            let bits = MResetEachZ(reg);
            chosen += [ResultArrayAsInt(bits)];
        }
        return chosen;
    }

    /// Runnable 16-qubit prototype matching the 4-edge ring benchmark [(0,1);(1,2);(2,3);(0,3)]
    /// on a 12-cell parent boundary (4 bases * 4 qubits = 16 qubits).
    operation SampleRingBaseSelector() : Int[] {
        let ring = [(0, 1), (1, 2), (2, 3), (0, 3)];
        return RunAdjacencyGraphBaseSelectorGrover(4, 4, 12, 2, ring, 4, 3);
    }

    // --- Child-Space Reservation Mask inside Grover Oracle ---

    /// Computes `flag = 1` iff `reg` is NOT in `reservedSlots` (self-contained phase-safe helper).
    operation MarkSlotNotReserved(
        reg : Qubit[],
        reservedSlots : Int[],
        flag : Qubit
    ) : Unit is Adj + Ctl {
        X(flag);
        for slot in reservedSlots {
            ApplyOnInt(slot, X, reg, flag);
        }
    }

    /// Phase oracle combining:
    ///   1. O(w) arithmetic bounds checking (`ApplyLessThanConst`)
    ///   2. O(K^2 * w) distinctness checks (`ApplyRegistersDistinct`)
    ///   3. Child-space reservation mask (`reservedSlots`) so Grover never selects slots reserved
    ///      for pending sibling branches.
    operation ApplyReservedArithmeticBaseOracle(
        regs : Qubit[][],
        boundarySize : Int,
        reservedSlots : Int[]
    ) : Unit is Adj + Ctl {
        let k = Length(regs);
        let numPairs = (k * (k - 1)) / 2;
        use inBoundsFlags = Qubit[k];
        use unreservedFlags = Qubit[k];
        use pairFlags = Qubit[numPairs];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. k - 1 {
                ApplyLessThanConst(regs[i], boundarySize, inBoundsFlags[i]);
                MarkSlotNotReserved(regs[i], reservedSlots, unreservedFlags[i]);
            }
            for i in 0 .. k - 1 {
                for j in i + 1 .. k - 1 {
                    let p = i * k - (i * (i + 1)) / 2 + (j - i - 1);
                    ApplyRegistersDistinct(regs[i], regs[j], pairFlags[p]);
                }
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(inBoundsFlags + unreservedFlags + pairFlags, phaseTarget);
        }
    }

    /// Runs Grover search for distinct in-bounds child base indices strictly avoiding `reservedSlots`.
    operation RunReservedBaseSelectorGrover(
        numBases : Int,
        indexBits : Int,
        boundarySize : Int,
        reservedSlots : Int[],
        iterations : Int
    ) : Int[] {
        let totalQubits = numBases * indexBits;
        use allQubits = Qubit[totalQubits];
        let regs = Chunks(indexBits, allQubits);

        ApplyToEachCA(H, allQubits);
        for _ in 1 .. iterations {
            ApplyReservedArithmeticBaseOracle(regs, boundarySize, reservedSlots);
            ApplyBaseGroverDiffusion(allQubits);
        }

        mutable chosen = [];
        for reg in regs {
            let bits = MResetEachZ(reg);
            chosen += [ResultArrayAsInt(bits)];
        }
        return chosen;
    }

    /// Local runnable prototype (12 qubits): selects 3 distinct child seeds on M=13 boundary
    /// while avoiding reserved slots [1, 5, 9] held open for pending child branches.
    /// Uses 1 Grover iteration: P(10,3)/4096 = 720/4096 (17.6%) -> 92.6% valid probability.
    operation SampleReservedBaseSelectorSmall() : Int[] {
        return RunReservedBaseSelectorGrover(3, 4, 13, [1, 5, 9], 1);
    }
}
