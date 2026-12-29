namespace Hyquan.Quantum {
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Math;
    open Microsoft.Quantum.Measurement;

    /// Applies the orientation-agnostic compactness term over undirected lattice edges:
    ///   -weight * sum_{(u,v) in E} x_u * x_v
    /// where x_u = (1 - Z_u) / 2. Maximizing internal shared edges minimizes outer perimeter
    /// and favors a single connected, maximally compact hex cluster.
    operation ApplyCompactnessCost(
        qs : Qubit[],
        edges : (Int, Int)[],
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        let theta = 0.25 * gamma * weight;
        for (u, v) in edges {
            // -weight * x_u * x_v = const + (w/4) Z_u + (w/4) Z_v - (w/4) Z_u Z_v
            Rz(2.0 * theta, qs[u]);
            Rz(2.0 * theta, qs[v]);
            Rzz(-2.0 * theta, qs[u], qs[v]);
        }
    }

    /// Applies the exact target-area penalty:
    ///   weight * (sum_i x_i - target)^2
    /// expanded into linear Z_i and pairwise Z_i Z_j rotations.
    operation ApplyAreaPenalty(
        qs : Qubit[],
        target : Int,
        gamma : Double,
        weight : Double
    ) : Unit is Adj + Ctl {
        let n = Length(qs);
        let bias = IntAsDouble(n - 2 * target) / 2.0;
        let coeff = 0.5 * gamma * weight;

        for i in 0 .. n - 1 {
            Rz(-2.0 * coeff * bias, qs[i]);
        }
        for i in 0 .. n - 1 {
            for j in i + 1 .. n - 1 {
                Rzz(0.5 * gamma * weight, qs[i], qs[j]);
            }
        }
    }

    /// Standard X-mixer exploring occupancy bitstrings in superposition.
    operation ApplyOccupancyMixer(qs : Qubit[], beta : Double) : Unit is Adj + Ctl {
        for q in qs {
            Rx(2.0 * beta, q);
        }
    }

    /// One QAOA layer for an unbound coxel on a bounded hex-ball graph (V, E).
    operation ApplyUnboundCoxelQaoaLayer(
        qs : Qubit[],
        edges : (Int, Int)[],
        target : Int,
        gamma : Double,
        beta : Double,
        areaWeight : Double,
        compactnessWeight : Double
    ) : Unit is Adj + Ctl {
        ApplyAreaPenalty(qs, target, gamma, areaWeight);
        ApplyCompactnessCost(qs, edges, gamma, compactnessWeight);
        ApplyOccupancyMixer(qs, beta);
    }

    /// Runs a p-layer occupancy QAOA circuit over `numCells` qubits and measures the selected cells.
    operation RunUnboundCoxelQaoa(
        edges : (Int, Int)[],
        numCells : Int,
        target : Int,
        gammas : Double[],
        betas : Double[],
        areaWeight : Double,
        compactnessWeight : Double
    ) : Result[] {
        use qs = Qubit[numCells];
        for q in qs {
            H(q);
        }
        for layer in 0 .. Length(gammas) - 1 {
            ApplyUnboundCoxelQaoaLayer(
                qs,
                edges,
                target,
                gammas[layer],
                betas[layer],
                areaWeight,
                compactnessWeight
            );
        }
        return MResetEachZ(qs);
    }

    /// Runnable local simulator prototype: radius-2 pointy-top (VR) patch (19 qubits), target 12 hexels.
    /// Uses areaWeight = 4.0 > 3 * compactnessWeight so adding an extra cell can never lower energy.
    operation SampleUnboundCoxelRadius2Pointy() : PointyCoord[] {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        let bits = RunUnboundCoxelQaoa(edges, Length(coords), 12, [0.50, 0.50], [0.80, 0.80], 4.0, 1.0);
        return DecodePointySelection(patch, bits);
    }

    /// Resource-estimation / QPU entry point: radius-4 pointy-top (VR) patch (61 qubits), target 50 hexels.
    operation SampleUnboundCoxel50Pointy() : PointyCoord[] {
        let patch = BuildPointyPatch(4);
        let (coords, edges) = patch!;
        let bits = RunUnboundCoxelQaoa(edges, Length(coords), 50, [0.50, 0.50], [0.80, 0.80], 4.0, 1.0);
        return DecodePointySelection(patch, bits);
    }

    /// Resource-estimation / QPU entry point: radius-4 flat-top (HR) patch (61 qubits), target 50 hexels.
    operation SampleUnboundCoxel50Flat() : FlatCoord[] {
        let patch = BuildFlatPatch(4);
        let (coords, edges) = patch!;
        let bits = RunUnboundCoxelQaoa(edges, Length(coords), 50, [0.50, 0.50], [0.80, 0.80], 4.0, 1.0);
        return DecodeFlatSelection(patch, bits);
    }

    // --- Hamming-Weight-Preserving XY-Mixer + Dicke-State QAOA (no ApplyAreaPenalty needed) ---

    /// Applies the two-qubit Split-and-Cyclic-Shift (SCS) gate step used by Bärtschi-Eidenbenz
    /// Dicke-state preparation.
    operation ApplyScsStep(qs : Qubit[], n : Int, k : Int) : Unit is Adj + Ctl {
        // Two-qubit block between qubits (n-2) and (n-1)
        let theta1 = 2.0 * ArcCos(Sqrt(1.0 / IntAsDouble(n)));
        within {
            CNOT(qs[n - 2], qs[n - 1]);
        } apply {
            Controlled Ry([qs[n - 1]], (theta1, qs[n - 2]));
        }

        // Three-qubit blocks for l = 2 .. k
        for l in 2 .. k {
            if n - l - 1 >= 0 {
                let thetaL = 2.0 * ArcCos(Sqrt(IntAsDouble(l) / IntAsDouble(n)));
                within {
                    CNOT(qs[n - l - 1], qs[n - 1]);
                } apply {
                    Controlled Ry([qs[n - 1], qs[n - l]], (thetaL, qs[n - l - 1]));
                }
            }
        }
    }

    /// Prepares the uniform Dicke state |D_k^n⟩ over all C(n, k) bitstrings with exact Hamming weight k.
    /// Restricts QAOA evolution strictly to exact-area layouts, eliminating ApplyAreaPenalty entirely.
    operation PrepareDickeState(qs : Qubit[], target : Int) : Unit is Adj + Ctl {
        let n = Length(qs);
        // Start in |0...01...1⟩ (last `target` qubits set to |1⟩).
        for i in n - target .. n - 1 {
            X(qs[i]);
        }
        // Apply SCS_{m, k} descending from m = n down to 2.
        for m in n .. -1 .. 2 {
            let k = if target < m { target } else { m };
            ApplyScsStep(qs[0 .. m - 1], m, k);
        }
    }

    /// Applies the Hamming-weight-preserving XY mixer exp(-i * beta * (X_u X_v + Y_u Y_v))
    /// along every undirected lattice edge (u, v).
    operation ApplyXYMixer(qs : Qubit[], edges : (Int, Int)[], beta : Double) : Unit is Adj + Ctl {
        for (u, v) in edges {
            Rxx(2.0 * beta, qs[u], qs[v]);
            Ryy(2.0 * beta, qs[u], qs[v]);
        }
    }

    /// Runs a p-layer exact-area XY-mixer QAOA circuit initialized in |D_target^numCells⟩.
    /// Uses only O(|E|) Rzz/Rxx/Ryy gates per layer instead of O(n^2) all-to-all area-penalty gates.
    operation RunUnboundCoxelXYQaoa(
        edges : (Int, Int)[],
        numCells : Int,
        target : Int,
        gammas : Double[],
        betas : Double[],
        compactnessWeight : Double
    ) : Result[] {
        use qs = Qubit[numCells];
        PrepareDickeState(qs, target);
        for layer in 0 .. Length(gammas) - 1 {
            ApplyCompactnessCost(qs, edges, gammas[layer], compactnessWeight);
            ApplyXYMixer(qs, edges, betas[layer]);
        }
        return MResetEachZ(qs);
    }

    /// Local runnable prototype: radius-2 pointy-top (VR) patch (19 qubits), exact area 12 via XY mixer.
    operation SampleUnboundCoxelRadius2XY() : PointyCoord[] {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        let bits = RunUnboundCoxelXYQaoa(edges, Length(coords), 12, [-0.40, 0.80], [0.10, -0.10], 1.0);
        return DecodePointySelection(patch, bits);
    }

    /// Resource-estimation entry point: radius-4 pointy-top (VR) patch (61 qubits), exact area 50 via XY mixer.
    operation SampleUnboundCoxel50XY() : PointyCoord[] {
        let patch = BuildPointyPatch(4);
        let (coords, edges) = patch!;
        let bits = RunUnboundCoxelXYQaoa(edges, Length(coords), 50, [-0.40, 0.80], [0.10, -0.10], 1.0);
        return DecodePointySelection(patch, bits);
    }

    /// Warm-start / boundary-only 50-hexel coxel (24 qubits instead of 61):
    /// Fixes rings 0..3 (37 core cells) classically and runs Dicke + XY-mixer QAOA strictly over
    /// ring 4's 24 outer-boundary cells choosing 13 (37 + 13 = 50 total hexels).
    operation SampleUnboundCoxel50Ring4XY() : PointyCoord[] {
        let patch = BuildPointyPatch(4);
        let (coords, allEdges) = patch!;
        let coreCount = 37;
        let ringCount = Length(coords) - coreCount; // 24 cells on ring 4

        mutable ringEdges = [];
        for (u, v) in allEdges {
            if u >= coreCount and v >= coreCount {
                ringEdges += [(u - coreCount, v - coreCount)];
            }
        }

        let bits = RunUnboundCoxelXYQaoa(ringEdges, ringCount, 13, [-0.40, 0.80], [0.10, -0.10], 1.0);
        let coreCoords = coords[0 .. coreCount - 1];
        let ringCoords = coords[coreCount .. Length(coords) - 1];
        let ringPatch = PointyPatch(ringCoords, ringEdges);
        let selectedRing = DecodePointySelection(ringPatch, bits);
        return coreCoords + selectedRing;
    }

    // --- Boundary Wall-Support Bias (O=/I= flush packing directly in the QAOA Hamiltonian) ---

    /// Applies zero-ancilla single-qubit Z rotations rewarding cells adjacent to an O=/I= boundary wall:
    ///   -wallWeight * sum_i wallCounts[i] * x_i
    /// where x_i = (1 - Z_i) / 2. Suppresses empty 1-cell boundary pockets by making wall-adjacent
    /// cells energetically favorable in the QAOA cost Hamiltonian.
    operation ApplyBoundaryWallBias(
        qs : Qubit[],
        wallCounts : Int[],
        gamma : Double,
        wallWeight : Double
    ) : Unit is Adj + Ctl {
        for i in 0 .. Length(qs) - 1 {
            if wallCounts[i] > 0 {
                // -w * c * x_i = const + (w * c / 2) * Z_i
                Rz(gamma * wallWeight * IntAsDouble(wallCounts[i]), qs[i]);
            }
        }
    }

    /// Runs a p-layer exact-area XY-mixer QAOA circuit with both internal compactness and
    /// O=/I= boundary wall-support bias (zero extra ancillas).
    operation RunUnboundCoxelBoundedXYQaoa(
        edges : (Int, Int)[],
        wallCounts : Int[],
        numCells : Int,
        target : Int,
        gammas : Double[],
        betas : Double[],
        compactnessWeight : Double,
        wallWeight : Double
    ) : Result[] {
        use qs = Qubit[numCells];
        PrepareDickeState(qs, target);
        for layer in 0 .. Length(gammas) - 1 {
            ApplyCompactnessCost(qs, edges, gammas[layer], compactnessWeight);
            ApplyBoundaryWallBias(qs, wallCounts, gammas[layer], wallWeight);
            ApplyXYMixer(qs, edges, betas[layer]);
        }
        return MResetEachZ(qs);
    }

    /// Local runnable prototype: radius-2 pointy-top (VR) patch (19 qubits), target 12 hexels,
    /// with ring-2 outer wall-support counts (3 wall edges per corner/edge cell) so QAOA packs flush.
    operation SampleUnboundCoxelRadius2BoundedXY() : PointyCoord[] {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        // Compute missing lattice neighbors (boundary wall support) per cell in the patch.
        let n = Length(coords);
        mutable wallCounts = [];
        for i in 0 .. n - 1 {
            mutable deg = 0;
            for (u, v) in edges {
                if u == i or v == i {
                    deg += 1;
                }
            }
            wallCounts += [6 - deg];
        }
        let bits = RunUnboundCoxelBoundedXYQaoa(edges, wallCounts, n, 12, [-0.40, 0.80], [0.10, -0.10], 1.0, 0.5);
        return DecodePointySelection(patch, bits);
    }

    /// Resource-estimation entry point: radius-4 pointy-top (VR) patch (61 qubits), target 50 hexels,
    /// with boundary wall-support bias enabled (zero extra qubits vs SampleUnboundCoxel50XY).
    operation EstimateUnboundCoxel50BoundedXY() : PointyCoord[] {
        let patch = BuildPointyPatch(4);
        let (coords, edges) = patch!;
        let n = Length(coords);
        mutable wallCounts = [];
        for i in 0 .. n - 1 {
            mutable deg = 0;
            for (u, v) in edges {
                if u == i or v == i {
                    deg += 1;
                }
            }
            wallCounts += [6 - deg];
        }
        let bits = RunUnboundCoxelBoundedXYQaoa(edges, wallCounts, n, 50, [-0.40, 0.80], [0.10, -0.10], 1.0, 0.5);
        return DecodePointySelection(patch, bits);
    }
}
