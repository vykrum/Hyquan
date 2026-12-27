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
            mutable p = 0;
            for i in 0 .. k - 1 {
                for j in i + 1 .. k - 1 {
                    ApplyPairSeparationCheck(regs[i], regs[j], boundarySize, minGap, pairFlags[p]);
                    p += 1;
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
}
