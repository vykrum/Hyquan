namespace Hyquan.Quantum {
    open Microsoft.Quantum.Arrays;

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
}
