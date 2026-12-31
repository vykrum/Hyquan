namespace Hyquan.Quantum {
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Real programme specification extracted from a Hugging Face Hywe syntax definition
    /// (L0(Q=...)(1/area/label)(1.1/area/label)...).
    newtype HfProgramSpec = (
        Id : String,
        IsFlatTop : Bool,
        Labels : String[],
        Areas : Int[],
        ParentLinks : (Int, Int)[]
    );

    /// HF dataset record `hf-iss-vr` (VRCCNE, radial 5-space layout):
    ///   L0(Q=VRCCNE/...)(1/75/Dock)(1.1/117/Logistics)(1.2/119/Lab)(1.3/128/Habitation)(1.4/142/Power)
    function BuildHfIssVrSpec() : HfProgramSpec {
        return HfProgramSpec(
            "hf-iss-vr",
            false,
            ["Dock", "Logistics", "Lab", "Habitation", "Power"],
            [75, 117, 119, 128, 142],
            [(0, 1), (0, 2), (0, 3), (0, 4)]
        );
    }

    /// HF dataset record `hf-microliving-vr` (VRCCNE, 5-space core hub slice):
    ///   (1/35/CommunalKitchen)(1.1/30/CoworkingLounge)(1.1.1/12/MicroPodA)(1.1.2/12/MicroPodB)(1.2/18/LaundryHub)
    function BuildHfMicrolivingCoreSpec() : HfProgramSpec {
        return HfProgramSpec(
            "hf-microliving-vr-core",
            false,
            ["CommunalKitchen", "CoworkingLounge", "MicroPodA", "MicroPodB", "LaundryHub"],
            [35, 30, 12, 12, 18],
            [(0, 1), (1, 2), (1, 3), (0, 4)]
        );
    }

    /// HF dataset record `hf-iss-confined-hr` (HRCCNW, bounded 5-space layout):
    ///   L0(Q=HRCCNW/...)(1/105/Dock)(1.1/85/Logistics)(1.2/95/Lab)(1.3/65/Habitation)(1.4/75/Power)
    function BuildHfIssConfinedHrSpec() : HfProgramSpec {
        return HfProgramSpec(
            "hf-iss-confined-hr",
            true,
            ["Dock", "Logistics", "Lab", "Habitation", "Power"],
            [105, 85, 95, 65, 75],
            [(0, 1), (0, 2), (0, 3), (0, 4)]
        );
    }

    /// HF dataset record `hf-residence3br-hr` (HRCCNW, 5-space public core slice):
    ///   (1/12/Foyer)(1.1/12/Living)(1.1.1/18/Dining)(1.1.1.1/15/Kitchen)(1.2/12/Study)
    function BuildHfResidence3BrCoreSpec() : HfProgramSpec {
        return HfProgramSpec(
            "hf-residence3br-hr-core",
            true,
            ["Foyer", "Living", "Dining", "Kitchen", "Study"],
            [12, 12, 18, 15, 12],
            [(0, 1), (1, 2), (2, 3), (0, 4)]
        );
    }

    /// Applies an HF-dataset-derived QAOA phase cost over one qubit per room (active/placed)
    /// or one qubit per space-link slot, weighting each room by its real HF target area ratio
    /// and rewarding satisfied parent-child adjacency links from the Hywe syntax tree.
    operation ApplyHfProgramCost(
        qs : Qubit[],
        spec : HfProgramSpec,
        gamma : Double,
        linkReward : Double
    ) : Unit is Adj + Ctl {
        let (_, _, _, areas, links) = spec!;
        mutable maxArea = 1;
        for a in areas {
            if a > maxArea {
                maxArea = a;
            }
        }

        // Single-qubit area-weight bias derived directly from HF Hywe syntax areas
        for i in 0 .. Length(qs) - 1 {
            let normArea = IntAsDouble(areas[i]) / IntAsDouble(maxArea);
            Rz(gamma * normArea, qs[i]);
        }

        // Two-qubit parent-child adjacency coupling from the exact Hywe syntax tree
        for (parentIdx, childIdx) in links {
            if parentIdx < Length(qs) and childIdx < Length(qs) {
                let theta = 0.5 * gamma * linkReward;
                Rzz(-theta, qs[parentIdx], qs[childIdx]);
            }
        }
    }

    /// Runs a 2-layer QAOA circuit parameterized directly by a real HF dataset `HfProgramSpec`
    /// and returns `(selectedLabels, satisfiedLinks, totalLinks)`.
    operation RunHfProgramQaoa(spec : HfProgramSpec) : (String[], Int, Int) {
        let (_, _, labels, _, links) = spec!;
        let n = Length(labels);
        use qs = Qubit[n];
        for q in qs {
            H(q);
        }

        let gammas = [0.45, 0.85];
        let betas = [0.35, 0.20];
        for layer in 0 .. Length(gammas) - 1 {
            ApplyHfProgramCost(qs, spec, gammas[layer], 1.25);
            for q in qs {
                Rx(2.0 * betas[layer], q);
            }
        }

        let res = MResetEachZ(qs);
        mutable active = [false, size = n];
        mutable selected = [];
        for i in 0 .. n - 1 {
            if res[i] == One {
                active w/= i <- true;
                selected += [labels[i]];
            }
        }

        mutable met = 0;
        for (p, c) in links {
            if p < n and c < n and active[p] and active[c] {
                met += 1;
            }
        }
        return (selected, met, Length(links));
    }

    /// Real HF dataset entry point: ISS Radial (VRCCNE, 5 rooms, 5 qubits).
    operation SampleHfIssVr() : (String[], Int, Int) {
        return RunHfProgramQaoa(BuildHfIssVrSpec());
    }

    /// Real HF dataset entry point: Micro-Living Hub core (VRCCNE, 5 rooms, 5 qubits).
    operation SampleHfMicrolivingCore() : (String[], Int, Int) {
        return RunHfProgramQaoa(BuildHfMicrolivingCoreSpec());
    }

    /// Real HF dataset entry point: Confined ISS Hex (HRCCNW, 5 rooms, 5 qubits).
    operation SampleHfIssConfinedHr() : (String[], Int, Int) {
        return RunHfProgramQaoa(BuildHfIssConfinedHrSpec());
    }

    /// Real HF dataset entry point: 3BR Residence public core (HRCCNW, 5 rooms, 5 qubits).
    operation SampleHfResidence3BrCore() : (String[], Int, Int) {
        return RunHfProgramQaoa(BuildHfResidence3BrCoreSpec());
    }
}
