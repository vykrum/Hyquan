namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Weight vector defining a single archetype point on the multi-objective 3D massing Pareto frontier.
    newtype MassingObjectiveWeights = (
        CompactWeight : Double,
        VerticalWeight : Double,
        OverhangPenalty : Double,
        SolarWeight : Double,
        ShadePenalty : Double,
        WindWeight : Double,
        SetbackWeight : Double
    );

    /// Combined multi-objective result returned for a single Pareto frontier archetype.
    newtype ParetoPointResult = (
        Archetype : String,
        Massing : MassingReport,
        Solar : SolarMetrics
    );

    /// Canonical archetype weight presets for Pareto-frontier exploration.
    function CompactTowerWeights() : MassingObjectiveWeights {
        return MassingObjectiveWeights(1.5, 1.5, 3.5, 0.2, 0.3, 0.1, 0.4);
    }

    function SolarTerraceWeights() : MassingObjectiveWeights {
        return MassingObjectiveWeights(0.4, 0.8, 2.5, 1.8, 1.8, 0.4, 1.4);
    }

    function VentilatedSlabWeights() : MassingObjectiveWeights {
        return MassingObjectiveWeights(0.3, 0.6, 2.0, 0.6, 0.8, 1.8, 0.6);
    }

    /// Runs one combined multi-objective 3D volumetric massing QAOA sample for a given weight vector.
    /// Combines Massing3D (3D compactness + gravity support + setbacks) with DaylightAndWind
    /// (self-shading + sky-view factor + prevailing wind alignment) over exact per-level Dicke states.
    operation SampleParetoMassingArchetype(
        archetype : String,
        coords : PointyCoord[],
        edges : (Int, Int)[],
        levelTargets : Int[],
        weights : MassingObjectiveWeights,
        sunDir : WindVector2D,
        windDir : WindVector2D
    ) : ParetoPointResult {
        let (wComp, wVert, wOh, wSun, wShade, wWind, wSetback) = weights!;
        let n = Length(coords);
        let levels = Length(levelTargets);
        let shadows = BuildShadowPairs(coords, sunDir, levels);
        let sunBias = BuildDirectionalSunBias(coords);
        let outer = BuildRadiusOuterMask(coords);

        use qs = Qubit[n * levels];
        for z in 0 .. levels - 1 {
            let off = z * n;
            PrepareDickeState(qs[off .. off + n - 1], levelTargets[z]);
        }

        // Tuned overhang-safe angles from statevector sweep (pZeroOh = 91.3% on 3L4).
        let gammas = [-0.25, -0.50];
        let betas = [0.25, 0.12];
        for layer in 0 .. 1 {
            let g = gammas[layer];
            let b = betas[layer];
            Apply3DCompactnessCost(qs, edges, n, levels, g, wComp, wVert);
            ApplyVerticalSupportBias(qs, n, levels, g, wOh);
            ApplySolarEnvelopeBias(qs, n, levels, sunBias, outer, g, wSetback);
            ApplySelfShadingCost(qs, n, shadows, g, wShade);
            ApplySkyViewBias(qs, edges, n, levels, g, wSun);
            ApplyPrevailingWindBias(qs, coords, windDir, levels, g, wWind);
            ApplyLayeredXYMixer(qs, edges, n, levels, b);
        }

        mutable occ = [];
        for r in MResetEachZ(qs) {
            occ += [if r == One { 1 } else { 0 }];
        }
        let mRep = ComputeMassingReport(n, edges, levels, occ);
        let sRep = EvaluateSolarAndWindMetrics(coords, edges, levels, sunDir, occ);
        return ParetoPointResult(archetype, mRep, sRep);
    }

    /// Runs all 3 canonical archetypes on the 14-qubit 2-level hex tower ([5, 3] cells/floor)
    /// and returns a 3-point Pareto frontier comparing compact tower vs. solar terrace vs. wind slab.
    operation SampleParetoFrontier2L7() : ParetoPointResult[] {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        let sun = WindVector2D(1, 2);
        let wind = WindVector2D(2, 0);
        let p1 = SampleParetoMassingArchetype("CompactTower", coords, edges, [5, 3], CompactTowerWeights(), sun, wind);
        let p2 = SampleParetoMassingArchetype("SolarTerrace", coords, edges, [5, 3], SolarTerraceWeights(), sun, wind);
        let p3 = SampleParetoMassingArchetype("VentilatedSlab", coords, edges, [5, 3], VentilatedSlabWeights(), sun, wind);
        return [p1, p2, p3];
    }

    /// Resource-estimation entry point (21 qubits): 3-story stepped solar terrace archetype.
    operation EstimateParetoSolarTerrace3L7() : ParetoPointResult {
        let patch = BuildPointyPatch(1);
        let (coords, edges) = patch!;
        return SampleParetoMassingArchetype(
            "SolarTerrace3L7",
            coords,
            edges,
            [6, 4, 2],
            SolarTerraceWeights(),
            WindVector2D(1, 2),
            WindVector2D(2, 0)
        );
    }
}
