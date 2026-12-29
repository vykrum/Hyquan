namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Intrinsic;

    /// Syntax-independent intermediate representation (IR) for a single hierarchical branch problem.
    /// Any future classical Hywe syntax parser compiles a Lexel branch `(parent -> K children)`
    /// into this record—keeping string parsing strictly classical and Q# solvers strictly geometric.
    newtype BranchProblem = (
        FlatTop : Bool,
        BoundarySize : Int,
        ChildCount : Int,
        TargetCells : Int[],
        RequiredSiblingEdges : (Int, Int)[],
        MinGap : Int,
        MaxAdjDist : Int
    );

    /// Output returned by any Hyquan branch solver, tagged with orientation so VR/HR cannot be mixed.
    newtype BranchSolution = (
        FlatTop : Bool,
        SelectedBaseIndices : Int[]
    );

    /// Computes ceil(log2(n)) for n >= 1 using pure integer shifts (no floating-point rounding).
    function CeilLog2(n : Int) : Int {
        if n <= 1 {
            return 1;
        }
        mutable bits = 0;
        mutable v = n - 1;
        while v > 0 {
            bits += 1;
            v >>>= 1;
        }
        return bits;
    }

    /// Computes the total search register qubit count K * ceil(log2(M)) for a BranchProblem.
    function BranchSearchQubits(problem : BranchProblem) : Int {
        let (_, boundarySize, childCount, _, _, _, _) = problem!;
        return childCount * CeilLog2(boundarySize);
    }

    /// Dispatches a BranchProblem to the appropriate Grover base-selection solver in BaseSelector.qs.
    /// - When RequiredSiblingEdges is empty, uses the shallow RunBaseSelectorGrover.
    /// - Otherwise, uses RunAdjacencyGraphBaseSelectorGrover enforcing cyclic sibling proximity.
    operation SolveBranchGrover(problem : BranchProblem, iterations : Int) : BranchSolution {
        let (flatTop, boundarySize, childCount, _, reqEdges, minGap, maxAdjDist) = problem!;
        let indexBits = CeilLog2(boundarySize);
        let indices =
            if IsEmpty(reqEdges) {
                RunBaseSelectorGrover(childCount, indexBits, boundarySize, minGap, iterations)
            } else {
                RunAdjacencyGraphBaseSelectorGrover(
                    childCount,
                    indexBits,
                    boundarySize,
                    minGap,
                    reqEdges,
                    maxAdjDist,
                    iterations
                )
            };
        return BranchSolution(flatTop, indices);
    }

    /// Runnable prototype: 4-child branch with 4-edge ring [(0,1);(1,2);(2,3);(0,3)] on M=12 boundary (16 qubits).
    operation SampleBranchRing4() : BranchSolution {
        let problem = BranchProblem(
            false,
            12,
            4,
            [25, 25, 25, 25],
            [(0, 1), (1, 2), (2, 3), (0, 3)],
            2,
            4
        );
        return SolveBranchGrover(problem, 3);
    }

    /// Resource-estimation target: large 5-child branch on M=64 boundary without sibling ring (30 qubits).
    operation EstimateBranchLargeVR() : BranchSolution {
        let problem = BranchProblem(
            false,
            64,
            5,
            [20, 20, 20, 20, 20],
            [],
            1,
            0
        );
        return SolveBranchGrover(problem, 1);
    }

    /// Resource-estimation target: large 5-child flat-top (HR) branch on M=64 boundary (30 qubits).
    operation EstimateBranchLargeHR() : BranchSolution {
        let problem = BranchProblem(
            true,
            64,
            5,
            [20, 20, 20, 20, 20],
            [],
            1,
            0
        );
        return SolveBranchGrover(problem, 1);
    }
}
