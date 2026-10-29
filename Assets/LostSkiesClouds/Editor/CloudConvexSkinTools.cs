using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>대구조는 안내와 내부 채움으로만 사용하고, 깊이 매립한 봉우리로 외피를 재구성합니다.</summary>
    public static class CloudConvexSkinTools
    {
        [Serializable]
        public sealed class CoverageReport
        {
            public int hullSamples;

            public int coveredSamples;

            public int correctionCaps;

            public int totalLobes;

            public int ridgePuffs;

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
            // Convex norm/plane gradients are bounded by 1/0.97; 2.0 also covers trilinear axis bounds and the quiet base wave.
            profile.bakedStepBound = 2f;
            List<CloudSurfaceClusterTools.Lobe> skin = new List<CloudSurfaceClusterTools.Lobe>();
            List<CloudSurfaceClusterTools.Lobe> puffs = new List<CloudSurfaceClusterTools.Lobe>();
            List<Vector3> coveragePoints = new List<Vector3>();
            Quaternion rotation = Quaternion.Euler(0, profile.orientation, 0);
            for (int index = 0; index < profile.primary.Length; index++)
            {
                CloudBillowFormationProfile.Mass mass = profile.primary[index];
                Add(primary, rotation * mass.center, rotation, mass.radii, index * 0.13f);
                // Interior supports are deliberately smaller than the guide hull and cannot expose its original balloon surface.
                Add(skin, rotation * mass.center, rotation, mass.radii * 0.65f, index * 0.13f);
                int count = Mathf.Clamp(Mathf.CeilToInt(mass.radii.magnitude * 0.024f), 32, 80);
                for (int sample = 0; sample < count; sample++)
                {
                    Vector3 direction = SphereDirection(sample, count, index * 0.41f);
                    Vector3 point = mass.center + Vector3.Scale(direction, mass.radii);
                    if (point.y < profile.baseHeight + 240 || HullDistance(profile, point) < -45)
                    {
                        continue;
                    }
                    Vector3 normal = new Vector3(direction.x / mass.radii.x, direction.y / mass.radii.y, direction.z / mass.radii.z).normalized;
                    uint key = unchecked((uint)(profile.seed + index * 7919 + sample * 191));
                    float capScale = Mathf.Min(1f, Mathf.Max(mass.radii.x, mass.radii.z) / 700f);
                    AddSkinCap(profile, skin, rotation * point, rotation * normal, key,
                        normal.y > -0.05f && point.y > profile.baseHeight + 1000, capScale, puffs);
                }
                for (int sample = 0; sample < 512; sample++)
                {
                    Vector3 direction = SphereDirection(sample, 512, index * 0.29f);
                    Vector3 point = mass.center + Vector3.Scale(direction, mass.radii);
                    if (point.y >= profile.baseHeight + 260 && HullDistance(profile, point) >= -20)
                    {
                        coveragePoints.Add(rotation * point);
                    }
                }
            }
            CloudSurfaceFormationProfile hullProfile = UnityEngine.Object.Instantiate(profile.surface);
            try
            {
                hullProfile.fusion = 0.28f;
                CloudSurfaceClusterTools.Report report = new CloudSurfaceClusterTools.Report();
                report.roots = primary.Count;
                report.lobes = primary.Count;
                CloudSurfaceClusterTools.BakeLobes(hullProfile, primary, report, folder, true, 128,
                    "Docs/Validation/PaintReviewV3/Hull", profile, true, "MacroHull.asset", "Assets/LostSkiesClouds/Runtime/CloudConvexSkinBaker.compute");
                profile.macroHull = hullProfile.volume;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hullProfile);
            }
            CoverageReport coverage = new CoverageReport();
            BakeSkin(profile, folder, skin);
            CloudSurfaceClusterTools.FieldReader field = new CloudSurfaceClusterTools.FieldReader(profile.surface.volume, profile.surface.foundation.radii);
            // Project ridge candidates onto the completed medium envelope: neighbouring caps must not bury the small growth.
            for (int index = 0; index < puffs.Count; index++)
            {
                CloudSurfaceClusterTools.Lobe puff = puffs[index];
                Vector3 origin = new Vector3(puff.center.x, puff.center.y, puff.center.z);
                Vector3 normal = new Vector3(puff.forward.x, puff.forward.y, puff.forward.z);
                Vector3 position = origin;
                float goal = -puff.forward.w * 0.25f;
                for (int step = 0; step < 24; step++)
                {
                    float distance = field.Sample(position);
                    if (distance >= goal || (position - origin).sqrMagnitude > 800f * 800f)
                    {
                        break;
                    }
                    position += normal * Mathf.Clamp(goal - distance, 10f, 70f);
                }
                if (field.Sample(position) < goal - 10f || field.Sample(position) > puff.forward.w * 0.35f)
                {
                    continue;
                }
                puff.center = new Vector4(position.x, position.y, position.z, puff.center.w);
                skin.Add(puff);
                coverage.ridgePuffs++;
                coverage.maximumPuffProjection = Mathf.Max(coverage.maximumPuffProjection, (position - origin).magnitude);
            }
            if (coverage.ridgePuffs > 0)
            {
                BakeSkin(profile, folder, skin);
                field = new CloudSurfaceClusterTools.FieldReader(profile.surface.volume, profile.surface.foundation.radii);
            }
            for (int index = 0; index < coveragePoints.Count; index++)
            {
                Vector3 point = coveragePoints[index];
                if (field.Sample(point) > -5f)
                {
                    Vector3 local = Quaternion.Inverse(rotation) * point;
                    Vector3 normal = rotation * HullNormal(profile, local);
                    AddSkinCap(profile, skin, point, normal, (uint)(profile.seed + index * 3779), false);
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
            Directory.CreateDirectory("Docs/Validation/PaintReviewV3");
            File.WriteAllText("Docs/Validation/PaintReviewV3/Coverage.json", JsonUtility.ToJson(coverage, true));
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
                "Docs/Validation/PaintReviewV3/Skin", profile, false, "SurfaceField.asset",
                "Assets/LostSkiesClouds/Runtime/CloudConvexSkinBaker.compute");
        }

        /// <summary>봉우리 중심을 깊이 묻고 비대칭 접선 축으로 구슬의 완전한 원호를 피합니다.</summary>
        private static void AddSkinCap(CloudBillowFormationProfile profile, List<CloudSurfaceClusterTools.Lobe> lobes,
            Vector3 point, Vector3 normal, uint key, bool detail, float scale = 1f, List<CloudSurfaceClusterTools.Lobe> puffs = null)
        {
            float radius = Mathf.Lerp(profile.secondaryRadius.x, profile.secondaryRadius.y, CloudSurfaceClusterTools.Random(key, 0)) * scale;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, normal)
                * Quaternion.AngleAxis(CloudSurfaceClusterTools.Random(key, 1) * 360f, Vector3.forward);
            float embedding = 0.64f;
            if (detail)
            {
                // Visible growth varies independently of the quiet gap-filling skin, avoiding a uniform offset sphere.
                embedding = Mathf.Lerp(0.28f, 0.66f, CloudSurfaceClusterTools.Random(key, 9));
            }
            Vector3 center = point - normal * radius * embedding;
            Vector3 radii = new Vector3(radius * Mathf.Lerp(0.93f, 1.18f, CloudSurfaceClusterTools.Random(key, 2)),
                radius * Mathf.Lerp(0.88f, 1.13f, CloudSurfaceClusterTools.Random(key, 3)),
                radius * Mathf.Lerp(1.35f, 1.70f, CloudSurfaceClusterTools.Random(key, 10)));
            Add(lobes, center, rotation, radii, CloudSurfaceClusterTools.Random(key, 4));
            if (!detail || puffs == null || CloudSurfaceClusterTools.Random(key, 13) < 0.40f)
            {
                return;
            }
            for (int child = 0; child < Mathf.Clamp(profile.tertiaryPerSecondary, 0, 4); child++)
            {
                uint salt = (uint)(20 + child * 11);
                float angle = CloudSurfaceClusterTools.Random(key, 14) * Mathf.PI * 2 + child * 0.65f;
                Vector3 radial = rotation * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                float small = Mathf.Lerp(profile.tertiaryRadius.x, profile.tertiaryRadius.y, CloudSurfaceClusterTools.Random(key, salt + 1)) * scale;
                // Seat each small puff on the ellipsoid surface, rather than hiding it beneath the taller parent axis.
                float ridge = Mathf.Lerp(0.62f, 0.82f, CloudSurfaceClusterTools.Random(key, salt + 3));
                Vector3 childCenter = center + normal * (radii.z * Mathf.Sqrt(1f - ridge * ridge) - small * 0.30f)
                    + radial * radius * ridge;
                Add(puffs, childCenter, rotation, new Vector3(small * 1.12f, small, small * 0.82f),
                    CloudSurfaceClusterTools.Random(key, salt + 2));
            }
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

