namespace Hyquan.Quantum {
    open Microsoft.Quantum.Convert;
    open Microsoft.Quantum.Math;

    /// Multi-level building massing spec extracted verbatim from
    /// https://huggingface.co/datasets/vykrum/hywe-spatial-dataset
    newtype HfMassingSpec = (
        Id : String,
        Title : String,
        Levels : Int,
        LevelAreas : Int[],
        CellsPerLevel : Int,
        LevelTargets : Int[]
    );

    /// Scales real per-level HF areas onto exact integer cell targets in [1 .. cellsPerLevel].
    function ScaleLevelAreasToTargets(areas : Int[], cellsPerLevel : Int) : Int[] {
        mutable maxArea = 1;
        for a in areas {
            if a > maxArea {
                maxArea = a;
            }
        }
        mutable targets = [];
        for a in areas {
            let scaled = Round(IntAsDouble(cellsPerLevel) * IntAsDouble(a) / IntAsDouble(maxArea));
            let clamped = if scaled < 1 { 1 } elif scaled > cellsPerLevel { cellsPerLevel } else { scaled };
            targets += [clamped];
        }
        return targets;
    }

    /// HF multi-level building: Center for Performing Arts & Symphony Hall (3L, VR, O=/I=).
    /// Real level areas: L0=530, L1=534, L2=334 -> targets [4, 4, 3] on 4-cell patch (12 qubits).
    function BuildHfSymphonyHall3L() : HfMassingSpec {
        let areas = [530, 534, 334];
        return HfMassingSpec("hf-symphony-hall-3l", "Center for Performing Arts & Symphony Hall", 3, areas, 4, ScaleLevelAreasToTargets(areas, 4));
    }

    /// HF multi-level building: Pavilion Hospital & Surgical Stack (3L, VR).
    /// Real level areas: L0=165, L1=743, L2=643 -> targets [1, 4, 3] on 4-cell patch (12 qubits).
    function BuildHfPavilionHospital3L() : HfMassingSpec {
        let areas = [165, 743, 643];
        return HfMassingSpec("hf-pavilion-hospital-3l", "Pavilion Hospital & Surgical Stack", 3, areas, 4, ScaleLevelAreasToTargets(areas, 4));
    }

    /// HF multi-level building: Residence with Six Bedrooms (2L, HR).
    /// Real level areas: L0=1420, L1=1315 -> targets [6, 6] on 7-cell patch (14 qubits).
    function BuildHfResidence6Br2L() : HfMassingSpec {
        let areas = [1420, 1315];
        return HfMassingSpec("hf-residence-6br-2l", "Residence with Six Bedrooms", 2, areas, 6, ScaleLevelAreasToTargets(areas, 6));
    }

    /// HF multi-level building: Vertical Hydroponic Farm (3L, VR).
    /// Real level areas: L0=230, L1=228, L2=217 -> targets [4, 4, 4] on 4-cell patch (12 qubits).
    function BuildHfHydroponicFarm3L() : HfMassingSpec {
        let areas = [230, 228, 217];
        return HfMassingSpec("hf-hydroponic-farm-3l", "Vertical Hydroponic Farm", 3, areas, 4, ScaleLevelAreasToTargets(areas, 4));
    }

    /// Runs the real `Massing3D` QAOA circuit parameterized by the Symphony Hall (3L, 12q) HF record.
    operation SampleHfSymphonyHall3L() : MassingReport {
        let spec = BuildHfSymphonyHall3L();
        let (_, _, levels, _, _, targets) = spec!;
        let coords = [(0, 0), (2, 0), (1, 2), (-1, 2)];
        let edges = [(0, 1), (1, 2), (2, 3), (0, 2)];
        let bits = RunMassing3DQaoa(
            coords, edges, levels, targets,
            [0.35, 0.70], [0.20, 0.12],
            1.2, 1.5, 3.5, 0.6, 0.8
        );
        return BuildMassingReport(coords, edges, levels, bits);
    }

    /// Runs the real `Massing3D` QAOA circuit parameterized by the Pavilion Hospital (3L, 12q) HF record.
    operation SampleHfPavilionHospital3L() : MassingReport {
        let spec = BuildHfPavilionHospital3L();
        let (_, _, levels, _, _, targets) = spec!;
        let coords = [(0, 0), (2, 0), (1, 2), (-1, 2)];
        let edges = [(0, 1), (1, 2), (2, 3), (0, 2)];
        let bits = RunMassing3DQaoa(
            coords, edges, levels, targets,
            [0.35, 0.70], [0.20, 0.12],
            1.2, 1.5, 3.5, 0.6, 0.8
        );
        return BuildMassingReport(coords, edges, levels, bits);
    }

    /// Runs the real `Massing3D` QAOA circuit parameterized by the 6BR Residence (2L, 14q) HF record.
    operation SampleHfResidence6Br2L() : MassingReport {
        let spec = BuildHfResidence6Br2L();
        let (_, _, levels, _, _, targets) = spec!;
        let patch = BuildPointyPatch(1);
        let (pCoords, edges) = patch!;
        mutable coords = [];
        for c in pCoords {
            coords += [c!];
        }
        let bits = RunMassing3DQaoa(
            coords, edges, levels, targets,
            [0.35, 0.70], [0.20, 0.12],
            1.2, 1.5, 3.5, 0.6, 0.8
        );
        return BuildMassingReport(coords, edges, levels, bits);
    }
}
