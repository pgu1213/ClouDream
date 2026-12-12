using System;
using System.Collections.Generic;
using UnityEngine;
using ClouDream.Core;

namespace ClouDream.Rendering
{
    /// <summary>
    /// Zero-GC per-frame frustum culler, 3-tier distance LOD classifier, back-to-front sorter,
    /// GPU upload packer, and smooth camera-interior cloud mist evaluator.
    /// </summary>
    public sealed class CloudCullingAndLODSystem
    {
        public struct CullDispatchResult
        {
            public int totalTowers;
            public int visibleTowers;
            public int culledTowers;
            public int farStart;
            public int farCount;
            public int midStart;
            public int midCount;
            public int heroStart;
            public int heroCount;
            public bool cameraInsideCloud;
            public float interiorMistFactor;
        }

        private struct SortEntry
        {
            public float distance;
            public CloudTowerGPU gpuData;
        }

        private readonly Plane[] m_FrustumPlanes = new Plane[6];
        private SortEntry[] m_HeroBucket = new SortEntry[128];
        private SortEntry[] m_MidBucket = new SortEntry[256];
        private SortEntry[] m_FarBucket = new SortEntry[512];
        private CloudTowerGPU[] m_PackedUpload = new CloudTowerGPU[512];

        public CloudTowerGPU[] PackedUploadArray => m_PackedUpload;

