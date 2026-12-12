using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ClouDream.Core
{
    /// <summary>
    /// GPU-packed local-space cloud lobe (32 bytes, 16-byte aligned).
    /// Defines one billowing spherical/ellipsoidal macro or shoulder lobe within a tower's normalized [-1, 1] space.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CloudLobeGPU
    {
        public const int Stride = 32;

        /// <summary>xyz = local normalized lobe center in [-1, 1], w = normalized radius.</summary>
        public Vector4 positionRadius;

        /// <summary>xyz = inverse ellipsoid axis scale (1/sx, 1/sy, 1/sz), w = smooth-min blend radius.</summary>
        public Vector4 invScaleSmoothness;
    }

    /// <summary>
    /// GPU-packed cumulus tower instance (80 bytes, 16-byte aligned).
    /// Matches HLSL struct CloudTowerGPU 1:1 in StructuredBuffer.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CloudTowerGPU
    {
        public const int Stride = 80;

        /// <summary>xyz = absolute world position (center of tower), w = uniform reference radius for LOD/fog.</summary>
        public Vector4 positionScale;

        /// <summary>xyz = world-space half-extents of tight local bounding box, w = yaw rotation in radians.</summary>
        public Vector4 boundsExtentYaw;

        /// <summary>xy = normalized horizontal wind shear XZ, z = deterministic per-tower seed, w = base flatness/carving [0..1].</summary>
        public Vector4 shearAndSeed;

        /// <summary>x = density/opacity multiplier, y = cauliflower detail amplitude, z = LOD blend factor [0..2], w = camera distance (m).</summary>
        public Vector4 visualParams;

        /// <summary>Starting index in _ClouDreamLobeBuffer.</summary>
        public uint lobeStart;

        /// <summary>Number of lobes in _ClouDreamLobeBuffer for this tower.</summary>
        public uint lobeCount;

        /// <summary>Archetype index [0..7] used for impostor atlas slice selection.</summary>
        public uint archetypeIndex;

        /// <summary>Bit flags: bit 0 = hero, bit 1 = mid, bit 2 = impostor, bits 8..15 = warmth tint byte.</summary>
        public uint flags;
    }

    /// <summary>
    /// CPU-side lobe definition for building archetypes or custom per-tower formations.
    /// </summary>
    [Serializable]
    public struct CloudLobeDescriptor
    {
        public Vector3 localPosition;
        public float radius;
        public Vector3 ellipsoidScale;
        public float smoothness;

        public CloudLobeDescriptor(Vector3 localPos, float rad, Vector3 scale, float smooth = 0.16f)
        {
            localPosition = localPos;
            radius = rad;
            ellipsoidScale = scale;
            smoothness = smooth;
        }

        public CloudLobeDescriptor(Vector3 localPos, float rad, float smooth = 0.16f)
        {
            localPosition = localPos;
            radius = rad;
            ellipsoidScale = Vector3.one;
            smoothness = smooth;
        }

        public CloudLobeGPU ToGPU()
        {
            Vector3 safeScale = new Vector3(
                Mathf.Max(0.15f, ellipsoidScale.x),
                Mathf.Max(0.15f, ellipsoidScale.y),
                Mathf.Max(0.15f, ellipsoidScale.z));

            return new CloudLobeGPU
            {
                positionRadius = new Vector4(localPosition.x, localPosition.y, localPosition.z, Mathf.Max(0.05f, radius)),
                invScaleSmoothness = new Vector4(1f / safeScale.x, 1f / safeScale.y, 1f / safeScale.z, Mathf.Clamp(smoothness, 0.02f, 0.6f))
            };
        }
    }

    /// <summary>
    /// CPU-side definition of a single cumulus tower placed in the world by the Distribution layer.
    /// </summary>
    [Serializable]
    public struct CloudTowerDescriptor
    {
        public int id;
        public Vector3 worldPosition;
        public Vector3 scale;
        public float yawRadians;
        public Vector2 windShear;
        public CloudTowerArchetypeId archetype;
        public float seed;
        public float baseFlatness;
        public float detailAmplitude;
        public float densityScale;
        public float warmthVariation;

        /// <summary>If >= 0 and customLobeCount > 0, overrides archetype lobes using the provider's custom lobe buffer.</summary>
        public int customLobeStart;
        public int customLobeCount;

        public Bounds ComputeWorldBounds()
        {
            Vector3 absExtent = new Vector3(
                Mathf.Abs(scale.x),
                Mathf.Abs(scale.y),
                Mathf.Abs(scale.z));

            // Account for yaw rotation on XZ plane + shear expansion + cauliflower displacement margin
            float cosY = Mathf.Abs(Mathf.Cos(yawRadians));
            float sinY = Mathf.Abs(Mathf.Sin(yawRadians));
            float rotX = absExtent.x * cosY + absExtent.z * sinY + Mathf.Abs(windShear.x) * absExtent.y;
            float rotZ = absExtent.x * sinY + absExtent.z * cosY + Mathf.Abs(windShear.y) * absExtent.y;
            float pad = 1.42f;
            return new Bounds(worldPosition, new Vector3(rotX * 2f * pad, absExtent.y * 2f * pad, rotZ * 2f * pad));
        }

        public static CloudTowerDescriptor CreateDefault(int id, Vector3 position, CloudTowerArchetypeId archetype, Vector3 scale, float yawRad = 0f, float seed = 0.5f)
        {
            return new CloudTowerDescriptor
            {
                id = id,
                worldPosition = position,
                scale = scale,
                yawRadians = yawRad,
                windShear = new Vector2(0.08f, 0.03f),
                archetype = archetype,
                seed = seed,
                baseFlatness = 0.35f,
                detailAmplitude = 1.0f,
                densityScale = 1.0f,
                warmthVariation = 0f,
                customLobeStart = -1,
                customLobeCount = 0
            };
        }
    }

    /// <summary>
    /// Archetype template bundling default dimensions, normalized bounding extents, and sculpted multi-lobe clusters.
    /// </summary>
    [Serializable]
    public struct CloudArchetypeDefinition
    {
        public CloudTowerArchetypeId archetypeId;
        public string name;
        public Vector3 defaultScale;
        public Vector3 normalizedBoundsExtent;
        public CloudLobeDescriptor[] lobes;
    }

    /// <summary>
    /// Runtime rendering & optimization telemetry exposed for benchmarks and debug HUD.
    /// </summary>
    [Serializable]
    public struct CloudRenderTelemetry
    {
        public float fps;
        public float frameTimeMs;
        public float cloudPassCpuMs;
        public float cloudPassGpuMs;
        public int totalTowers;
        public int visibleTowers;
        public int heroLodCount;
        public int midLodCount;
        public int farImpostorCount;
        public int culledCount;
        public int totalDrawCalls;
        public float avgMarchStepsEstimate;
        public float resolutionScale;
        public bool cameraInsideCloud;
        public float interiorMistFactor;
    }

    /// <summary>
    /// Automatic cloud-layer distribution metrics proving Priority #2 (spatial structure, corridors, strata).
    /// </summary>
    [Serializable]
    public struct CloudDistributionTelemetry
    {
        public int totalTowerCount;
        public int activeChunkCount;
        public float worldCoverageRadius;
        public float clarkEvansR;
        public float meanNearestNeighborDistance;
        public float corridorClearanceRatio;
        public float minCorridorWidthMeters;
        public float lowerDeckAltitude;
        public float cumulusMinAltitude;
        public float cumulusMaxAltitude;
        public float cirrusAltitude;
        public int[] archetypeCounts;
    }

    /// <summary>
    /// Synchronized multi-strata world state shared across Cumulus, Lower Deck, Upper Cirrus, and Sky controllers.
    /// </summary>
    [Serializable]
    public struct CloudStrataState
    {
        public Vector3 sunDirection;
        public Color sunColor;
        public float sunIntensity;
        public Vector3 windDirection;
        public float windSpeed;
        public float lowerDeckAltitude;
        public float cumulusBaseAltitude;
        public float cumulusMaxAltitude;
        public float cirrusAltitude;
        public float timeSeconds;
    }
}
