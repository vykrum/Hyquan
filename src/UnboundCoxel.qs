namespace Hyquan.Quantum {
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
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
}
