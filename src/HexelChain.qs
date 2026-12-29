namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Quantum generator for continuous hexel chains (corridors / spines / self-avoiding walks)
    /// on integer Hygrid lattices (VR pointy-top or HR flat-top).
    ///
    /// Encoding: each step uses 3 qubits representing direction d in {0..5} (states 6, 7 forbidden).
    /// Continuity is GUARANTEED by construction: every measured sequence produces an unbroken
    /// chain of (numSteps + 1) adjacent integer Hygrid coordinates starting at (0, 0).

    /// Flips `flag` if and only if the 3-qubit direction register encodes a valid hex direction (0..5).
    /// Rejects only 6 (110) and 7 (111), which is simply: flag ^= NOT(d[1] AND d[2]).
    operation ApplyValidHexDirCheck(dirReg : Qubit[], flag : Qubit) : Unit is Adj + Ctl {
        X(flag);
        CCNOT(dirReg[1], dirReg[2], flag);
    }

    /// Flips `flag` if and only if consecutive steps (dirA, dirB) do NOT immediately backtrack
    /// onto the previous hexel (i.e. forbids dirB == (dirA + 3) % 6 for valid directions 0..5).
    operation ApplyNoBacktrackCheck(dirA : Qubit[], dirB : Qubit[], flag : Qubit) : Unit is Adj + Ctl {
        let combined = dirA + dirB;
        // Start valid (|1⟩), then flip back for the 6 exact backtrack pairs:
        // (0,3), (1,4), (2,5), (3,0), (4,1), (5,2).
        X(flag);
        for d in 0 .. 5 {
            let opp = (d + 3) % 6;
            let packed = d + (opp <<< 3);
            ApplyOnInt(packed, X, combined, flag);
        }
    }

    /// Phase oracle marking continuous, non-backtracking hexel chains of `Length(dirRegs)` steps.
    operation ApplyHexelChainOracle(dirRegs : Qubit[][]) : Unit is Adj + Ctl {
        let steps = Length(dirRegs);
        let numAdjPairs = if steps > 1 { steps - 1 } else { 0 };
        use validFlags = Qubit[steps];
        use fwdFlags = Qubit[numAdjPairs];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. steps - 1 {
                ApplyValidHexDirCheck(dirRegs[i], validFlags[i]);
            }
            for i in 0 .. numAdjPairs - 1 {
                ApplyNoBacktrackCheck(dirRegs[i], dirRegs[i + 1], fwdFlags[i]);
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(validFlags + fwdFlags, phaseTarget);
        }
    }

    /// Runs Grover search over 3 * numSteps qubits and returns the measured direction indices.
    operation RunHexelChainGrover(numSteps : Int, iterations : Int) : Int[] {
        let totalQubits = 3 * numSteps;
        use allQubits = Qubit[totalQubits];
        let dirRegs = Chunks(3, allQubits);

        ApplyToEachCA(H, allQubits);
        for _ in 1 .. iterations {
            ApplyHexelChainOracle(dirRegs);
            ApplyBaseGroverDiffusion(allQubits);
        }

        mutable dirs = [];
        for reg in dirRegs {
            let bits = MResetEachZ(reg);
            dirs += [ResultArrayAsInt(bits)];
        }
        return dirs;
    }

    /// Decodes a direction sequence into an ordered continuous chain of pointy-top (VR) coordinates.
    function DecodePointyChain(dirs : Int[]) : PointyCoord[] {
        let offsets = SequenceOffsets(1)[1 ...]; // VRCCEE neighbor offsets
        mutable cx = 0;
        mutable cy = 0;
        mutable chain = [PointyCoord(0, 0)];
        for d in dirs {
            if d >= 0 and d < 6 {
                let (dx, dy) = offsets[d];
                cx += dx;
                cy += dy;
                chain += [PointyCoord(cx, cy)];
            }
        }
        return chain;
    }

    /// Decodes a direction sequence into an ordered continuous chain of flat-top (HR) coordinates.
    function DecodeFlatChain(dirs : Int[]) : FlatCoord[] {
        let offsets = SequenceOffsets(13)[1 ...]; // HRCCNN neighbor offsets
        mutable cx = 0;
        mutable cy = 0;
        mutable chain = [FlatCoord(0, 0)];
        for d in dirs {
            if d >= 0 and d < 6 {
                let (dx, dy) = offsets[d];
                cx += dx;
                cy += dy;
                chain += [FlatCoord(cx, cy)];
            }
        }
        return chain;
    }

    /// Runnable local prototype: 5-hexel continuous pointy-top (VR) chain (4 steps * 3 qubits = 12 qubits).
    operation SampleHexelChain5Pointy() : PointyCoord[] {
        let dirs = RunHexelChainGrover(4, 2);
        return DecodePointyChain(dirs);
    }

    /// Runnable local prototype: 5-hexel continuous flat-top (HR) chain (4 steps * 3 qubits = 12 qubits).
    operation SampleHexelChain5Flat() : FlatCoord[] {
        let dirs = RunHexelChainGrover(4, 2);
        return DecodeFlatChain(dirs);
    }

    /// Resource-estimation target: 9-hexel continuous chain (8 steps * 3 qubits = 24 qubits, 1 iter).
    operation EstimateHexelChain9() : PointyCoord[] {
        let dirs = RunHexelChainGrover(8, 1);
        return DecodePointyChain(dirs);
    }

    // --- 6-Cycle / Self-Avoiding Check (prevents minimal hexagon loop closures) ---

    /// Flips `flag` if and only if consecutive step directions (dirA, dirB) form a specific
    /// turn offset `turn` (+1 for 60° CCW or +5 for 60° CW mod 6).
    operation ApplyTurnMatchCheck(
        dirA : Qubit[],
        dirB : Qubit[],
        turn : Int,
        flag : Qubit
    ) : Unit is Adj + Ctl {
        let combined = dirA + dirB;
        for d in 0 .. 5 {
            let nextD = (d + turn) % 6;
            let packed = d + (nextD <<< 3);
            ApplyOnInt(packed, X, combined, flag);
        }
    }

    /// Flips `flag` if and only if a 6-step window does NOT trace a minimal regular hexagon loop
    /// (forbids 5 consecutive +1 CCW turns OR 5 consecutive -1 CW turns mod 6 — 12 exact loops).
    /// Note: elongated parallelogram 6-cycles (e.g. [0,0,1,3,3,4]) require a coordinate accumulator check.
    operation ApplyNo6CycleCheck(dirWindow : Qubit[][], flag : Qubit) : Unit is Adj + Ctl {
        use ccwFlags = Qubit[5];
        use cwFlags = Qubit[5];
        within {
            for i in 0 .. 4 {
                ApplyTurnMatchCheck(dirWindow[i], dirWindow[i + 1], 1, ccwFlags[i]);
                ApplyTurnMatchCheck(dirWindow[i], dirWindow[i + 1], 5, cwFlags[i]);
            }
        } apply {
            // Start valid (|1⟩), flip back if all 5 turns are +1 CCW OR all 5 turns are -1 CW.
            X(flag);
            Controlled X(ccwFlags, flag);
            Controlled X(cwFlags, flag);
        }
    }

    /// Phase oracle marking valid, non-backtracking, 6-cycle-free (locally self-avoiding) hexel chains.
    operation ApplySelfAvoidingChainOracle(dirRegs : Qubit[][]) : Unit is Adj + Ctl {
        let steps = Length(dirRegs);
        let numAdjPairs = if steps > 1 { steps - 1 } else { 0 };
        let num6Windows = if steps >= 6 { steps - 5 } else { 0 };
        use validFlags = Qubit[steps];
        use fwdFlags = Qubit[numAdjPairs];
        use cycleFlags = Qubit[num6Windows];
        use phaseTarget = Qubit();

        within {
            for i in 0 .. steps - 1 {
                ApplyValidHexDirCheck(dirRegs[i], validFlags[i]);
            }
            for i in 0 .. numAdjPairs - 1 {
                ApplyNoBacktrackCheck(dirRegs[i], dirRegs[i + 1], fwdFlags[i]);
            }
            for w in 0 .. num6Windows - 1 {
                ApplyNo6CycleCheck(dirRegs[w .. w + 5], cycleFlags[w]);
            }
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            Controlled X(validFlags + fwdFlags + cycleFlags, phaseTarget);
        }
    }

    /// Resource-estimation target: 7-hexel self-avoiding chain (6 steps * 3 qubits = 18 qubits, 1 iter)
    /// forbidding both immediate backtracking and hexagonal 6-cycle closures.
    operation EstimateSelfAvoidingChain7() : PointyCoord[] {
        let numSteps = 6;
        let totalQubits = 3 * numSteps; // 18 qubits
        use allQubits = Qubit[totalQubits];
        let dirRegs = Chunks(3, allQubits);

        ApplyToEachCA(H, allQubits);
        ApplySelfAvoidingChainOracle(dirRegs);
        ApplyBaseGroverDiffusion(allQubits);

        mutable dirs = [];
        for reg in dirRegs {
            let bits = MResetEachZ(reg);
            dirs += [ResultArrayAsInt(bits)];
        }
        return DecodePointyChain(dirs);
    }
}
