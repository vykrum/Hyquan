namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Math;
    open Microsoft.Quantum.Measurement;

    newtype SolarMetrics = (
        TotalVoxels : Int,
        ShadedVoxels : Int,
        SunlitVoxels : Int,
        DualAspectVoxels : Int,
        MeanSkyViewFactor : Double,
        SolarEfficiency : Double
    );

    newtype WindVector2D = (
        DirX : Int,
        DirY : Int
    );

    function BuildShadowPairs(
        coords : PointyCoord[],
        sunDir : WindVector2D,
        levels : Int
    ) : (Int, Int, Int, Int)[] {
        let n = Length(coords);
        let (sx, sy) = sunDir!;
        mutable pairs = [];
        for zLow in 0 .. levels - 2 {
            for i in 0 .. n - 1 {
                let (xi, yi) = coords[i]!;
                for j in 0 .. n - 1 {
                    let (xj, yj) = coords[j]!;
                    let dx = xj - xi;
                    let dy = yj - yi;
                    if dx == sx and dy == sy {
                        pairs += [(zLow, i, zLow + 1, j)];
                    }
                    if zLow + 2 < levels and dx == 2 * sx and dy == 2 * sy {
                        pairs += [(zLow, i, zLow + 2, j)];
                    }
                }
            }
        }
        return pairs;
    }

    function BuildOppositeEdgePairs(
        coords : PointyCoord[],
        offsets : (Int, Int)[]
    ) : (Int, Int, Int)[] {
        let n = Length(coords);
        mutable triples = [];
        for i in 0 .. n - 1 {
            let (xi, yi) = coords[i]!;
            for d in 0 .. 2 {
                let (dx1, dy1) = offsets[d];
                let (dx2, dy2) = offsets[d + 3];
                mutable n1 = -1;
                mutable n2 = -1;
                for j in 0 .. n - 1 {
                    let (xj, yj) = coords[j]!;
                    if xj == xi + dx1 and yj == yi + dy1 {
                        n1 = j;
                    }
                    if xj == xi + dx2 and yj == yi + dy2 {
                        n2 = j;
                    }
                }
                if n1 >= 0 and n2 >= 0 {
                    triples += [(i, n1, n2)];
                }
            }
        }
        return triples;
    }

    operation ApplySelfShadingCost(
        qs : Qubit[],
        cellsPerLevel : Int,
        shadowPairs : (Int, Int, Int, Int)[],
        gamma : Double,
        shadePenalty : Double
    ) : Unit is Adj + Ctl {
        let coeff = 0.25 * gamma * shadePenalty;
        for (zLow, iLow, zHigh, iHigh) in shadowPairs {
            let qLow = qs[zLow * cellsPerLevel + iLow];
            let qHigh = qs[zHigh * cellsPerLevel + iHigh];
            Rz(-2.0 * coeff, qLow);
            Rz(-2.0 * coeff, qHigh);
            Rzz(2.0 * coeff, qLow, qHigh);
        }
    }

    function ComputeCellDegrees(cellsPerLevel : Int, edges : (Int, Int)[]) : Int[] {
        mutable deg = [0, size = cellsPerLevel];
        for (u, v) in edges {
            if u < cellsPerLevel and v < cellsPerLevel {
                deg w/= u <- deg[u] + 1;
                deg w/= v <- deg[v] + 1;
            }
        }
        return deg;
    }

    operation ApplySkyViewBias(
        qs : Qubit[],
        edges : (Int, Int)[],
        cellsPerLevel : Int,
        levels : Int,
        gamma : Double,
        skyWeight : Double
    ) : Unit is Adj + Ctl {
        let deg = ComputeCellDegrees(cellsPerLevel, edges);
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            let elevBoost = 1.0 + 0.35 * IntAsDouble(z);
            for i in 0 .. cellsPerLevel - 1 {
                let openSides = IntAsDouble(6 - deg[i]);
                let svf = (openSides / 6.0) * elevBoost;
                if AbsD(svf) > 1e-9 {
                    Rz(gamma * skyWeight * svf, qs[off + i]);
                }
            }
        }
    }

    operation ApplyCrossVentilationReward(
        qs : Qubit[],
        cellsPerLevel : Int,
        levels : Int,
        oppositeTriples : (Int, Int, Int)[],
        gamma : Double,
        ventWeight : Double
    ) : Unit is Adj + Ctl {
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            for (center, n1, n2) in oppositeTriples {
                let qc = qs[off + center];
                let q1 = qs[off + n1];
                let q2 = qs[off + n2];
                use oppOpen = Qubit[2];
                within {
                    X(q1);
                    X(q2);
                    CNOT(q1, oppOpen[0]);
                    CNOT(q2, oppOpen[1]);
                } apply {
                    Controlled R1([oppOpen[0], oppOpen[1]], (gamma * ventWeight, qc));
                }
            }
        }
    }

    operation ApplyPrevailingWindBias(
        qs : Qubit[],
        coords : PointyCoord[],
        wind : WindVector2D,
        levels : Int,
        gamma : Double,
        windWeight : Double
    ) : Unit is Adj + Ctl {
        let n = Length(coords);
        let (wx, wy) = wind!;
        for z in 0 .. levels - 1 {
            let off = z * n;
            let heightGain = 1.0 + 0.2 * IntAsDouble(z);
            for i in 0 .. n - 1 {
                let (x, y) = coords[i]!;
                let alignment = IntAsDouble(x * wx + y * wy);
                let score = alignment * heightGain;
                if AbsD(score) > 1e-9 {
                    Rz(gamma * windWeight * score * 0.1, qs[off + i]);
                }
            }
        }
    }

    function CountShadedVoxels(
        cellsPerLevel : Int,
        shadowPairs : (Int, Int, Int, Int)[],
        occ : Int[]
    ) : Int {
        let n = Length(occ);
        mutable shaded = [false, size = n];
        for (zLow, iLow, zHigh, iHigh) in shadowPairs {
            let lo = zLow * cellsPerLevel + iLow;
            let hi = zHigh * cellsPerLevel + iHigh;
            if lo < n and hi < n and occ[lo] == 1 and occ[hi] == 1 {
                shaded w/= lo <- true;
            }
        }
        mutable count = 0;
        for flag in shaded {
            if flag {
                count += 1;
            }
        }
        return count;
    }

    function CountDualAspectVoxels(
        cellsPerLevel : Int,
        levels : Int,
        oppositeTriples : (Int, Int, Int)[],
        occ : Int[]
    ) : Int {
        let n = Length(occ);
        mutable dual = 0;
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            mutable marked = [false, size = cellsPerLevel];
            for (c, n1, n2) in oppositeTriples {
                let idxC = off + c;
                let idx1 = off + n1;
                let idx2 = off + n2;
                if idxC < n and idx1 < n and idx2 < n
                    and occ[idxC] == 1 and occ[idx1] == 0 and occ[idx2] == 0 {
                    marked w/= c <- true;
                }
            }
            for flag in marked {
                if flag {
                    dual += 1;
                }
            }
        }
        return dual;
    }

    function ComputeMeanSkyViewFactor(
        cellsPerLevel : Int,
        edges : (Int, Int)[],
        levels : Int,
        occ : Int[]
    ) : Double {
        mutable deg = [0, size = cellsPerLevel];
        for (u, v) in edges {
            if u < cellsPerLevel and v < cellsPerLevel {
                deg w/= u <- deg[u] + 1;
                deg w/= v <- deg[v] + 1;
            }
        }
        mutable sumSvf = 0.0;
        mutable count = 0;
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            for i in 0 .. cellsPerLevel - 1 {
                if off + i < Length(occ) and occ[off + i] == 1 {
                    mutable occNbrs = 0;
                    for (u, v) in edges {
                        if u == i and occ[off + v] == 1 {
                            occNbrs += 1;
                        } elif v == i and occ[off + u] == 1 {
                            occNbrs += 1;
                        }
                    }
                    let openHoriz = 6 - occNbrs;
                    let roofOpen = if z == levels - 1 {
                        1.0
                    } elif occ[(z + 1) * cellsPerLevel + i] == 0 {
                        1.0
                    } else {
                        0.0
                    };
                    let svf = (IntAsDouble(openHoriz) + 2.0 * roofOpen) / 8.0;
                    sumSvf += svf;
                    count += 1;
                }
            }
        }
        if count == 0 {
            return 0.0;
        }
        return sumSvf / IntAsDouble(count);
    }

    function EvaluateSolarAndWindMetrics(
        coords : PointyCoord[],
        edges : (Int, Int)[],
        levels : Int,
        sunDir : WindVector2D,
        occ : Int[]
    ) : SolarMetrics {
        let n = Length(coords);
        let vrOffsets = [(2, 0), (1, 2), (-1, 2), (-2, 0), (-1, -2), (1, -2)];
        let shadows = BuildShadowPairs(coords, sunDir, levels);
        let opp = BuildOppositeEdgePairs(coords, vrOffsets);
        mutable total = 0;
        for v in occ {
            if v == 1 {
                total += 1;
            }
        }
        let shaded = CountShadedVoxels(n, shadows, occ);
        let sunlit = total - shaded;
        let dual = CountDualAspectVoxels(n, levels, opp, occ);
        let svf = ComputeMeanSkyViewFactor(n, edges, levels, occ);
        let eff = if total > 0 {
            IntAsDouble(sunlit) / IntAsDouble(total)
        } else {
            0.0
        };
        return SolarMetrics(total, shaded, sunlit, dual, svf, eff);
    }

    operation RunDaylightWindMassingQaoa(
        coords : PointyCoord[],
        edges : (Int, Int)[],
        levelTargets : Int[],
        sunDir : WindVector2D,
        windDir : WindVector2D,
        gammas : Double[],
        betas : Double[],
        shadePenalty : Double,
        skyWeight : Double,
        windWeight : Double,
        overhangPenalty : Double,
        ventWeight : Double
    ) : Int[] {
        let n = Length(coords);
        let levels = Length(levelTargets);
        let vrOffsets = [(2, 0), (1, 2), (-1, 2), (-2, 0), (-1, -2), (1, -2)];
        let shadows = BuildShadowPairs(coords, sunDir, levels);
        let opp = BuildOppositeEdgePairs(coords, vrOffsets);
        let totalQubits = n * levels;
        use qs = Qubit[totalQubits];

        for z in 0 .. levels - 1 {
            let off = z * n;
            PrepareDickeState(qs[off .. off + n - 1], levelTargets[z]);
        }

        for layer in 0 .. Length(gammas) - 1 {
            let g = gammas[layer];
            let b = betas[layer];
            Apply3DCompactnessCost(qs, edges, n, levels, g, 0.5, 0.8);
            ApplyVerticalSupportBias(qs, n, levels, g, overhangPenalty);
            ApplySelfShadingCost(qs, n, shadows, g, shadePenalty);
            ApplySkyViewBias(qs, edges, n, levels, g, skyWeight);
            ApplyPrevailingWindBias(qs, coords, windDir, levels, g, windWeight);
            if Length(opp) > 0 and AbsD(ventWeight) > 1e-9 {
                ApplyCrossVentilationReward(qs, n, levels, opp, g, ventWeight);
            }
            ApplyLayeredXYMixer(qs, edges, n, levels, b);
        }

        mutable occ = [];
        for r in MResetEachZ(qs) {
            occ += [if r == One { 1 } else { 0 }];
        }
        return occ;
    }

    operation SampleVentilatedTower2L7() : SolarMetrics {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let sun = WindVector2D(1, 2);
        let wind = WindVector2D(2, 0);
        let occ = RunDaylightWindMassingQaoa(
            coords,
            edges,
            [5, 3],
            sun,
            wind,
            [-0.35, 0.70],
            [0.12, -0.10],
            1.2,
            0.7,
            0.4,
            2.5,
            0.5
        );
        return EvaluateSolarAndWindMetrics(coords, edges, 2, sun, occ);
    }

    operation EstimateSolarMassing3L7() : SolarMetrics {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let sun = WindVector2D(1, 2);
        let wind = WindVector2D(2, 0);
        let occ = RunDaylightWindMassingQaoa(
            coords,
            edges,
            [6, 4, 2],
            sun,
            wind,
            [-0.35, 0.70],
            [0.12, -0.10],
            1.2,
            0.7,
            0.4,
            2.5,
            0.5
        );
        return EvaluateSolarAndWindMetrics(coords, edges, 3, sun, occ);
    }

    operation EstimateSolarMassing2L19() : SolarMetrics {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        let sun = WindVector2D(1, 2);
        let wind = WindVector2D(2, 0);
        let occ = RunDaylightWindMassingQaoa(
            coords,
            edges,
            [14, 9],
            sun,
            wind,
            [-0.35, 0.70],
            [0.12, -0.10],
            1.2,
            0.7,
            0.4,
            2.5,
            0.0
        );
        return EvaluateSolarAndWindMetrics(coords, edges, 2, sun, occ);
    }
}
