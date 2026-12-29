namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Math;
    open Microsoft.Quantum.Measurement;

    /// Typed 3D volumetric voxel coordinate on an extruded integer Hygrid lattice.
    /// `(X, Y)` follows VRCCEE (pointy-top) or HRCCNN (flat-top) parity; `Z` is floor level (0..levels-1).
    newtype VoxelCoord3D = (
        X : Int,
        Y : Int,
        Z : Int
    );

    /// Pure Q# quantitative report for a generated 3D volumetric massing configuration.
    newtype MassingReport = (
        TotalVoxels : Int,
        FootprintCells : Int,
        ActiveLevels : Int,
        StructuralOverhangs : Int,
        ExposedSideFaces : Int,
        ExposedRoofFaces : Int,
        SurfaceToVolumeRatio : Double
    );

    // --- Zero-Ancilla 3D Volumetric Cost Hamiltonians ---

    /// Rewards shared horizontal faces within every floor layer and shared vertical slab faces
    /// between adjacent floors (`z` and `z + 1`), minimizing 3D surface area for a given volume.
    operation Apply3DCompactnessCost(
        qs : Qubit[],
        edges : (Int, Int)[],
        cellsPerLevel : Int,
        levels : Int,
        gamma : Double,
        horizWeight : Double,
        vertWeight : Double
    ) : Unit is Adj + Ctl {
        let hTheta = 0.25 * gamma * horizWeight;
        let vTheta = 0.25 * gamma * vertWeight;

        // 1. Horizontal face sharing inside each floor layer.
        for z in 0 .. levels - 1 {
            let offset = z * cellsPerLevel;
            for (u, v) in edges {
                let qu = qs[offset + u];
                let qv = qs[offset + v];
                // -w * x_u * x_v = const + (w/4) Z_u + (w/4) Z_v - (w/4) Z_u Z_v
                Rz(2.0 * hTheta, qu);
                Rz(2.0 * hTheta, qv);
                Rzz(-2.0 * hTheta, qu, qv);
            }
        }

        // 2. Vertical slab sharing between floor z and floor z + 1 (same plan cell).
        for z in 0 .. levels - 2 {
            let lowOff = z * cellsPerLevel;
            let highOff = (z + 1) * cellsPerLevel;
            for i in 0 .. cellsPerLevel - 1 {
                let qLow = qs[lowOff + i];
                let qHigh = qs[highOff + i];
                Rz(2.0 * vTheta, qLow);
                Rz(2.0 * vTheta, qHigh);
                Rzz(-2.0 * vTheta, qLow, qHigh);
            }
        }
    }

    /// Structural gravity / load-path coupling: penalizes cantilevered upper-floor voxels
    /// `(i, z + 1)` that do NOT have a supporting voxel `(i, z)` directly underneath them.
    /// Encodes `penalty * x_{i,z+1} * (1 - x_{i,z})` using zero ancillas.
    operation ApplyVerticalSupportBias(
        qs : Qubit[],
        cellsPerLevel : Int,
        levels : Int,
        gamma : Double,
        overhangPenalty : Double
    ) : Unit is Adj + Ctl {
        // x_hi * (1 - x_lo) = (1/4)(1 - Z_hi)(1 + Z_lo) = const - (1/4)Z_hi + (1/4)Z_lo - (1/4)Z_hi Z_lo
        let coeff = 0.25 * gamma * overhangPenalty;
        for z in 0 .. levels - 2 {
            let lowOff = z * cellsPerLevel;
            let highOff = (z + 1) * cellsPerLevel;
            for i in 0 .. cellsPerLevel - 1 {
                let qLow = qs[lowOff + i];
                let qHigh = qs[highOff + i];
                Rz(2.0 * coeff, qLow);
                Rz(-2.0 * coeff, qHigh);
                Rzz(-2.0 * coeff, qLow, qHigh);
            }
        }
    }

    /// Applies a single-qubit solar / daylighting envelope bias favoring lower-level full plates,
    /// upper-level setbacks on outer-ring cells, and directional sunlight exposure (`sunBias`).
    operation ApplySolarEnvelopeBias(
        qs : Qubit[],
        cellsPerLevel : Int,
        levels : Int,
        sunBias : Double[],
        isOuterCell : Bool[],
        gamma : Double,
        setbackWeight : Double
    ) : Unit is Adj + Ctl {
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            let heightFactor = IntAsDouble(z);
            for i in 0 .. cellsPerLevel - 1 {
                // Upper outer cells pay a progressive setback penalty to encourage stepped massing.
                let setback = if isOuterCell[i] { setbackWeight * heightFactor } else { 0.0 };
                // Net reward = sunBias[i] - setback (applied as Z rotation on x_i = (1 - Z_i) / 2).
                let netBias = sunBias[i] - setback;
                if AbsD(netBias) > 1e-9 {
                    Rz(-gamma * netBias, qs[off + i]);
                }
            }
        }
    }

    /// Applies an intra-level Hamming-weight-preserving XY mixer across every floor layer so
    /// each floor strictly preserves its exact target footprint area during QAOA evolution.
    operation ApplyLayeredXYMixer(
        qs : Qubit[],
        edges : (Int, Int)[],
        cellsPerLevel : Int,
        levels : Int,
        beta : Double
    ) : Unit is Adj + Ctl {
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            for (u, v) in edges {
                Rxx(2.0 * beta, qs[off + u], qs[off + v]);
                Ryy(2.0 * beta, qs[off + u], qs[off + v]);
            }
        }
    }

    /// Runs a p-layer 3D volumetric massing QAOA circuit with exact per-level Dicke-state areas,
    /// horizontal & vertical compactness, structural overhang penalties, and solar/setback bias.
    operation RunMassing3DQaoa(
        edges : (Int, Int)[],
        cellsPerLevel : Int,
        levelTargets : Int[],
        sunBias : Double[],
        isOuterCell : Bool[],
        gammas : Double[],
        betas : Double[],
        horizWeight : Double,
        vertWeight : Double,
        overhangPenalty : Double,
        setbackWeight : Double
    ) : Int[] {
        let levels = Length(levelTargets);
        let totalQubits = cellsPerLevel * levels;
        use qs = Qubit[totalQubits];

        // Prepare exact target-area Dicke state independently on every floor layer.
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            let slice = qs[off .. off + cellsPerLevel - 1];
            PrepareDickeState(slice, levelTargets[z]);
        }

        for layer in 0 .. Length(gammas) - 1 {
            let g = gammas[layer];
            let b = betas[layer];
            Apply3DCompactnessCost(qs, edges, cellsPerLevel, levels, g, horizWeight, vertWeight);
            ApplyVerticalSupportBias(qs, cellsPerLevel, levels, g, overhangPenalty);
            ApplySolarEnvelopeBias(qs, cellsPerLevel, levels, sunBias, isOuterCell, g, setbackWeight);
            ApplyLayeredXYMixer(qs, edges, cellsPerLevel, levels, b);
        }

        mutable occ = [];
        for r in MResetEachZ(qs) {
            occ += [if r == One { 1 } else { 0 }];
        }
        return occ;
    }

    // --- Pure Q# 3D Decoding & Volumetric Reporting ---

    /// Converts a flat occupancy bit array (`levels * cellsPerLevel`) into typed 3D voxels.
    function DecodeMassing3DPointy(
        coords : PointyCoord[],
        levels : Int,
        occ : Int[]
    ) : VoxelCoord3D[] {
        let n = Length(coords);
        mutable voxels = [];
        for z in 0 .. levels - 1 {
            let off = z * n;
            for i in 0 .. n - 1 {
                if off + i < Length(occ) and occ[off + i] == 1 {
                    let (x, y) = coords[i]!;
                    voxels += [VoxelCoord3D(x, y, z)];
                }
            }
        }
        return voxels;
    }

    /// Counts unsupported cantilevered voxels across floors `1 .. levels - 1`.
    function CountStructuralOverhangs(cellsPerLevel : Int, levels : Int, occ : Int[]) : Int {
        mutable overhangs = 0;
        for z in 1 .. levels - 1 {
            let lowOff = (z - 1) * cellsPerLevel;
            let highOff = z * cellsPerLevel;
            for i in 0 .. cellsPerLevel - 1 {
                if occ[highOff + i] == 1 and occ[lowOff + i] == 0 {
                    overhangs += 1;
                }
            }
        }
        return overhangs;
    }

    /// Computes a full pure-Q# MassingReport including overhangs, exposed side/roof faces,
    /// active levels, footprint coverage, and surface-to-volume ratio (lower = more compact massing).
    function ComputeMassingReport(
        cellsPerLevel : Int,
        edges : (Int, Int)[],
        levels : Int,
        occ : Int[]
    ) : MassingReport {
        mutable totalVoxels = 0;
        mutable footprint = 0;
        mutable activeLevels = 0;
        mutable sharedHoriz = 0;
        mutable sharedVert = 0;

        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            mutable levelCount = 0;
            for i in 0 .. cellsPerLevel - 1 {
                if occ[off + i] == 1 {
                    levelCount += 1;
                }
            }
            if z == 0 {
                footprint = levelCount;
            }
            if levelCount > 0 {
                activeLevels += 1;
            }
            totalVoxels += levelCount;

            for (u, v) in edges {
                if occ[off + u] == 1 and occ[off + v] == 1 {
                    sharedHoriz += 1;
                }
            }
        }

        for z in 0 .. levels - 2 {
            let lowOff = z * cellsPerLevel;
            let highOff = (z + 1) * cellsPerLevel;
            for i in 0 .. cellsPerLevel - 1 {
                if occ[lowOff + i] == 1 and occ[highOff + i] == 1 {
                    sharedVert += 1;
                }
            }
        }

        let overhangs = CountStructuralOverhangs(cellsPerLevel, levels, occ);
        let sideFaces = 6 * totalVoxels - 2 * sharedHoriz;
        let roofFaces = totalVoxels - sharedVert;
        let svRatio = if totalVoxels > 0 {
            IntAsDouble(sideFaces + roofFaces) / IntAsDouble(totalVoxels)
        } else {
            0.0
        };
        return MassingReport(totalVoxels, footprint, activeLevels, overhangs, sideFaces, roofFaces, svRatio);
    }

    // --- Helper for Building Canonical Solar / Outer-Ring Masks ---

    function BuildRadiusOuterMask(coords : PointyCoord[]) : Bool[] {
        mutable mask = [];
        for c in coords {
            let (x, y) = c!;
            let isCenter = x == 0 and y == 0;
            mask += [not isCenter];
        }
        return mask;
    }

    function BuildDirectionalSunBias(coords : PointyCoord[]) : Double[] {
        // Soft south/east daylighting preference (higher positive Y and X slightly favored).
        mutable bias = [];
        for c in coords {
            let (x, y) = c!;
            bias += [0.05 * IntAsDouble(x) + 0.08 * IntAsDouble(y)];
        }
        return bias;
    }

    // --- Runnable & Resource-Estimation Entry Points ---

    /// Local runnable prototype (14 qubits): 2-level radius-1 hex tower (7 cells/floor).
    /// Level 0 targets 5 cells; Level 1 steps back to 3 cells with structural support & solar bias.
    operation SampleMassingStack2L7() : VoxelCoord3D[] {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let sun = BuildDirectionalSunBias(coords);
        let outer = BuildRadiusOuterMask(coords);
        let occ = RunMassing3DQaoa(
            edges,
            n,
            [5, 3],
            sun,
            outer,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.6,
            1.0,
            2.5,
            0.8
        );
        return DecodeMassing3DPointy(coords, 2, occ);
    }

    /// End-to-end pure Q# 3D massing report on the 14-qubit 2-level tower.
    operation SampleMassingStack2L7Report() : MassingReport {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let sun = BuildDirectionalSunBias(coords);
        let outer = BuildRadiusOuterMask(coords);
        let occ = RunMassing3DQaoa(
            edges,
            n,
            [5, 3],
            sun,
            outer,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.6,
            1.0,
            2.5,
            0.8
        );
        return ComputeMassingReport(n, edges, 2, occ);
    }

    /// Local runnable prototype (12 qubits): 3-story stepped quad-core massing (4 cells/floor).
    /// Targets [4, 3, 2] cells demonstrating stepped setbacks and zero-overhang load paths.
    operation SampleMassingStack3L4() : Int[] {
        let edges = [(0, 1), (1, 2), (2, 3), (0, 2)];
        let sun = [0.0, 0.1, 0.2, 0.15];
        let outer = [false, true, true, true];
        return RunMassing3DQaoa(
            edges,
            4,
            [4, 3, 2],
            sun,
            outer,
            [-0.30, 0.65],
            [0.12, -0.10],
            0.5,
            1.0,
            3.0,
            1.0
        );
    }

    /// Resource-estimation entry point (21 qubits): 3-story radius-1 hexagonal tower
    /// targeting stepped plates [6, 4, 2] with full 3D compactness, support, and solar envelope.
    operation EstimateMassingStack3L7() : MassingReport {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let sun = BuildDirectionalSunBias(coords);
        let outer = BuildRadiusOuterMask(coords);
        let occ = RunMassing3DQaoa(
            edges,
            n,
            [6, 4, 2],
            sun,
            outer,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.6,
            1.0,
            2.5,
            0.8
        );
        return ComputeMassingReport(n, edges, 3, occ);
    }

    /// Resource-estimation entry point (38 qubits): 2-story radius-2 volumetric block massing
    /// targeting [14, 9] cells across 19 cells/floor with vertical support and setbacks.
    operation EstimateMassingStack2L19() : MassingReport {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let sun = BuildDirectionalSunBias(coords);
        let outer = BuildRadiusOuterMask(coords);
        let occ = RunMassing3DQaoa(
            edges,
            n,
            [14, 9],
            sun,
            outer,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.6,
            1.0,
            2.5,
            0.8
        );
        return ComputeMassingReport(n, edges, 2, occ);
    }
}
