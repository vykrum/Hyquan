namespace Hyquan.Quantum {
    open Microsoft.Quantum.Intrinsic;

    /// Applies `op` to `target` conditioned on `control` encoding `state` in little-endian binary.
    /// Uses `within / apply` so temporary X-masks on zero bits are automatically uncomputed.
    operation ApplyOnInt(
        state : Int,
        op : (Qubit => Unit is Adj + Ctl),
        control : Qubit[],
        target : Qubit
    ) : Unit is Adj + Ctl {
        within {
            for i in 0 .. Length(control) - 1 {
                if ((state >>> i) &&& 1) == 0 {
                    X(control[i]);
                }
            }
        } apply {
            Controlled op(control, target);
        }
    }
}