        public CullDispatchResult CullSortAndPack(
            Camera camera,
            IReadOnlyList<CloudTowerDescriptor> towers,
            IReadOnlyList<CloudLobeDescriptor> customLobes,
            CloudSystemConfig config,
            Vector2Int[] archetypeRanges,
            int customLobeBaseOffset)
        {
            CullDispatchResult result = default;
            if (camera == null || towers == null || towers.Count == 0 || config == null || archetypeRanges == null)
                return result;

            int totalCount = towers.Count;
            result.totalTowers = totalCount;

            Vector3 camPos = camera.transform.position;
            bool doFrustum = config.enableFrustumCulling;
            if (doFrustum)
            {
                GeometryUtility.CalculateFrustumPlanes(camera, m_FrustumPlanes);
            }

            float lod0Dist = Mathf.Max(150f, config.lod0MaxDistance);
            float lod1Dist = Mathf.Max(lod0Dist + 100f, config.lod1MaxDistance);
            float maxDist = Mathf.Max(lod1Dist + 200f, config.maxRenderDistance);
            float transWidth = Mathf.Max(20f, config.lodTransitionWidth);
            int maxVisible = Mathf.Clamp(config.maxVisibleTowers, 16, 1024);

            int heroCount = 0;
            int midCount = 0;
            int farCount = 0;
            int culled = 0;

            float bestInsideDepth = 0f;
            bool insideAny = false;

            for (int i = 0; i < totalCount; i++)
            {
                CloudTowerDescriptor desc = towers[i];
                Bounds worldBounds = desc.ComputeWorldBounds();

                // Camera-inside-cloud mist probe (checked before frustum cull so mist never pops!)
                if (worldBounds.Contains(camPos))
                {
                    float insidePenetration = EvaluateCameraInteriorPenetration(camPos, in desc, customLobes);
                    if (insidePenetration > bestInsideDepth)
                    {
                        bestInsideDepth = insidePenetration;
                        insideAny = insidePenetration > 0.01f;
                    }
                }

                Vector3 delta = desc.worldPosition - camPos;
                float dist = delta.magnitude;
                float radius = Mathf.Max(desc.scale.x, Mathf.Max(desc.scale.y, desc.scale.z));

                // Far distance cull
                if (dist - radius > maxDist)
                {
                    culled++;
                    continue;
                }

                // Hardware-matching AABB frustum cull (skip culling if camera is inside tower bounds!)
                if (doFrustum && !worldBounds.Contains(camPos))
                {
                    if (!GeometryUtility.TestPlanesAABB(m_FrustumPlanes, worldBounds))
                    {
                        culled++;
                        continue;
                    }
                }

                // Resolve lobe table slice
                uint lobeStart;
                uint lobeCount;
                int archIdx = Mathf.Clamp((int)desc.archetype, 0, archetypeRanges.Length - 1);
                if (desc.customLobeStart >= 0 && desc.customLobeCount > 0)
                {
                    lobeStart = (uint)(customLobeBaseOffset + desc.customLobeStart);
                    lobeCount = (uint)desc.customLobeCount;
                }
                else
                {
                    lobeStart = (uint)archetypeRanges[archIdx].x;
                    lobeCount = (uint)archetypeRanges[archIdx].y;
                }

                uint warmthByte = (uint)Mathf.RoundToInt(Mathf.Clamp01(desc.warmthVariation * 0.5f + 0.5f) * 255f);

                // Compute smooth continuous LOD blend [0 = Hero, 1 = Mid, 2 = Far Impostor]
                float lodBlend;
                if (dist <= lod0Dist)
                {
                    lodBlend = 0f;
                }
                else if (dist <= lod1Dist)
                {
                    float t = Mathf.Clamp01((dist - (lod1Dist - transWidth)) / transWidth);
                    lodBlend = 1f + t; // [1..2] crossfades Mid -> FarImpostor across transition band
                }
                else
                {
                    lodBlend = 2f;
                }

                CloudTowerGPU gpu = new CloudTowerGPU
                {
                    positionScale = new Vector4(desc.worldPosition.x, desc.worldPosition.y, desc.worldPosition.z, radius),
                    boundsExtentYaw = new Vector4(
                        Mathf.Max(5f, desc.scale.x),
                        Mathf.Max(5f, desc.scale.y),
                        Mathf.Max(5f, desc.scale.z),
                        desc.yawRadians),
                    shearAndSeed = new Vector4(desc.windShear.x, desc.windShear.y, desc.seed, Mathf.Clamp01(desc.baseFlatness)),
                    visualParams = new Vector4(
                        Mathf.Clamp(desc.densityScale, 0.05f, 2f),
                        Mathf.Clamp(desc.detailAmplitude, 0.1f, 2.5f),
                        lodBlend,
                        dist),
                    lobeStart = lobeStart,
                    lobeCount = lobeCount,
                    archetypeIndex = (uint)archIdx,
                    flags = (warmthByte << 8)
                };

                if (dist <= lod0Dist)
                {
                    gpu.flags |= 1u;
                    EnsureCapacity(ref m_HeroBucket, heroCount + 1);
                    m_HeroBucket[heroCount++] = new SortEntry { distance = dist, gpuData = gpu };
                }
                else if (dist <= lod1Dist)
                {
                    gpu.flags |= 2u;
                    EnsureCapacity(ref m_MidBucket, midCount + 1);
                    m_MidBucket[midCount++] = new SortEntry { distance = dist, gpuData = gpu };

                    // Crossfade band: also emit Far Impostor underneath so Mid -> Far transition has zero pop!
                    if (lodBlend > 1.01f && config.enableBakedImpostorAtlas)
                    {
                        CloudTowerGPU impGpu = gpu;
                        impGpu.flags = (warmthByte << 8) | 4u;
                        EnsureCapacity(ref m_FarBucket, farCount + 1);
                        m_FarBucket[farCount++] = new SortEntry { distance = dist + 0.1f, gpuData = impGpu };
                    }
                }
                else
                {
                    gpu.flags |= 4u;
                    EnsureCapacity(ref m_FarBucket, farCount + 1);
                    m_FarBucket[farCount++] = new SortEntry { distance = dist, gpuData = gpu };
                }
            }

            // Sort each LOD bucket back-to-front (descending camera distance) with zero GC
            if (config.enableDistanceSorting)
            {
                SortBackToFront(m_FarBucket, farCount);
                SortBackToFront(m_MidBucket, midCount);
                SortBackToFront(m_HeroBucket, heroCount);
            }

            // Cap total visible instances while prioritizing Hero -> Mid -> Far
            int keptHero = Mathf.Min(heroCount, maxVisible);
            int remaining = maxVisible - keptHero;
            int keptMid = Mathf.Min(midCount, remaining);
            remaining -= keptMid;
            int keptFar = Mathf.Min(farCount, remaining);

            int totalPacked = keptFar + keptMid + keptHero;
            if (m_PackedUpload.Length < totalPacked)
            {
                m_PackedUpload = new CloudTowerGPU[Mathf.NextPowerOfTwo(Mathf.Max(64, totalPacked))];
            }

            // Pack in exact back-to-front draw order: [Far Impostors | Mid | Hero]
            int cursor = 0;

            // If we capped Far, keep the closest Far towers (which sit at the END of the back-to-front sorted array)
            int farSkip = farCount - keptFar;
            result.farStart = cursor;
            result.farCount = keptFar;
            for (int i = farSkip; i < farCount; i++)
            {
                m_PackedUpload[cursor++] = m_FarBucket[i].gpuData;
            }

            int midSkip = midCount - keptMid;
            result.midStart = cursor;
            result.midCount = keptMid;
            for (int i = midSkip; i < midCount; i++)
            {
                m_PackedUpload[cursor++] = m_MidBucket[i].gpuData;
            }

            int heroSkip = heroCount - keptHero;
            result.heroStart = cursor;
            result.heroCount = keptHero;
            for (int i = heroSkip; i < heroCount; i++)
            {
                m_PackedUpload[cursor++] = m_HeroBucket[i].gpuData;
            }

            result.visibleTowers = totalPacked;
            result.culledTowers = culled + farSkip + midSkip + heroSkip;
            result.cameraInsideCloud = insideAny;
            result.interiorMistFactor = Mathf.Clamp01(bestInsideDepth);
            return result;
        }

