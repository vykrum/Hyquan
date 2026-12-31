namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;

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

    // --- Polygon Boundary (O=) & Obstacle Island (I=) Patch Filtering (zero extra qubits) ---

    /// Ray-casting point-in-polygon check for integer Hygrid coordinate (px, py) against a closed
    /// polygon vertex list [(x0,y0), (x1,y1), ...]. Empty polygon means unbounded (returns true).
    function PointInPolygon(px : Int, py : Int, polygon : (Int, Int)[]) : Bool {
        let n = Length(polygon);
        if n < 3 {
            return true;
        }
        let fx = IntAsDouble(px);
        let fy = IntAsDouble(py);
        mutable inside = false;
        mutable j = n - 1;
        for i in 0 .. n - 1 {
            let (xi, yi) = polygon[i];
            let (xj, yj) = polygon[j];
            let fxi = IntAsDouble(xi);
            let fyi = IntAsDouble(yi);
            let fxj = IntAsDouble(xj);
            let fyj = IntAsDouble(yj);
            let straddles = (fyi > fy) != (fyj > fy);
            if straddles {
                let xIntersect = (fxj - fxi) * (fy - fyi) / (fyj - fyi) + fxi;
                if fx < xIntersect {
                    inside = not inside;
                }
            }
            j = i;
        }
        return inside;
    }

    /// Returns true if (px, py) lies inside `outerPolygon` (when non-empty) and outside every island polygon.
    function IsCoordAllowed(
        px : Int,
        py : Int,
        outerPolygon : (Int, Int)[],
        islands : (Int, Int)[][]
    ) : Bool {
        if not PointInPolygon(px, py, outerPolygon) {
            return false;
        }
        for island in islands {
            if Length(island) >= 3 and PointInPolygon(px, py, island) {
                return false;
            }
        }
        return true;
    }

    /// Filters a raw canonical patch to allowed cells only, re-indexing edges so masked obstacles
    /// shrink the quantum register instead of adding penalty qubits.
    function FilterRawPatch(
        rawCoords : (Int, Int)[],
        rawEdges : (Int, Int)[],
        outerPolygon : (Int, Int)[],
        islands : (Int, Int)[][]
    ) : ((Int, Int)[], (Int, Int)[]) {
        mutable kept = [];
        mutable remap = [-1, size = Length(rawCoords)];
        for i in 0 .. Length(rawCoords) - 1 {
            let (x, y) = rawCoords[i];
            if IsCoordAllowed(x, y, outerPolygon, islands) {
                remap w/= i <- Length(kept);
                kept += [(x, y)];
            }
        }
        mutable keptEdges = [];
        for (u, v) in rawEdges {
            let nu = remap[u];
            let nv = remap[v];
            if nu >= 0 and nv >= 0 {
                keptEdges += [(nu, nv)];
            }
        }
        return (kept, keptEdges);
    }

    /// Builds a typed pointy-top (VR) patch masked by an optional outer boundary polygon (O=)
    /// and obstacle island polygons (I=).
    function BuildMaskedPointyPatch(
        radius : Int,
        outerPolygon : (Int, Int)[],
        islands : (Int, Int)[][]
    ) : PointyPatch {
        let (rawCoords, rawEdges) = BuildCanonicalHexBall(radius);
        let (kept, keptEdges) = FilterRawPatch(rawCoords, rawEdges, outerPolygon, islands);
        mutable coords = [];
        for (x, y) in kept {
            coords += [PointyCoord(x, y)];
        }
        return PointyPatch(coords, keptEdges);
    }

    /// Builds a typed flat-top (HR) patch masked by an optional outer boundary polygon (O=)
    /// and obstacle island polygons (I=), explicitly keeping VR/HR separation.
    function BuildMaskedFlatPatch(
        radius : Int,
        outerPolygon : (Int, Int)[],
        islands : (Int, Int)[][]
    ) : FlatPatch {
        let (rawCoords, rawEdges) = BuildCanonicalHexBall(radius);
        mutable transposed = [];
        for (x, y) in rawCoords {
            transposed += [(y, x)];
        }
        let (kept, keptEdges) = FilterRawPatch(transposed, rawEdges, outerPolygon, islands);
        mutable coords = [];
        for (x, y) in kept {
            coords += [FlatCoord(x, y)];
        }
        return FlatPatch(coords, keptEdges);
    }

    // --- Anisotropic Hygrid & 4-Staggered-Squares Module Weights (area = 4.0 exact match) ---

    /// Edge class for an anisotropic Hygrid / 4-staggered-squares module:
    ///   0 = Orth   (wide orthogonal face, contact length 2.0)
    ///   1 = Diag1  (primary diagonal pair, contact length 1.0 + stagger)
    ///   2 = Diag2  (secondary diagonal pair, contact length 1.0 - stagger)
    function ClassifyPointyEdge(a : PointyCoord, b : PointyCoord) : Int {
        let (ax, ay) = a!;
        let (bx, by) = b!;
        let dx = bx - ax;
        let dy = by - ay;
        if dy == 0 {
            return 0; // (±2, 0)
        }
        if dx * dy > 0 {
            return 1; // +(1, 2) or (-1, -2)
        }
        return 2; // (-1, 2) or (1, -2)
    }

    /// Transposed HR edge class matching VR by an exact 90-degree swap (x, y) <-> (y, x).
    function ClassifyFlatEdge(a : FlatCoord, b : FlatCoord) : Int {
        let (ax, ay) = a!;
        let (bx, by) = b!;
        let dx = bx - ax;
        let dy = by - ay;
        if dx == 0 {
            return 0; // (0, ±2)
        }
        if dx * dy > 0 {
            return 1; // +(2, 1) or (-2, -1)
        }
        return 2; // (-2, 1) or (2, -1)
    }

    /// Contact length weight for a 4-staggered-squares module (two rows of two 1x1 squares,
    /// area = 4.0 matching the VR/HR Hygrid Voronoi hexagon) shifted by stagger s in [0.0, 1.0]:
    ///   s = 0.0 -> running-bond 2x2 block  (Orth 2.0, Diag1 1.0, Diag2 1.0)
    ///   s = 0.5 -> chiral half-staggered   (Orth 2.0, Diag1 1.5, Diag2 0.5)
    ///   s = 1.0 -> S/Z-tetromino           (Orth 2.0, Diag1 2.0, Diag2 0.0)
    function StaggerEdgeWeight(edgeKind : Int, stagger : Double) : Double {
        let s = if stagger < 0.0 { 0.0 } elif stagger > 1.0 { 1.0 } else { stagger };
        if edgeKind == 0 {
            return 2.0;
        } elif edgeKind == 1 {
            return 1.0 + s;
        } else {
            return 1.0 - s;
        }
    }

    /// Builds (u, v, weight) edge triples for a pointy-top (VR) patch at the given stagger s.
    function BuildAnisotropicPointyEdges(patch : PointyPatch, stagger : Double) : (Int, Int, Double)[] {
        let (coords, edges) = patch!;
        mutable weighted = [];
        for (u, v) in edges {
            let kind = ClassifyPointyEdge(coords[u], coords[v]);
            let w = StaggerEdgeWeight(kind, stagger);
            weighted += [(u, v, w)];
        }
        return weighted;
    }

    /// Builds (u, v, weight) edge triples for a flat-top (HR) patch at the given stagger s.
    function BuildAnisotropicFlatEdges(patch : FlatPatch, stagger : Double) : (Int, Int, Double)[] {
        let (coords, edges) = patch!;
        mutable weighted = [];
        for (u, v) in edges {
            let kind = ClassifyFlatEdge(coords[u], coords[v]);
            let w = StaggerEdgeWeight(kind, stagger);
            weighted += [(u, v, w)];
        }
        return weighted;
    }
}
