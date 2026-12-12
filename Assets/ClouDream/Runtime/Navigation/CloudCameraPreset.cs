using System;
using UnityEngine;

namespace ClouDream.Runtime.Navigation
{
    /// <summary>
    /// Standard verification and showcase camera preset slots (mapped to keys 1-6).
    /// </summary>
    public enum CloudCameraPresetSlot
    {
        HeroDiagonalVista = 0,
        MidCanopyCorridor = 1,
        CloseUpLobePrecision = 2,
        BacklitSunRimTower = 3,
        CloudInteriorFlyThrough = 4,
        HighAltitudeOverview = 5
    }

    /// <summary>
    /// Serializable camera bookmark used by both runtime flight presets and automated capture benchmarks.
    /// </summary>
    [Serializable]
    public struct CloudCameraPreset
    {
        public string Id;
        public string DisplayName;
        public Vector3 Position;
        public Vector3 RotationEuler;
        [Range(25f, 110f)]
        public float FieldOfView;
        [Range(-35f, 35f)]
        public float RollDegrees;
        [TextArea(1, 3)]
        public string Description;

        public Quaternion GetWorldRotation()
        {
            Quaternion baseRot = Quaternion.Euler(RotationEuler);
            if (Mathf.Abs(RollDegrees) > 0.001f)
            {
                return baseRot * Quaternion.AngleAxis(RollDegrees, Vector3.forward);
            }
            return baseRot;
        }

        public static CloudCameraPreset[] CreateDefaultPresets()
        {
            return new[]
            {
                new CloudCameraPreset
                {
                    Id = "01_hero_diagonal_vista",
                    DisplayName = "Hero Diagonal Vista (Ref 1)",
                    Position = new Vector3(-45f, 195f, -515f),
                    RotationEuler = new Vector3(1.0f, 16.0f, 0f),
                    FieldOfView = 60f,
                    RollDegrees = -5.0f,
                    Description = "Diagonal hero cumulus tower foreground left, sweeping lower deck with sky rifts, distant sunlit towers, and upper cirrus toward sun."
                },
                new CloudCameraPreset
                {
                    Id = "02_mid_canopy_corridor",
                    DisplayName = "Mid-Canopy Corridor (Ref 2)",
                    Position = new Vector3(-20f, 195f, -460f),
                    RotationEuler = new Vector3(1.5f, 14f, 0f),
                    FieldOfView = 64f,
                    RollDegrees = 0f,
                    Description = "Level mid-canopy corridor vista framed by flanked cumulus towers, backlit crown near sun, wide deck rifts, and broad upper cirrus."
                },
                new CloudCameraPreset
                {
                    Id = "03_closeup_lobe_precision",
                    DisplayName = "Close-Up Lobe Precision",
                    Position = new Vector3(-80f, 205f, -75f),
                    RotationEuler = new Vector3(0.0f, 42.0f, 0f),
                    FieldOfView = 52f,
                    RollDegrees = 0f,
                    Description = "Medium-close inspection of multi-scale sculpted cauliflower tower & florets against cerulean sky, warm terminator, and aqua crevice AO."
                },
                new CloudCameraPreset
                {
                    Id = "04_backlit_sun_rim",
                    DisplayName = "Backlit Sun-Rim Tower",
                    Position = new Vector3(115f, 165f, -140f),
                    RotationEuler = new Vector3(-5f, 40f, 0f),
                    FieldOfView = 56f,
                    RollDegrees = 0f,
                    Description = "Looking toward the solar corona behind the right-side hero cumulus tower to inspect golden SSS silver-lining and forward scattering."
                },
                new CloudCameraPreset
                {
                    Id = "05_cloud_interior_flythrough",
                    DisplayName = "Cloud Interior Fly-Through",
                    Position = new Vector3(410f, 175f, 355f),
                    RotationEuler = new Vector3(-2f, -25f, 0f),
                    FieldOfView = 68f,
                    RollDegrees = 2.5f,
                    Description = "Camera positioned inside/grazing a cumulus lobe boundary to verify smooth interior mist modulation and zero hard clipping."
                },
                new CloudCameraPreset
                {
                    Id = "06_high_altitude_overhead_overview",
                    DisplayName = "High-Altitude Distribution Overview",
                    Position = new Vector3(0f, 1050f, -950f),
                    RotationEuler = new Vector3(38f, 12f, 0f),
                    FieldOfView = 60f,
                    RollDegrees = 0f,
                    Description = "Elevated oblique overview verifying Clark-Evans tower distribution, navigable corridors, lower deck coverage, and upper cirrus."
                }
            };
        }
    }
}
