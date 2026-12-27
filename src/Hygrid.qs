namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;

    /// Pointy-top (VR) integer Hygrid coordinate.
    /// Kept as a distinct newtype so VR and HR coordinates cannot be mixed at compile time.
    newtype PointyCoord = (X : Int, Y : Int);

    /// Flat-top (HR) integer Hygrid coordinate.
    /// Kept as a distinct newtype so VR and HR coordinates cannot be mixed at compile time.
    newtype FlatCoord = (X : Int, Y : Int);

    /// Orientation-locked pointy-top (VR) lattice patch and its undirected edge list.
    newtype PointyPatch = (Coords : PointyCoord[], Edges : (Int, Int)[]);

    /// Orientation-locked flat-top (HR) lattice patch and its undirected edge list.
    newtype FlatPatch = (Coords : FlatCoord[], Edges : (Int, Int)[]);

    function FindCoordIndex(coords : (Int, Int)[], target : (Int, Int)) : Int {
        let (tx, ty) = target;
        for i in 0 .. Length(coords) - 1 {
            let (x, y) = coords[i];
            if x == tx and y == ty {
                return i;
            }
        }
        return -1;
    }

    /// Canonical radius-r hex-ball builder rooted at (0, 0) using VRCCEE offsets from Axioms.qs.
    /// Returns raw integer coordinates and deduplicated undirected edges (u < v):
    ///   radius = 2 -> 19 cells (runnable locally on full-state simulator)
    ///   radius = 3 -> 37 cells
    ///   radius = 4 -> 61 cells (holds a 50-hexel unbound coxel)
    function BuildCanonicalHexBall(radius : Int) : ((Int, Int)[], (Int, Int)[]) {
        // SequenceOffsets(1) is VRCCEE: index 0 is (0, 0), indices 1..6 are the 6 neighbors.
        let offsets = SequenceOffsets(1)[1 ...];
        mutable coords = [(0, 0)];
        mutable frontierStart = 0;

        for _ in 1 .. radius {
            let frontierEnd = Length(coords) - 1;
            for idx in frontierStart .. frontierEnd {
                let (cx, cy) = coords[idx];
                for (dx, dy) in offsets {
                    let next = (cx + dx, cy + dy);
                    if FindCoordIndex(coords, next) == -1 {
                        coords += [next];
                    }
                }
            }
            frontierStart = frontierEnd + 1;
        }

        mutable edges = [];
        for u in 0 .. Length(coords) - 1 {
            let (cx, cy) = coords[u];
            for (dx, dy) in offsets {
                let v = FindCoordIndex(coords, (cx + dx, cy + dy));
                if v > u {
                    edges += [(u, v)];
                }
            }
        }

        return (coords, edges);
    }

    /// Builds a typed pointy-top (VR) integer Hygrid patch of the given radius.
    function BuildPointyPatch(radius : Int) : PointyPatch {
        let (rawCoords, edges) = BuildCanonicalHexBall(radius);
        mutable coords = [];
        for (x, y) in rawCoords {
            coords += [PointyCoord(x, y)];
        }
        return PointyPatch(coords, edges);
    }

    /// Builds a typed flat-top (HR) integer Hygrid patch of the given radius.
    /// Shares the exact canonical undirected graph topology, explicitly transposed (x, y) -> (y, x).
    function BuildFlatPatch(radius : Int) : FlatPatch {
        let (rawCoords, edges) = BuildCanonicalHexBall(radius);
        mutable coords = [];
        for (x, y) in rawCoords {
            coords += [FlatCoord(y, x)];
        }
        return FlatPatch(coords, edges);
    }

    /// Validates a pointy-top (VR) coordinate against VRCCEE parity rules in Axioms.qs.
    function IsValidPointyCoord(coord : PointyCoord) : Bool {
        let (x, y) = coord!;
        return IsValidHexel(1, x, y);
    }

    /// Validates a flat-top (HR) coordinate against HRCCNN parity rules in Axioms.qs.
    function IsValidFlatCoord(coord : FlatCoord) : Bool {
        let (x, y) = coord!;
        return IsValidHexel(13, x, y);
    }

    /// Decodes a measured occupancy bitstring back to typed pointy-top (VR) integer Hygrid coordinates.
    function DecodePointySelection(patch : PointyPatch, bits : Result[]) : PointyCoord[] {
        let (coords, _) = patch!;
        mutable selected = [];
        for i in 0 .. Length(bits) - 1 {
            if bits[i] == One {
                selected += [coords[i]];
            }
        }
        return selected;
    }

    /// Decodes a measured occupancy bitstring back to typed flat-top (HR) integer Hygrid coordinates.
    function DecodeFlatSelection(patch : FlatPatch, bits : Result[]) : FlatCoord[] {
        let (coords, _) = patch!;
        mutable selected = [];
        for i in 0 .. Length(bits) - 1 {
            if bits[i] == One {
                selected += [coords[i]];
            }
        }
        return selected;
    }
}