        /// <summary>
        /// Evaluates smooth CPU-side macro multi-lobe SDF penetration [0..1] when camera flies inside a tower.
        /// </summary>
        private static float EvaluateCameraInteriorPenetration(
            Vector3 camPosWS,
            in CloudTowerDescriptor desc,
            IReadOnlyList<CloudLobeDescriptor> customLobes)
        {
            Vector3 rel = camPosWS - desc.worldPosition;
            float cosY = Mathf.Cos(-desc.yawRadians);
            float sinY = Mathf.Sin(-desc.yawRadians);
            Vector3 unrot = new Vector3(cosY * rel.x + sinY * rel.z, rel.y, -sinY * rel.x + cosY * rel.z);

            Vector3 localP = new Vector3(
                unrot.x / Mathf.Max(5f, desc.scale.x),
                unrot.y / Mathf.Max(5f, desc.scale.y),
                unrot.z / Mathf.Max(5f, desc.scale.z));

            float h = Mathf.Clamp01(localP.y * 0.5f + 0.5f);
            localP.x -= desc.windShear.x * h * h;
            localP.z -= desc.windShear.y * h * h;

            float minDist = 1e4f;
            if (desc.customLobeStart >= 0 && desc.customLobeCount > 0 && customLobes != null)
            {
                int end = Mathf.Min(customLobes.Count, desc.customLobeStart + desc.customLobeCount);
                for (int i = desc.customLobeStart; i < end; i++)
                {
                    minDist = Mathf.Min(minDist, EvalLobeApproxDist(localP, customLobes[i]));
                }
            }
            else
            {
                CloudLobeDescriptor[] lobes = CloudArchetypeLibrary.GetArchetype(desc.archetype).lobes;
                for (int i = 0; i < lobes.Length; i++)
                {
                    minDist = Mathf.Min(minDist, EvalLobeApproxDist(localP, lobes[i]));
                }
            }

            // Smoothly ramps from 0 at outer cauliflower margin (+0.08) to 1.0 deep inside (-0.24)
            return Mathf.Clamp01((0.08f - minDist) / 0.32f);
        }

        private static float EvalLobeApproxDist(Vector3 p, in CloudLobeDescriptor lobe)
        {
            Vector3 lp = p - lobe.localPosition;
            Vector3 s = lobe.ellipsoidScale;
            Vector3 q = new Vector3(
                lp.x / Mathf.Max(0.15f, s.x),
                lp.y / Mathf.Max(0.15f, s.y),
                lp.z / Mathf.Max(0.15f, s.z));
            return q.magnitude - lobe.radius;
        }

        private static void EnsureCapacity(ref SortEntry[] array, int required)
        {
            if (array.Length < required)
            {
                Array.Resize(ref array, Mathf.NextPowerOfTwo(required));
            }
        }

        /// <summary>
        /// Zero-allocation in-place descending sort (back-to-front by camera distance).
        /// Uses fast insertion sort for small N (&lt;=32) and iterative introsort/quicksort for larger buckets.
        /// </summary>
        private static void SortBackToFront(SortEntry[] arr, int count)
        {
            if (count <= 1)
                return;

            if (count <= 32)
            {
                InsertionSortDescending(arr, 0, count - 1);
                return;
            }

            QuickSortDescending(arr, 0, count - 1);
        }

        private static void InsertionSortDescending(SortEntry[] arr, int left, int right)
        {
            for (int i = left + 1; i <= right; i++)
            {
                SortEntry key = arr[i];
                int j = i - 1;
                while (j >= left && arr[j].distance < key.distance)
                {
                    arr[j + 1] = arr[j];
                    j--;
                }
                arr[j + 1] = key;
            }
        }

        private static void QuickSortDescending(SortEntry[] arr, int left, int right)
        {
            while (right - left > 16)
            {
                int mid = left + ((right - left) >> 1);
                float pivot = arr[mid].distance;
                int i = left;
                int j = right;

                while (i <= j)
                {
                    while (arr[i].distance > pivot) i++;
                    while (arr[j].distance < pivot) j--;
                    if (i <= j)
                    {
                        SortEntry tmp = arr[i];
                        arr[i] = arr[j];
                        arr[j] = tmp;
                        i++;
                        j--;
                    }
                }

                if (j - left < right - i)
                {
                    if (left < j) QuickSortDescending(arr, left, j);
                    left = i;
                }
                else
                {
                    if (i < right) QuickSortDescending(arr, i, right);
                    right = j;
                }
            }

            if (left < right)
            {
                InsertionSortDescending(arr, left, right);
            }
        }
    }
}
