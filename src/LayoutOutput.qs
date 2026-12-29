namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Math;

    /// Per-room geometric summary computed directly from a quantum layout assignment
    /// (equivalent to Coxel cell count and perimeter edge count without any Hywe.Core dependency).
    newtype RoomSummary = (
        RoomId : Int,
        CellCount : Int,
        PerimeterEdges : Int
    );

    /// Summarizes cell counts and outer perimeter edges (edges leaving the room) for each room ID 0..numRooms-1.
    function SummarizeRooms(
        roomIds : Int[],
        edges : (Int, Int)[],
        numRooms : Int
    ) : RoomSummary[] {
        mutable counts = [0, size = numRooms];
        mutable internalEdges = [0, size = numRooms];

        for rid in roomIds {
            if rid >= 0 and rid < numRooms {
                counts w/= rid <- counts[rid] + 1;
            }
        }
        for (u, v) in edges {
            if u < Length(roomIds) and v < Length(roomIds) {
                let ru = roomIds[u];
                let rv = roomIds[v];
                if ru == rv and ru >= 0 and ru < numRooms {
                    internalEdges w/= ru <- internalEdges[ru] + 1;
                }
            }
        }

        mutable summaries = [];
        for r in 0 .. numRooms - 1 {
            // Each hex cell has 6 edges; every shared internal edge hides 2 boundary edges.
            let perim = 6 * counts[r] - 2 * internalEdges[r];
            summaries += [RoomSummary(r, counts[r], perim)];
        }
        return summaries;
    }

    /// Computes the symmetric numRooms x numRooms physical adjacency matrix from realized patch edges.
    function ComputeRoomAdjacency(
        roomIds : Int[],
        edges : (Int, Int)[],
        numRooms : Int
    ) : Bool[][] {
        mutable matrix = [];
        for r in 0 .. numRooms - 1 {
            matrix += [[false, size = numRooms]];
        }
        for (u, v) in edges {
            if u < Length(roomIds) and v < Length(roomIds) {
                let ru = roomIds[u];
                let rv = roomIds[v];
                if ru != rv and ru >= 0 and rv >= 0 and ru < numRooms and rv < numRooms {
                    mutable rowU = matrix[ru];
                    rowU w/= rv <- true;
                    matrix w/= ru <- rowU;

                    mutable rowV = matrix[rv];
                    rowV w/= ru <- true;
                    matrix w/= rv <- rowV;
                }
            }
        }
        return matrix;
    }

    /// Returns true if every required room pair (e.g. parent-child links) shares at least one edge.
    function CheckRequiredLinks(
        roomIds : Int[],
        edges : (Int, Int)[],
        requiredLinks : (Int, Int)[]
    ) : Bool {
        for (a, b) in requiredLinks {
            mutable found = false;
            for (u, v) in edges {
                if u < Length(roomIds) and v < Length(roomIds) {
                    let ru = roomIds[u];
                    let rv = roomIds[v];
                    if (ru == a and rv == b) or (ru == b and rv == a) {
                        found = true;
                    }
                }
            }
            if not found {
                return false;
            }
        }
        return true;
    }

    /// Standalone end-to-end Q# layout report on the radius-1 core-fixed multi-room patch.
    /// Returns (roomSummaries, adjacencyMatrix, allParentLinksMet).
    operation SampleMultiRoomLayoutSummary() : (RoomSummary[], Bool[][], Bool) {
        let patch = BuildPointyPatch(1);
        let (_, edges) = patch!;
        let assignments = SampleMultiRoomPartition7Optimized();
        mutable roomIds = [];
        for (_, rid) in assignments {
            roomIds += [rid];
        }
        let summaries = SummarizeRooms(roomIds, edges, 4);
        let adj = ComputeRoomAdjacency(roomIds, edges, 4);
        let parentLinks = [(0, 1), (0, 2), (0, 3)];
        let linksMet = CheckRequiredLinks(roomIds, edges, parentLinks);
        return (summaries, adj, linksMet);
    }

    // --- Full Layout Quality Report (Tail Count, Exposure, Compactness Index) ---

    /// Full quantitative report computed purely in Q# from a realized lattice partition.
    newtype LayoutReport = (
        Summaries : RoomSummary[],
        Adjacency : Bool[][],
        AllLinksMet : Bool,
        TotalTailCells : Int,
        ExposedRooms : Int,
        TotalPerimeterEdges : Int,
        CompactnessIndex : Double
    );

    /// Counts protruding 1-neighbor tail cells (`sameDeg <= 1`) belonging to rooms with >= 3 cells.
    /// (A 1- or 2-cell room trivially has sameDeg <= 1 for every cell.)
    function CountRoomTails(roomIds : Int[], edges : (Int, Int)[]) : Int {
        let n = Length(roomIds);
        mutable sameDeg = [0, size = n];
        mutable maxRid = -1;
        for r in roomIds {
            if r > maxRid {
                maxRid = r;
            }
        }
        if maxRid < 0 {
            return 0;
        }
        mutable roomSizes = [0, size = maxRid + 1];
        for r in roomIds {
            if r >= 0 {
                roomSizes w/= r <- roomSizes[r] + 1;
            }
        }
        for (u, v) in edges {
            if u < n and v < n and roomIds[u] == roomIds[v] and roomIds[u] >= 0 {
                sameDeg w/= u <- sameDeg[u] + 1;
                sameDeg w/= v <- sameDeg[v] + 1;
            }
        }
        mutable tails = 0;
        for i in 0 .. n - 1 {
            let r = roomIds[i];
            if r >= 0 and roomSizes[r] >= 3 and sameDeg[i] <= 1 {
                tails += 1;
            }
        }
        return tails;
    }

    /// Counts how many distinct rooms contain at least one exterior cell (lattice degree < 6).
    function CountExposedRooms(roomIds : Int[], edges : (Int, Int)[], numRooms : Int) : Int {
        let n = Length(roomIds);
        mutable deg = [0, size = n];
        for (u, v) in edges {
            if u < n and v < n {
                deg w/= u <- deg[u] + 1;
                deg w/= v <- deg[v] + 1;
            }
        }
        mutable exposed = [false, size = numRooms];
        for i in 0 .. n - 1 {
            let r = roomIds[i];
            if r >= 0 and r < numRooms and deg[i] < 6 {
                exposed w/= r <- true;
            }
        }
        mutable count = 0;
        for flag in exposed {
            if flag {
                count += 1;
            }
        }
        return count;
    }

    /// Computes total outer perimeter edges across the occupied patch and isoperimetric compactness
    /// ratio `4 * pi * totalCells / totalPerimeter^2` (higher = rounder, fewer tails/lobes).
    function ComputeCompactnessMetrics(roomIds : Int[], edges : (Int, Int)[]) : (Int, Double) {
        let n = Length(roomIds);
        mutable occupied = 0;
        mutable sharedEdges = 0;
        for r in roomIds {
            if r >= 0 {
                occupied += 1;
            }
        }
        for (u, v) in edges {
            if u < n and v < n and roomIds[u] >= 0 and roomIds[v] >= 0 {
                sharedEdges += 1;
            }
        }
        let perim = 6 * occupied - 2 * sharedEdges;
        if occupied == 0 or perim <= 0 {
            return (perim, 0.0);
        }
        let p = IntAsDouble(perim);
        let ci = (4.0 * PI() * IntAsDouble(occupied)) / (p * p);
        return (perim, ci);
    }

    /// Builds a complete pure-Q# LayoutReport from any realized lattice partition.
    function BuildFullLayoutReport(
        roomIds : Int[],
        edges : (Int, Int)[],
        numRooms : Int,
        requiredLinks : (Int, Int)[]
    ) : LayoutReport {
        let summaries = SummarizeRooms(roomIds, edges, numRooms);
        let adj = ComputeRoomAdjacency(roomIds, edges, numRooms);
        let linksMet = CheckRequiredLinks(roomIds, edges, requiredLinks);
        let tails = CountRoomTails(roomIds, edges);
        let exposed = CountExposedRooms(roomIds, edges, numRooms);
        let (perim, ci) = ComputeCompactnessMetrics(roomIds, edges);
        return LayoutReport(summaries, adj, linksMet, tails, exposed, perim, ci);
    }

    /// End-to-end runnable Q# layout report using the anti-tail triangle-compactness QAOA circuit
    /// (`SampleMultiRoomPartition7Compact`). Run directly in VS Code QDK via CodeLens.
    operation SampleCompactMultiRoomLayoutSummary() : LayoutReport {
        let patch = BuildPointyPatch(1);
        let (_, edges) = patch!;
        let assignments = SampleMultiRoomPartition7Compact();
        mutable roomIds = [];
        for (_, rid) in assignments {
            roomIds += [rid];
        }
        let parentLinks = [(0, 1), (0, 2), (0, 3)];
        return BuildFullLayoutReport(roomIds, edges, 4, parentLinks);
    }
}
