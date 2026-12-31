namespace Hyquan.Quantum {
    open Microsoft.Quantum.Intrinsic;
    open Microsoft.Quantum.Measurement;

    /// Target material/bond-strength ratios derived from the 4-staggered-squares module geometry.
    newtype BondDesignSpec = (
        Stagger : Double,
        WeightOrth : Double,
        WeightDiag1 : Double,
        WeightDiag2 : Double,
        RatioDiag1ToOrth : Double,
        RatioDiag2ToOrth : Double
    );

    /// Computes normalized bond-strength ratios relative to the wide orthogonal face (2.0).
    function ComputeTargetBondRatios(stagger : Double) : BondDesignSpec {
        let wOrth = StaggerEdgeWeight(0, stagger);
        let wDiag1 = StaggerEdgeWeight(1, stagger);
        let wDiag2 = StaggerEdgeWeight(2, stagger);
        return BondDesignSpec(
            stagger,
            wOrth,
            wDiag1,
            wDiag2,
            wDiag1 / wOrth,
            wDiag2 / wOrth
        );
    }

    /// 6-qubit reversible-bond Hamiltonian for one anisotropic smart-tile module:
    ///   Qubits [0, 1] -> 2 Orth faces  (weight 2.0)
    ///   Qubits [2, 3] -> 2 Diag1 faces (weight 1.0 + stagger)
    ///   Qubits [4, 5] -> 2 Diag2 faces (weight 1.0 - stagger)
    ///
    /// Basis state |1> = bound, |0> = unbound.
    /// Energy per face f:  H_f = -(bindScale * w_f - trigger) * n_f
    ///   where n_f = (1 - Z_f) / 2.
    /// When trigger < bindScale * w_f, the face favors binding (|1>);
    /// when trigger > bindScale * w_f, the face releases (|0>).
    /// Sweeping `trigger` reveals the staged release hierarchy:
    ///   Diag2 releases first -> Diag1 second -> Orth last (structural backbone).
    operation ApplyReversibleBondCost(
        qs : Qubit[],
        stagger : Double,
        bindScale : Double,
        trigger : Double,
        cooperativity : Double,
        gamma : Double
    ) : Unit is Adj + Ctl {
        let weights = [
            StaggerEdgeWeight(0, stagger),
            StaggerEdgeWeight(0, stagger),
            StaggerEdgeWeight(1, stagger),
            StaggerEdgeWeight(1, stagger),
            StaggerEdgeWeight(2, stagger),
            StaggerEdgeWeight(2, stagger)
        ];

        for i in 0 .. 5 {
            let eff = bindScale * weights[i] - trigger;
            // -eff * (1 - Z_i) / 2 = const + (eff / 2) * Z_i
            Rz(gamma * eff, qs[i]);
        }

        // Cooperative coupling within opposite face pairs (locking both sides together)
        if cooperativity > 0.0 {
            let c = 0.5 * gamma * cooperativity;
            Rzz(-c, qs[0], qs[1]); // Orth pair
            Rzz(-c, qs[2], qs[3]); // Diag1 pair
            Rzz(-c, qs[4], qs[5]); // Diag2 pair
        }
    }

    /// Runs a 2-layer QAOA circuit over the 6 switchable faces of one smart-tile module
    /// and returns (boundFlags, spec) where boundFlags[i] == true means face i is locked.
    operation SampleSmartTileBondSwitch(
        stagger : Double,
        trigger : Double
    ) : (Bool[], BondDesignSpec) {
        let spec = ComputeTargetBondRatios(stagger);
        use qs = Qubit[6];
        for q in qs {
            H(q);
        }

        let gammas = [0.60, 1.05];
        let betas = [0.45, 0.25];
        for layer in 0 .. Length(gammas) - 1 {
            ApplyReversibleBondCost(qs, stagger, 1.0, trigger, 0.35, gammas[layer]);
            for q in qs {
                Rx(2.0 * betas[layer], q);
            }
        }

        let results = MResetEachZ(qs);
        mutable bound = [];
        for r in results {
            bound += [r == One];
        }
        return (bound, spec);
    }

    /// Preset demonstrating staged release at chiral stagger s = 0.5 (trigger = 1.0):
    ///   Orth (2.0 > 1.0) locks, Diag1 (1.5 > 1.0) locks, Diag2 (0.5 < 1.0) releases.
    operation SampleChiralStagedRelease() : (Bool[], BondDesignSpec) {
        return SampleSmartTileBondSwitch(0.5, 1.0);
    }
}
