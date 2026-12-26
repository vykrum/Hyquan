namespace Hyquan.Quantum {
    /// Fixed classical axioms replicated from Hywe.Core (2026.12.20):
    /// - 24 canonical sequence operators (Q24: 0..11 Vertical, 12..23 Horizontal)
    /// - 6-neighbor relative (dx, dy) offsets per sequence
    /// - Lattice parity validation and snapping
    function SqnCount() : Int {
        24
    }

    function IsVerticalSqn(sqn : Int) : Bool {
        sqn >= 0 and sqn < 12
    }

    function SqnName(sqn : Int) : String {
        let names = [
            "VRCWEE", "VRCCEE", "VRCWSE", "VRCCSE", "VRCWSW", "VRCCSW",
            "VRCWWW", "VRCCWW", "VRCWNW", "VRCCNW", "VRCWNE", "VRCCNE",
            "HRCWNN", "HRCCNN", "HRCWNE", "HRCCNE", "HRCWSE", "HRCCSE",
            "HRCWSS", "HRCCSS", "HRCWSW", "HRCCSW", "HRCWNW", "HRCCNW"
        ];
        names[sqn]
    }

    /// Returns the 7 (dx, dy) offsets for the given sequence index (0..23):
    /// index 0 is (0, 0) center, indices 1..6 are the 6 neighbors in sequence order.
    function SequenceOffsets(sqn : Int) : (Int, Int)[] {
        let table = [
            [(0,0), (2,0), (1,-2), (-1,-2), (-2,0), (-1,2), (1,2)],     // 0:  VRCWEE
            [(0,0), (2,0), (1,2), (-1,2), (-2,0), (-1,-2), (1,-2)],     // 1:  VRCCEE
            [(0,0), (1,-2), (-1,-2), (-2,0), (-1,2), (1,2), (2,0)],     // 2:  VRCWSE
            [(0,0), (1,-2), (2,0), (1,2), (-1,2), (-2,0), (-1,-2)],     // 3:  VRCCSE
            [(0,0), (-1,-2), (-2,0), (-1,2), (1,2), (2,0), (1,-2)],     // 4:  VRCWSW
            [(0,0), (-1,-2), (1,-2), (2,0), (1,2), (-1,2), (-2,0)],     // 5:  VRCCSW
            [(0,0), (-2,0), (-1,2), (1,2), (2,0), (1,-2), (-1,-2)],     // 6:  VRCWWW
            [(0,0), (-2,0), (-1,-2), (1,-2), (2,0), (1,2), (-1,2)],     // 7:  VRCCWW
            [(0,0), (-1,2), (1,2), (2,0), (1,-2), (-1,-2), (-2,0)],     // 8:  VRCWNW
            [(0,0), (-1,2), (-2,0), (-1,-2), (1,-2), (2,0), (1,2)],     // 9:  VRCCNW
            [(0,0), (1,2), (2,0), (1,-2), (-1,-2), (-2,0), (-1,2)],     // 10: VRCWNE
            [(0,0), (1,2), (-1,2), (-2,0), (-1,-2), (1,-2), (2,0)],     // 11: VRCCNE
            [(0,0), (0,2), (2,1), (2,-1), (0,-2), (-2,-1), (-2,1)],     // 12: HRCWNN
            [(0,0), (0,2), (-2,1), (-2,-1), (0,-2), (2,-1), (2,1)],     // 13: HRCCNN
            [(0,0), (2,1), (2,-1), (0,-2), (-2,-1), (-2,1), (0,2)],     // 14: HRCWNE
            [(0,0), (2,1), (0,2), (-2,1), (-2,-1), (0,-2), (2,-1)],     // 15: HRCCNE
            [(0,0), (2,-1), (0,-2), (-2,-1), (-2,1), (0,2), (2,1)],     // 16: HRCWSE
            [(0,0), (2,-1), (2,1), (0,2), (-2,1), (-2,-1), (0,-2)],     // 17: HRCCSE
            [(0,0), (0,-2), (-2,-1), (-2,1), (0,2), (2,1), (2,-1)],     // 18: HRCWSS
            [(0,0), (0,-2), (2,-1), (2,1), (0,2), (-2,1), (-2,-1)],     // 19: HRCCSS
            [(0,0), (-2,-1), (-2,1), (0,2), (2,1), (2,-1), (0,-2)],     // 20: HRCWSW
            [(0,0), (-2,-1), (0,-2), (2,-1), (2,1), (0,2), (-2,1)],     // 21: HRCCSW
            [(0,0), (-2,1), (0,2), (2,1), (2,-1), (0,-2), (-2,-1)],     // 22: HRCWNW
            [(0,0), (-2,1), (-2,-1), (0,-2), (2,-1), (2,1), (0,2)]      // 23: HRCCNW
        ];
        table[sqn]
    }

    function AbsMod(n : Int, m : Int) : Int {
        let r = n % m;
        if r < 0 { r + m } else { r }
    }

    /// Checks whether (x, y) is a legal lattice coordinate under the sequence's parity rules.
    function IsValidHexel(sqn : Int, x : Int, y : Int) : Bool {
        if IsVerticalSqn(sqn) {
            let yMod4 = AbsMod(y, 4);
            let xMod2 = AbsMod(x, 2);
            (yMod4 == 0 and xMod2 == 0) or (yMod4 == 2 and xMod2 == 1)
        } else {
            let xMod4 = AbsMod(x, 4);
            let yMod2 = AbsMod(y, 2);
            (xMod4 == 0 and yMod2 == 0) or (xMod4 == 2 and yMod2 == 1)
        }
    }

    /// Snaps an arbitrary integer coordinate (x, y) to a legal lattice site (hxlVld parity).
    function SnapToValidHexel(sqn : Int, x : Int, y : Int) : (Int, Int) {
        if IsVerticalSqn(sqn) {
            let ySnap = y + AbsMod(y, 2);
            let xNeed = if AbsMod(ySnap, 4) == 0 { 0 } else { 1 };
            let xSnap = if AbsMod(x, 2) == xNeed { x } else { x + 1 };
            (xSnap, ySnap)
        } else {
            let xSnap = x + AbsMod(x, 2);
            let yNeed = if AbsMod(xSnap, 4) == 0 { 0 } else { 1 };
            let ySnap = if AbsMod(y, 2) == yNeed { y } else { y + 1 };
            (xSnap, ySnap)
        }
    }

    /// Returns the 7-hexel neighborhood (center + 6 neighbors) ordered by the given sequence.
    function AdjacentHexels(sqn : Int, x : Int, y : Int) : (Int, Int)[] {
        let offsets = SequenceOffsets(sqn);
        mutable result = [];
        for (dx, dy) in offsets {
            set result += [(x + dx, y + dy)];
        }
        result
    }
}
