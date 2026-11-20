using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>대구조는 안내와 내부 채움으로만 사용하고, 깊이 매립한 봉우리로 외피를 재구성합니다.</summary>
    public static class CloudTerracedSkinTools
    {
        [Serializable]
        public sealed class CoverageReport
        {
            public int hullSamples;

            public int coveredSamples;

            public int correctionCaps;

            public int totalLobes;

            public int ridgePuffs;

            public int lightingParents;

            public float maximumPuffProjection;

            public float coveredFraction;
        }

        /// <summary>독립 거시 필드와 피부 필드를 베이크하고 실제 GPU 필드의 대구조 피복을 검사합니다.</summary>
        public static CoverageReport Bake(CloudBillowFormationProfile profile, string folder)
        {
            if (EditorApplication.isPlaying || profile.primary == null || profile.primary.Length > 16)
            {
                throw new InvalidOperationException("Stop Play and provide a bounded structural profile.");
            }
            List<CloudSurfaceClusterTools.Lobe> primary = new List<CloudSurfaceClusterTools.Lobe>();
            // Facet gradients are bounded by 1/0.86. The 3.0 empty-space bound covers trilinear axes and the rolled base gradient.
            profile.bakedStepBound = 3f;
            List<CloudSurfaceClusterTools.Lobe> skin = new List<CloudSurfaceClusterTools.Lobe>();
            List<CloudSurfaceClusterTools.Lobe> parentCandidates = new List<CloudSurfaceClusterTools.Lobe>();
            List<Vector3> coveragePoints = new List<Vector3>();
            Quaternion rotation = Quaternion.Euler(0, profile.orientation, 0);
            for (int index = 0; index < profile.primary.Length; index++)
            {
                CloudBillowFormationProfile.Mass mass = profile.primary[index];
                Add(primary, rotation * mass.center, rotation, mass.radii, index * 0.13f);
                // Interior supports are deliberately smaller than the guide hull and cannot expose its original balloon surface.
                Add(skin, rotation * mass.center, rotation, mass.radii * 0.72f, index * 0.13f);
                int count = Mathf.Clamp(Mathf.CeilToInt(mass.radii.magnitude * 0.012f), 14, 40);
                for (int sample = 0; sample < count; sample++)
                {
                    Vector3 direction = SphereDirection(sample, count, index * 0.41f);
                    Vector3 point = mass.center + Vector3.Scale(direction, mass.radii);
                    if (point.y < BottomHeight(profile, point) + 240 || HullDistance(profile, point) < -45)
                    {
                        continue;
                    }
                    Vector3 normal = new Vector3(direction.x / mass.radii.x, direction.y / mass.radii.y, direction.z / mass.radii.z).normalized;
                    uint key = unchecked((uint)(profile.seed + index * 7919 + sample * 191));
                    float capScale = Mathf.Clamp(Mathf.Min(mass.radii.x, Mathf.Min(mass.radii.y, mass.radii.z)) / 700f, 0.35f, 1f);
                    AddSkinCap(profile, skin, rotation * point, rotation * normal, key, capScale);
                    if (normal.y > -0.2f)
                    {
                        parentCandidates.Add(skin[skin.Count - 1]);
                    }
                }
                for (int sample = 0; sample < 512; sample++)
                {
                    Vector3 direction = SphereDirection(sample, 512, index * 0.29f);
                    Vector3 point = mass.center + Vector3.Scale(direction, mass.radii);
                    if (point.y >= BottomHeight(profile, point) + 300 && HullDistance(profile, point) >= -20)
                    {
                        coveragePoints.Add(rotation * point);
                    }
                }
            }
            AddLightingParents(primary, parentCandidates);
            CloudSurfaceFormationProfile hullProfile = UnityEngine.Object.Instantiate(profile.surface);
            try
            {
                hullProfile.fusion = 0.28f;
                CloudSurfaceClusterTools.Report report = new CloudSurfaceClusterTools.Report();
                report.roots = profile.primary.Length;
                report.lobes = primary.Count;
                CloudSurfaceClusterTools.BakeLobes(hullProfile, primary, report, folder, true, 128,
                    "Docs/Validation/PaintReviewV5/Hull", profile, true, "MacroHull.asset", "Assets/LostSkiesClouds/Runtime/CloudTerracedSkinBaker.compute");
                profile.macroHull = hullProfile.volume;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hullProfile);
            }
            CoverageReport coverage = new CoverageReport();
            coverage.lightingParents = primary.Count - profile.primary.Length;
            BakeSkin(profile, folder, skin);
            CloudSurfaceClusterTools.FieldReader field = new CloudSurfaceClusterTools.FieldReader(profile.surface.volume, profile.surface.foundation.radii);
            AddRidgeClusters(profile, skin, field, rotation, coverage);
            if (coverage.ridgePuffs > 0)
            {
                BakeSkin(profile, folder, skin);
                field = new CloudSurfaceClusterTools.FieldReader(profile.surface.volume, profile.surface.foundation.radii);
            }
            List<Vector3> correctionCenters = new List<Vector3>();
            for (int index = 0; index < coveragePoints.Count; index++)
            {
                Vector3 point = coveragePoints[index];
                if (field.Sample(point) > -5f)
                {
                    // One broad cap can cover many neighbouring audit samples. Avoid turning gap repair into a dense bead layer.
                    bool nearbyCorrection = false;
                    foreach (Vector3 center in correctionCenters)
                    {
                        if ((point - center).sqrMagnitude < 400f * 400f)
                        {
                            nearbyCorrection = true;
                            break;
                        }
                    }
                    if (nearbyCorrection)
                    {
                        continue;
                    }
                    correctionCenters.Add(point);
                    Vector3 local = Quaternion.Inverse(rotation) * point;
                    Vector3 normal = rotation * HullNormal(profile, local);
                    AddSkinCap(profile, skin, point, normal, (uint)(profile.seed + index * 3779));
                    coverage.correctionCaps++;
                }
            }
            if (coverage.correctionCaps > 0)
            {
                BakeSkin(profile, folder, skin);
                field = new CloudSurfaceClusterTools.FieldReader(profile.surface.volume, profile.surface.foundation.radii);
            }
            coverage.hullSamples = coveragePoints.Count;
            foreach (Vector3 point in coveragePoints)
            {
                if (field.Sample(point) <= 0f)
                {
                    coverage.coveredSamples++;
                }
            }
            coverage.coveredFraction = coverage.coveredSamples / (float)Mathf.Max(1, coverage.hullSamples);
            coverage.totalLobes = skin.Count;
            profile.bakeRevision++;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Docs/Validation/PaintReviewV5");
            File.WriteAllText("Docs/Validation/PaintReviewV5/Coverage.json", JsonUtility.ToJson(coverage, true));
            if (coverage.coveredFraction < 0.98f)
            {
                throw new InvalidOperationException("Insufficient sampled hull coverage: " + JsonUtility.ToJson(coverage));
            }
            return coverage;
        }

        /// <summary>공간 빈과 고정 상한을 유지하면서 최종 피부만 평가합니다.</summary>
        private static void BakeSkin(CloudBillowFormationProfile profile, string folder, List<CloudSurfaceClusterTools.Lobe> lobes)
        {
            if (lobes.Count > 4000)
            {
                throw new InvalidOperationException("The envelope exceeds the 4000-lobe bake budget.");
            }
            CloudSurfaceClusterTools.Report report = new CloudSurfaceClusterTools.Report();
            report.roots = profile.primary.Length;
            report.lobes = lobes.Count;
            CloudSurfaceClusterTools.BakeLobes(profile.surface, lobes, report, folder, true, 384,
                "Docs/Validation/PaintReviewV5/Skin", profile, false, "SurfaceField.asset",
                "Assets/LostSkiesClouds/Runtime/CloudTerracedSkinBaker.compute");
        }

        /// <summary>GPU와 같은 원형 외곽 상승면을 사용해 의도적으로 말려 올라간 밑면을 피복 결함으로 세지 않습니다.</summary>
        private static float BottomHeight(CloudBillowFormationProfile profile, Vector3 point)
        {
            float radial = new Vector2(point.x, point.z).magnitude / 1850f;
            float blend = Mathf.Clamp01((radial - 0.45f) / 0.70f);
            float roll = blend * blend * (3f - 2f * blend);
            return profile.baseHeight + roll * 450f;
        }

        /// <summary>작은 퍼프를 제외하고 크고 떨어진 대표 캡만 거시 조명장에 추가해 넓은 돔의 굴곡을 보존합니다.</summary>
        private static void AddLightingParents(List<CloudSurfaceClusterTools.Lobe> hull,
            List<CloudSurfaceClusterTools.Lobe> candidates)
        {
            List<Vector3> selected = new List<Vector3>();
            for (int slot = 0; slot < 16; slot++)
            {
                int best = -1;
                float largest = 0;
                for (int index = 0; index < candidates.Count; index++)
                {
                    CloudSurfaceClusterTools.Lobe candidate = candidates[index];
                    float size = Mathf.Min(candidate.right.w, Mathf.Min(candidate.up.w, candidate.forward.w));
                    Vector3 center = new Vector3(candidate.center.x, candidate.center.y, candidate.center.z);
                    bool separated = true;
                    foreach (Vector3 previous in selected)
                    {
                        if ((center - previous).sqrMagnitude < 900f * 900f)
                        {
                            separated = false;
                            break;
                        }
                    }
                    if (separated && size > largest && size > 550f)
                    {
                        best = index;
                        largest = size;
                    }
                }
                if (best < 0)
                {
                    break;
                }
                CloudSurfaceClusterTools.Lobe chosen = candidates[best];
                hull.Add(chosen);
                selected.Add(new Vector3(chosen.center.x, chosen.center.y, chosen.center.z));
                candidates.RemoveAt(best);
            }
        }

        /// <summary>큰 돔은 깊게 매립하고 넓은 접선 반경을 남겨 전면의 균일한 자갈 모양을 피합니다.</summary>
        private static void AddSkinCap(CloudBillowFormationProfile profile, List<CloudSurfaceClusterTools.Lobe> lobes,
            Vector3 point, Vector3 normal, uint key, float scale = 1f)
        {
            float radius = Mathf.Lerp(profile.secondaryRadius.x, profile.secondaryRadius.y, CloudSurfaceClusterTools.Random(key, 0)) * scale;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, normal)
                * Quaternion.AngleAxis(CloudSurfaceClusterTools.Random(key, 1) * 360f, Vector3.forward);
            float embedding = Mathf.Lerp(0.20f, 0.78f, CloudSurfaceClusterTools.Random(key, 9));
            Vector3 center = point - normal * radius * embedding;
            Vector3 radii = new Vector3(radius * Mathf.Lerp(0.98f, 1.20f, CloudSurfaceClusterTools.Random(key, 2)),
                radius * Mathf.Lerp(0.95f, 1.17f, CloudSurfaceClusterTools.Random(key, 3)),
                radius * Mathf.Lerp(1.35f, 1.65f, CloudSurfaceClusterTools.Random(key, 10)));

            Add(lobes, center, rotation, radii, CloudSurfaceClusterTools.Random(key, 4));
        }

        /// <summary>카메라와 무관한 다섯 외곽 구역에만 작은 퍼프를 붙이고 정수리와 넓은 복부는 비웁니다.</summary>
        private static void AddRidgeClusters(CloudBillowFormationProfile profile, List<CloudSurfaceClusterTools.Lobe> skin,
            CloudSurfaceClusterTools.FieldReader field, Quaternion orientation, CoverageReport report)
        {
            Vector3[] anchors = new Vector3[]
            {
                new Vector3(-2350, -600, 700),
                new Vector3(1900, 2200, 400),
                new Vector3(-2100, 450, -650),
                new Vector3(-350, 850, 1050),
                new Vector3(2450, -650, -550)
            };
            Vector3[] directions = new Vector3[]
            {
                new Vector3(-1, 0.25f, 0.35f),
                new Vector3(1, 0.2f, 0.25f),
                new Vector3(-0.6f, 0.2f, -1),
                new Vector3(-0.2f, 0.5f, 1),
                new Vector3(1, 0.1f, -0.4f)
            };

            for (int cluster = 0; cluster < anchors.Length; cluster++)
            {
                Vector3 axis = directions[cluster].normalized;
                Quaternion frame = Quaternion.FromToRotation(Vector3.forward, axis);
                for (int index = 0; index < 12; index++)
                {
                    uint key = (uint)(profile.seed + cluster * 3571 + index * 271);
                    float angle = index * 2.399963f;
                    float spread = Mathf.Sqrt((index + 0.5f) / 12f) * 340f;
                    Vector3 tangent = frame * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                    Vector3 candidate = orientation * (anchors[cluster] + tangent * spread);
                    Vector3 outward = orientation * axis;
                    Vector3 surface;
                    if (!FindBoundary(field, candidate, outward, out surface))
                    {
                        continue;
                    }
                    Vector3 normal = field.Normal(surface);
                    float radius = Mathf.Lerp(profile.tertiaryRadius.x, profile.tertiaryRadius.y, CloudSurfaceClusterTools.Random(key, 0));
                    // This SDF is negative inside: a negative offset buries the centre deeper than the V3 quarter-radius goal.
                    Vector3 center = surface - normal * radius * 0.62f;
                    Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, normal)
                        * Quaternion.AngleAxis(CloudSurfaceClusterTools.Random(key, 1) * 360f, Vector3.forward);
                    Add(skin, center, rotation, new Vector3(radius * 1.12f, radius, radius * 0.95f),
                        CloudSurfaceClusterTools.Random(key, 2));
                    report.ridgePuffs++;
                    report.maximumPuffProjection = Mathf.Max(report.maximumPuffProjection, Vector3.Distance(candidate, surface));
                }
            }
        }

        /// <summary>유한 길이의 내부/외부 구간을 찾고 이분 탐색으로 실제 베이크 외피에 후보를 부착합니다.</summary>
        private static bool FindBoundary(CloudSurfaceClusterTools.FieldReader field, Vector3 candidate, Vector3 outward,
            out Vector3 surface)
        {
            Vector3 low = candidate - outward * 1500f;
            Vector3 high = candidate + outward * 1500f;
            surface = candidate;
            if (field.Sample(low) >= 0 || field.Sample(high) <= 0)
            {
                return false;
            }
            for (int step = 0; step < 16; step++)
            {
                Vector3 middle = (low + high) * 0.5f;
                if (field.Sample(middle) < 0)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }
            surface = (low + high) * 0.5f;
            return true;
        }

        /// <summary>표면 전체를 시간에 의존하지 않는 황금각으로 덮습니다.</summary>
        private static Vector3 SphereDirection(int index, int count, float phase)
        {
            float y = 1f - 2f * (index + 0.5f) / count;
            float angle = index * 2.399963f + phase;
            float radial = Mathf.Sqrt(Mathf.Max(0, 1 - y * y));
            return new Vector3(Mathf.Cos(angle) * radial, y, Mathf.Sin(angle) * radial);
        }

        /// <summary>주요 타원체의 정확한 영점과 보수적 거리로 내부에 숨은 후보를 제외합니다.</summary>
        private static float HullDistance(CloudBillowFormationProfile profile, Vector3 point)
        {
            float distance = 60000;
            foreach (CloudBillowFormationProfile.Mass mass in profile.primary)
            {
                Vector3 delta = point - mass.center;
                Vector3 q = new Vector3(delta.x / mass.radii.x, delta.y / mass.radii.y, delta.z / mass.radii.z);
                float radius = Mathf.Min(mass.radii.x, Mathf.Min(mass.radii.y, mass.radii.z));
                distance = Mathf.Min(distance, (q.magnitude - 1) * radius);
            }
            return distance;
        }

        /// <summary>피복 보정 위치의 대구조 법선을 구합니다.</summary>
        private static Vector3 HullNormal(CloudBillowFormationProfile profile, Vector3 point)
        {
            const float step = 25;
            return new Vector3(HullDistance(profile, point + Vector3.right * step) - HullDistance(profile, point - Vector3.right * step),
                HullDistance(profile, point + Vector3.up * step) - HullDistance(profile, point - Vector3.up * step),
                HullDistance(profile, point + Vector3.forward * step) - HullDistance(profile, point - Vector3.forward * step)).normalized;
        }

        /// <summary>기존 64바이트 축/반경 GPU 계약으로 타원체를 기록합니다.</summary>
        private static void Add(List<CloudSurfaceClusterTools.Lobe> lobes, Vector3 center, Quaternion rotation, Vector3 radii, float seed)
        {
            CloudSurfaceClusterTools.Lobe lobe = new CloudSurfaceClusterTools.Lobe();
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Vector3 forward = rotation * Vector3.forward;
            lobe.center = new Vector4(center.x, center.y, center.z, seed);
            lobe.right = new Vector4(right.x, right.y, right.z, radii.x);
            lobe.up = new Vector4(up.x, up.y, up.z, radii.y);
            lobe.forward = new Vector4(forward.x, forward.y, forward.z, radii.z);
            lobes.Add(lobe);
        }
    }
}

