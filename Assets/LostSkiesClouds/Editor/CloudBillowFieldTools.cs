using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>균일 격자 대신 큰 구조의 표면에서 중·소 구름을 성장시킵니다.</summary>
    public static class CloudBillowFieldTools
    {
        /// <summary>개수가 제한된 세 계층 로브를 만들고 공간 빈을 쓰는 GPU 베이커에 전달합니다.</summary>
        public static CloudSurfaceClusterTools.Report Bake(CloudBillowFormationProfile profile, string folder, int size)
        {
            if (size < 64 || size > 384 || size % 8 != 0 || profile.secondaryRadius.x < 100f
                || profile.secondaryRadius.y < profile.secondaryRadius.x || profile.tertiaryRadius.x < 40f
                || profile.tertiaryRadius.y < profile.tertiaryRadius.x)
            {
                throw new InvalidOperationException("Use a 64..384 grid divisible by 8 and ordered positive radius ranges.");
            }
            if (EditorApplication.isPlaying || profile.primary == null || profile.primary.Length == 0 || profile.primary.Length > 16)
            {
                throw new InvalidOperationException("Stop Play and provide 1 to 16 structural masses.");
            }
            List<CloudSurfaceClusterTools.Lobe> lobes = new List<CloudSurfaceClusterTools.Lobe>();
            Quaternion rotation = Quaternion.Euler(0f, profile.orientation, 0f);
            int secondaryCount = Mathf.Clamp(profile.secondaryPerMass, 0, 24);
            int tertiaryCount = Mathf.Clamp(profile.tertiaryPerSecondary, 0, 8);
            for (int index = 0; index < profile.primary.Length; index++)
            {
                CloudBillowFormationProfile.Mass mass = profile.primary[index];
                if (mass.radii.x < 100f || mass.radii.y < 100f || mass.radii.z < 100f)
                {
                    throw new InvalidOperationException("Structural radii must be at least 100 metres.");
                }
                uint key = unchecked((uint)(profile.seed + index * 9631));
                Add(lobes, rotation * mass.center, rotation, mass.radii, Random(key, 0));
                for (int child = 0; child < secondaryCount; child++)
                {
                    uint salt = (uint)(10 + child * 17);
                    Vector3 direction = Direction(key, salt, child, secondaryCount);
                    Vector3 normal = new Vector3(direction.x / mass.radii.x, direction.y / mass.radii.y, direction.z / mass.radii.z).normalized;
                    float radius = Mathf.Lerp(profile.secondaryRadius.x, profile.secondaryRadius.y, Random(key, salt + 2));
                    Vector3 center = mass.center + Vector3.Scale(direction, mass.radii) - normal * radius * 0.05f;
                    Add(lobes, rotation * center, rotation, new Vector3(radius, radius * 1.12f, radius * 0.92f), Random(key, salt + 3));
                    Quaternion localRotation = Quaternion.FromToRotation(Vector3.up, normal);
                    for (int detail = 0; detail < tertiaryCount; detail++)
                    {
                        uint detailSalt = salt + 1000u + (uint)(detail * 13);
                        Vector3 outward = localRotation * Direction(key, detailSalt, detail, tertiaryCount);
                        float smallRadius = Mathf.Lerp(profile.tertiaryRadius.x, profile.tertiaryRadius.y, Random(key, detailSalt + 2));
                        Vector3 smallCenter = center + outward * radius * 0.86f;
                        Add(lobes, rotation * smallCenter, rotation * localRotation,
                            new Vector3(smallRadius, smallRadius * 1.05f, smallRadius * 0.86f), Random(key, detailSalt + 3));
                    }
                }
            }
            CloudSurfaceClusterTools.Report report = new CloudSurfaceClusterTools.Report();
            report.roots = profile.primary.Length;
            report.lobes = lobes.Count;
            CloudSurfaceClusterTools.Report result = CloudSurfaceClusterTools.BakeLobes(profile.surface, lobes, report, folder, true, size,
                "Docs/Validation/PaintProposalStudy", profile);
            profile.bakeRevision++;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return result;
        }

        /// <summary>축 벡터와 반경을 기존 64바이트 GPU 계약으로 기록합니다.</summary>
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

        /// <summary>안정적인 난수와 황금각으로 표면을 분산하되 밑면의 돌출은 억제합니다.</summary>
        private static Vector3 Direction(uint key, uint salt, int index, int count)
        {
            float height = Mathf.Lerp(-0.22f, 0.96f, (index + Random(key, salt)) / Mathf.Max(1, count));
            float angle = index * 2.399963f + Random(key, salt + 1) * 1.2f;
            float radial = Mathf.Sqrt(Mathf.Max(0f, 1f - height * height));
            return new Vector3(Mathf.Cos(angle) * radial, height, Mathf.Sin(angle) * radial);
        }

        /// <summary>기존 정수 난수를 재사용해 베이크 재현성을 유지합니다.</summary>
        private static float Random(uint key, uint salt)
        {
            return CloudSurfaceClusterTools.Random(key, salt);
        }
    }
}
