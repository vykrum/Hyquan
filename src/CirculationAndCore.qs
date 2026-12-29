namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Math;
    open Microsoft.Quantum.Measurement;

    newtype CirculationReport = (
        CoreCellIndices : Int[],
        MeanTravelSteps : Double,
        MaxTravelSteps : Int,
        ShaftAligned : Bool,
        EgressCompliant : Bool
    );

    function ComputeAllPairsDistances(
        numCells : Int,
        edges : (Int, Int)[]
    ) : Int[][] {
        let inf = numCells + 100;
        mutable dist = [];
        for i in 0 .. numCells - 1 {
            mutable row = [inf, size = numCells];
            row w/= i <- 0;
            dist += [row];
        }
        for (u, v) in edges {
            if u < numCells and v < numCells {
                mutable ru = dist[u];
                ru w/= v <- 1;
                dist w/= u <- ru;

                mutable rv = dist[v];
                rv w/= u <- 1;
                dist w/= v <- rv;
            }
        }
        for k in 0 .. numCells - 1 {
            for i in 0 .. numCells - 1 {
                let dik = dist[i][k];
                for j in 0 .. numCells - 1 {
                    let cand = dik + dist[k][j];
                    if cand < dist[i][j] {
                        mutable ri = dist[i];
                        ri w/= j <- cand;
                        dist w/= i <- ri;
                    }
                }
            }
        }
        return dist;
    }

    function ComputeNodeEccentricities(
        numCells : Int,
        edges : (Int, Int)[]
    ) : Int[] {
        let dist = ComputeAllPairsDistances(numCells, edges);
        mutable ecc = [0, size = numCells];
        for i in 0 .. numCells - 1 {
            mutable maxD = 0;
            for j in 0 .. numCells - 1 {
                let d = dist[i][j];
                if d > maxD and d < numCells + 50 {
                    maxD = d;
                }
            }
            ecc w/= i <- maxD;
        }
        return ecc;
    }

    function ComputeNodeMeanDistances(
        numCells : Int,
        edges : (Int, Int)[]
    ) : Double[] {
        let dist = ComputeAllPairsDistances(numCells, edges);
        mutable means = [0.0, size = numCells];
        for i in 0 .. numCells - 1 {
            mutable total = 0;
            mutable reach = 0;
            for j in 0 .. numCells - 1 {
                let d = dist[i][j];
                if j != i and d < numCells + 50 {
                    total += d;
                    reach += 1;
                }
            }
            let mean = if reach > 0 {
                IntAsDouble(total) / IntAsDouble(reach)
            } else {
                0.0
            };
            means w/= i <- mean;
        }
        return means;
    }

    operation ApplyCoreTravelCost(
        qs : Qubit[],
        meanDists : Double[],
        gamma : Double,
        travelWeight : Double
    ) : Unit is Adj + Ctl {
        let n = Length(qs);
        for i in 0 .. n - 1 {
            let w = travelWeight * meanDists[i];
            if AbsD(w) > 1e-9 {
                Rz(-gamma * w, qs[i]);
            }
        }
    }

    operation ApplyCoreEgressBias(
        qs : Qubit[],
        eccentricities : Int[],
        maxAllowedSteps : Int,
        gamma : Double,
        egressPenalty : Double
    ) : Unit is Adj + Ctl {
        let n = Length(qs);
        for i in 0 .. n - 1 {
            let excess = eccentricities[i] - maxAllowedSteps;
            if excess > 0 {
                let pen = egressPenalty * IntAsDouble(excess);
                Rz(-gamma * pen, qs[i]);
            }
        }
    }

    operation ApplyCoreShaftContinuityReward(
        qs : Qubit[],
        cellsPerLevel : Int,
        levels : Int,
        gamma : Double,
        shaftWeight : Double
    ) : Unit is Adj + Ctl {
        let theta = -0.5 * gamma * shaftWeight;
        for z in 0 .. levels - 2 {
            let lowOff = z * cellsPerLevel;
            let highOff = (z + 1) * cellsPerLevel;
            for i in 0 .. cellsPerLevel - 1 {
                Rzz(theta, qs[lowOff + i], qs[highOff + i]);
            }
        }
    }

    operation ApplyMultiCoreSeparationPenalty(
        qs : Qubit[],
        edges : (Int, Int)[],
        gamma : Double,
        sepPenalty : Double
    ) : Unit is Adj + Ctl {
        let theta = 0.25 * gamma * sepPenalty;
        for (u, v) in edges {
            Rz(-2.0 * theta, qs[u]);
            Rz(-2.0 * theta, qs[v]);
            Rzz(2.0 * theta, qs[u], qs[v]);
        }
    }

    operation ApplySingleCoreGroverOracle(
        reg : Qubit[],
        eccentricities : Int[],
        boundarySize : Int,
        maxAllowedSteps : Int
    ) : Unit is Adj + Ctl {
        use phaseTarget = Qubit();
        within {
            X(phaseTarget);
            H(phaseTarget);
        } apply {
            for i in 0 .. boundarySize - 1 {
                if i < Length(eccentricities) and eccentricities[i] <= maxAllowedSteps {
                    ApplyOnInt(i, X, reg, phaseTarget);
                }
            }
        }
    }

    operation RunCorePlacementGrover(
        numCells : Int,
        edges : (Int, Int)[],
        maxAllowedSteps : Int,
        iterations : Int
    ) : Int {
        let ecc = ComputeNodeEccentricities(numCells, edges);
        let w = CeilLog2(numCells);
        use reg = Qubit[w];
        for q in reg {
            H(q);
        }
        for _ in 1 .. iterations {
            ApplySingleCoreGroverOracle(reg, ecc, numCells, maxAllowedSteps);
            ApplyBaseGroverDiffusion(reg);
        }
        return ResultArrayAsInt(MResetEachZ(reg));
    }

    operation RunStackedCorePlacementQaoa(
        cellsPerLevel : Int,
        edges : (Int, Int)[],
        levels : Int,
        maxAllowedSteps : Int,
        gammas : Double[],
        betas : Double[],
        travelWeight : Double,
        egressPenalty : Double,
        shaftWeight : Double
    ) : Int[] {
        let meanDists = ComputeNodeMeanDistances(cellsPerLevel, edges);
        let ecc = ComputeNodeEccentricities(cellsPerLevel, edges);
        let totalQubits = cellsPerLevel * levels;
        use qs = Qubit[totalQubits];

        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            PrepareDickeState(qs[off .. off + cellsPerLevel - 1], 1);
        }

        for layer in 0 .. Length(gammas) - 1 {
            let g = gammas[layer];
            let b = betas[layer];
            for z in 0 .. levels - 1 {
                let off = z * cellsPerLevel;
                let slice = qs[off .. off + cellsPerLevel - 1];
                ApplyCoreTravelCost(slice, meanDists, g, travelWeight);
                ApplyCoreEgressBias(slice, ecc, maxAllowedSteps, g, egressPenalty);
            }
            ApplyCoreShaftContinuityReward(qs, cellsPerLevel, levels, g, shaftWeight);
            ApplyLayeredXYMixer(qs, edges, cellsPerLevel, levels, b);
        }

        mutable coreIdx = [];
        for z in 0 .. levels - 1 {
            let off = z * cellsPerLevel;
            let bits = MResetEachZ(qs[off .. off + cellsPerLevel - 1]);
            mutable picked = 0;
            for i in 0 .. cellsPerLevel - 1 {
                if bits[i] == One {
                    picked = i;
                }
            }
            coreIdx += [picked];
        }
        return coreIdx;
    }

    function EvaluateCirculationReport(
        cellsPerLevel : Int,
        edges : (Int, Int)[],
        coreIndices : Int[],
        maxAllowedSteps : Int
    ) : CirculationReport {
        let meanDists = ComputeNodeMeanDistances(cellsPerLevel, edges);
        let ecc = ComputeNodeEccentricities(cellsPerLevel, edges);
        mutable sumMean = 0.0;
        mutable worstMax = 0;
        mutable aligned = true;
        let levels = Length(coreIndices);

        for z in 0 .. levels - 1 {
            let c = coreIndices[z];
            if c >= 0 and c < cellsPerLevel {
                sumMean += meanDists[c];
                if ecc[c] > worstMax {
                    worstMax = ecc[c];
                }
            }
            if z > 0 and c != coreIndices[0] {
                aligned = false;
            }
        }
        let avgMean = if levels > 0 {
            sumMean / IntAsDouble(levels)
        } else {
            0.0
        };
        let compliant = worstMax <= maxAllowedSteps;
        return CirculationReport(coreIndices, avgMean, worstMax, aligned, compliant);
    }

    operation RunDualCorePlacementQaoa(
        numCells : Int,
        edges : (Int, Int)[],
        maxAllowedSteps : Int,
        gammas : Double[],
        betas : Double[],
        travelWeight : Double,
        sepPenalty : Double
    ) : Int[] {
        let meanDists = ComputeNodeMeanDistances(numCells, edges);
        let ecc = ComputeNodeEccentricities(numCells, edges);
        use qs = Qubit[numCells];
        PrepareDickeState(qs, 2);
        for layer in 0 .. Length(gammas) - 1 {
            let g = gammas[layer];
            let b = betas[layer];
            ApplyCoreTravelCost(qs, meanDists, g, travelWeight);
            ApplyCoreEgressBias(qs, ecc, maxAllowedSteps, g, 1.5);
            ApplyMultiCoreSeparationPenalty(qs, edges, g, sepPenalty);
            ApplyXYMixer(qs, edges, b);
        }
        let bits = MResetEachZ(qs);
        mutable picked = [];
        for i in 0 .. numCells - 1 {
            if bits[i] == One {
                picked += [i];
            }
        }
        return picked;
    }

    operation SampleCorePlacement7() : CirculationReport {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let picked = RunCorePlacementGrover(Length(coords), edges, 1, 2);
        return EvaluateCirculationReport(Length(coords), edges, [picked], 1);
    }

    operation SampleStackedCore2L7() : CirculationReport {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let cores = RunStackedCorePlacementQaoa(
            n,
            edges,
            2,
            1,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.8,
            2.0,
            2.5
        );
        return EvaluateCirculationReport(n, edges, cores, 1);
    }

    operation EstimateCorePlacement19() : CirculationReport {
        let patch = BuildPointyPatch(2);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let cores = RunDualCorePlacementQaoa(
            n,
            edges,
            2,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.7,
            1.8
        );
        return EvaluateCirculationReport(n, edges, cores, 2);
    }

    operation EstimateStackedCore3L7() : CirculationReport {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let n = Length(coords);
        let cores = RunStackedCorePlacementQaoa(
            n,
            edges,
            3,
            1,
            [-0.35, 0.70],
            [0.12, -0.10],
            0.8,
            2.0,
            2.5
        );
        return EvaluateCirculationReport(n, edges, cores, 1);
    }
}
