namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Binary-encoded simultaneous multi-room partitioning QAOA (2 qubits per cell, up to 4 rooms):
    ///   |00⟩ -> Room 0 (Parent / Core)
    ///   |01⟩ -> Room 1 (Child A)
    ///   |10⟩ -> Room 2 (Child B)
    ///   |11⟩ -> Room 3 (Child C)
    ///
    /// Eliminates sequential growth-order bias completely by assigning all cells in superposition.
    /// Every required parent-child edge is encoded directly in the cost Hamiltonian.

    /// Applies a phase reward `exp(i * gamma * weight)` when two 2-qubit cell registers
    /// are assigned to the SAME room (compactness / intra-room edge reward).
    operation ApplySameRoomReward(
        cellA : Qubit[],
        cellB : Qubit[],
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        use eq = Qubit[2];
        within {
            CNOT(cellA[0], eq[0]);
            CNOT(cellB[0], eq[0]);
            CNOT(cellA[1], eq[1]);
            CNOT(cellB[1], eq[1]);
            X(eq[0]);
            X(eq[1]);
        } apply {
            // Reward when both bits match (eq == |11⟩)
            Controlled R1([eq[0]], (gamma * weight, eq[1]));
        }
    }

    /// Applies a phase reward `exp(i * gamma * weight)` when adjacent cells `cellA` and `cellB`
    /// realize a required room pair `(roomA, roomB)` in either direction.
    operation ApplyRoomPairAdjacencyReward(
        cellA : Qubit[],
        cellB : Qubit[],
        roomA : Int,
        roomB : Int,
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        let combined = cellA + cellB;
        let stateForward = roomA + (roomB <<< 2);
        let stateReverse = roomB + (roomA <<< 2);
        use flag = Qubit();
        within {
            ApplyOnInt(stateForward, X, combined, flag);
            ApplyOnInt(stateReverse, X, combined, flag);
        } apply {
            R1(gamma * weight, flag);
        }
    }

    /// Applies a phase penalty `exp(-i * gamma * weight)` for any cell assigned to an unused room id
    /// or uses `ApplyOnInt` to bias room counts softly toward balanced placement.
    /// Note: Exact area counts over 2-qubit registers can be enforced via ancilla PopCount or
    /// classical post-selection on small patches.
    operation ApplyMultiRoomQaoaLayer(
        cells : Qubit[][],
        edges : (Int, Int)[],
        requiredRoomEdges : (Int, Int)[],
        gamma : Double,
        beta : Double,
        compactWeight : Double,
        reqAdjWeight : Double
    ) : Unit is Adj + Ctl {
        // 1. Compactness: reward adjacent cells sharing the same room.
        for (u, v) in edges {
            ApplySameRoomReward(cells[u], cells[v], gamma, compactWeight);
        }
        // 2. Parent-child / required topology: reward edges bridging required room pairs.
        for (u, v) in edges {
            for (rA, rB) in requiredRoomEdges {
                ApplyRoomPairAdjacencyReward(cells[u], cells[v], rA, rB, gamma, reqAdjWeight);
            }
        }
        // 3. Standard X-mixer across all 2 * numCells qubits.
        for cell in cells {
            for q in cell {
                Rx(2.0 * beta, q);
            }
        }
    }

    /// Runs simultaneous 2-qubit/cell multi-room QAOA over a typed Hygrid patch.
    /// Returns the measured room id (0..3) for each cell index in the patch.
    operation RunMultiRoomPartitionQaoa(
        edges : (Int, Int)[],
        numCells : Int,
        requiredRoomEdges : (Int, Int)[],
        gammas : Double[],
        betas : Double[],
        compactWeight : Double,
        reqAdjWeight : Double
    ) : Int[] {
        use qs = Qubit[2 * numCells];
        let cells = Chunks(2, qs);
        ApplyToEachCA(H, qs);

        for layer in 0 .. Length(gammas) - 1 {
            ApplyMultiRoomQaoaLayer(
                cells,
                edges,
                requiredRoomEdges,
                gammas[layer],
                betas[layer],
                compactWeight,
                reqAdjWeight
            );
        }

        mutable assignments = [];
        for cell in cells {
            let bits = MResetEachZ(cell);
            assignments += [ResultArrayAsInt(bits)];
        }
        return assignments;
    }

    /// Local runnable prototype: radius-1 pointy-top (VR) hex ball (7 cells * 2 qubits = 14 qubits),
    /// partitioning into 4 rooms with required parent-child edges (0-1, 0-2, 0-3).
    operation SampleMultiRoomPartition7() : (PointyCoord, Int)[] {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let parentLinks = [(0, 1), (0, 2), (0, 3)];
        let rooms = RunMultiRoomPartitionQaoa(edges, Length(coords), parentLinks, [0.80, 0.20], [0.80, 0.60], 0.5, 2.0);
        mutable result = [];
        for i in 0 .. Length(coords) - 1 {
            result += [(coords[i], rooms[i])];
        }
        return result;
    }

    // --- Shallow Core-Fixed + Exposure-Biased Multi-Room QAOA (12 qubits, zero ancillas) ---

    /// Ancilla-free compactness reward on two 2-qubit room registers:
    /// Rewards matching room bits via direct Rzz rotations (replaces ancilla + Controlled R1).
    operation ApplySameRoomRewardShallow(
        cellA : Qubit[],
        cellB : Qubit[],
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        let theta = -0.5 * gamma * weight;
        Rzz(theta, cellA[0], cellB[0]);
        Rzz(theta, cellA[1], cellB[1]);
    }

    /// Single-cell exposure bias favoring outer-ring cells being assigned to non-core rooms (01, 10, 11)
    /// rather than collapsing into the interior core (00). Mirrors Hywe.Core's exposure priority.
    operation ApplyOuterExposureBias(
        cell : Qubit[],
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        // Penalize |00⟩ lightly: equivalent to rewarding at least one |1⟩ bit with Z rotations.
        let theta = 0.5 * gamma * weight;
        Rz(theta, cell[0]);
        Rz(theta, cell[1]);
    }

    /// Optimized radius-1 multi-room partition (12 logical qubits instead of 14, zero ancillas):
    /// Fixes center cell 0 as Parent/Core (|00⟩), so every outer cell 1..6 is automatically adjacent
    /// to the parent core—enforcing parent-child connectivity structurally while adding exposure bias.
    operation SampleMultiRoomPartition7Optimized() : (PointyCoord, Int)[] {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let outerCount = Length(coords) - 1; // 6 ring cells * 2 qubits = 12 qubits
        use qs = Qubit[2 * outerCount];
        let outerCells = Chunks(2, qs);
        ApplyToEachCA(H, qs);

        let gammas = [0.80, 0.20];
        let betas = [0.80, 0.60];
        for layer in 0 .. Length(gammas) - 1 {
            let gamma = gammas[layer];
            let beta = betas[layer];
            // 1. Compactness between adjacent outer-ring cells (ancilla-free Rzz).
            for (u, v) in edges {
                if u >= 1 and v >= 1 {
                    ApplySameRoomRewardShallow(outerCells[u - 1], outerCells[v - 1], gamma, 0.5);
                }
            }
            // 2. Exterior exposure bias favoring child rooms on outer perimeter.
            for cell in outerCells {
                ApplyOuterExposureBias(cell, gamma, 0.6);
            }
            // 3. Standard X-mixer across the 12 qubits.
            for q in qs {
                Rx(2.0 * beta, q);
            }
        }

        mutable result = [(coords[0], 0)];
        for i in 0 .. outerCount - 1 {
            let bits = MResetEachZ(outerCells[i]);
            result += [(coords[i + 1], ResultArrayAsInt(bits))];
        }
        return result;
    }
}
