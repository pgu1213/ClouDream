using System;

namespace ClouDream.Core
{
    /// <summary>
    /// Procedural multi-lobe cumulus tower silhouettes calibrated for stacked cauliflower cloud pillars.
    /// </summary>
    public enum CloudTowerArchetypeId
    {
        CathedralSpire = 0,
        GrandPillar = 1,
        BillowingIsland = 2,
        TwinCrown = 3,
        WideBank = 4,
        CompanionPuff = 5,
        LeaningColumn = 6,
        AnvilTower = 7,
        Count = 8
    }

    /// <summary>
    /// 3-tier distance LOD levels for cumulus towers plus culled state.
    /// </summary>
    public enum CloudLODTier
    {
        Hero = 0,
        Mid = 1,
        FarImpostor = 2,
        Culled = 3
    }

    /// <summary>
    /// Render quality presets balancing Priority #1 (Surface Precision) and Priority #3 (FPS).
    /// </summary>
    public enum CloudQualityPreset
    {
        Ultra = 0,
        High = 1,
        Balanced = 2,
        Performance = 3
    }
}
