using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>안내 메시의 내부/주변에서 입자를 선택하고, 원래 메시 몸체를 남기지 않는 부피를 만듭니다.</summary>
    public static class CloudParticleFieldTools
    {
        /// <summary>밀도는 광학 불투명도가 아닌 생성 입자 수를 제어하며 같은 시드의 부분집합을 유지합니다.</summary>
        public static CloudSurfaceClusterTools.Report Bake(CloudParticleFormationProfile profile, string folder, int size, string reportFolder)
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before reconstructing a cloudlet field.");
            }
            CloudMeshGuidedFormationProfile guide = profile.surface.foundation;
            CloudSurfaceClusterTools.FieldReader field = new CloudSurfaceClusterTools.FieldReader(guide.volume, guide.radii);
            List<CloudSurfaceClusterTools.Lobe> lobes = new List<CloudSurfaceClusterTools.Lobe>();
            CloudSurfaceClusterTools.Report report = new CloudSurfaceClusterTools.Report();
            int side = Mathf.CeilToInt(guide.radii.y * 1.25f / profile.spacing);
            for (int z = -side; z <= side; z++)
            {
                for (int y = -side; y <= side; y++)
                {
                    for (int x = -side; x <= side; x++)
                    {
                        uint key = unchecked((uint)x * 747796405u + (uint)y * 2891336453u + (uint)z * 277803737u + (uint)profile.seed);
                        if (CloudSurfaceClusterTools.Random(key, 0) > profile.density)
                        {
                            continue;
                        }
                        Vector3 center = new Vector3(x + 0.12f + CloudSurfaceClusterTools.Random(key, 1) * 0.76f,
                            y + 0.12f + CloudSurfaceClusterTools.Random(key, 2) * 0.76f,
                            z + 0.12f + CloudSurfaceClusterTools.Random(key, 3) * 0.76f) * profile.spacing;
                        if (field.Sample(center) > profile.exteriorBand)
                        {
                            continue;
                        }
                        float random = CloudSurfaceClusterTools.Random(key, 4);
                        float radius = Mathf.Lerp(profile.radiusRange.x, profile.radiusRange.y, random);
                        Quaternion rotation = Quaternion.Euler(CloudSurfaceClusterTools.Random(key, 5) * 45f,
                            CloudSurfaceClusterTools.Random(key, 6) * 360f, CloudSurfaceClusterTools.Random(key, 7) * 45f);
                        Vector3 right = rotation * Vector3.right;
                        Vector3 up = rotation * Vector3.up;
                        Vector3 forward = rotation * Vector3.forward;
                        CloudSurfaceClusterTools.AddLobe(lobes, center, right, up, forward, radius, 0.92f, random);
                        report.roots++;
                        for (int child = 0; child < profile.children; child++)
                        {
                            uint salt = (uint)(20 + child * 7);
                            float height = Mathf.Lerp(-0.65f, 0.9f, CloudSurfaceClusterTools.Random(key, salt));
                            float angle = CloudSurfaceClusterTools.Random(key, salt + 1) * Mathf.PI * 2f;
                            float radial = Mathf.Sqrt(1f - height * height);
                            Vector3 direction = rotation * new Vector3(Mathf.Cos(angle) * radial, height, Mathf.Sin(angle) * radial);
                            Vector3 childCenter = center + direction * radius * 0.82f;
                            float childRadius = radius * Mathf.Lerp(0.25f, 0.43f, CloudSurfaceClusterTools.Random(key, salt + 2));
                            CloudSurfaceClusterTools.AddLobe(lobes, childCenter, right, up, forward, childRadius, 0.95f,
                                CloudSurfaceClusterTools.Random(key, salt + 3));
                        }
                    }
                }
            }
            report.lobes = lobes.Count;
            if (lobes.Count == 0)
            {
                throw new InvalidOperationException("The selected particle density produced no cloudlets.");
            }
            CloudSurfaceClusterTools.BakeLobes(profile.surface,
                lobes, report, folder, true, size, reportFolder);
            // The second hierarchy follows the newly reconstructed skin, never the guide mesh surface.
            CloudSurfaceClusterTools.FieldReader skin = new CloudSurfaceClusterTools.FieldReader(profile.surface.volume, guide.radii);
            CloudSurfaceClusterTools.Report skinReport = new CloudSurfaceClusterTools.Report();
            lobes.AddRange(CloudSurfaceClusterTools.BuildLobes(profile.surface, skin, skinReport));
            CloudSurfaceClusterTools.Report finalReport = new CloudSurfaceClusterTools.Report();
            finalReport.roots = report.roots + skinReport.roots;
            finalReport.lobes = lobes.Count;
            CloudSurfaceClusterTools.Report result = CloudSurfaceClusterTools.BakeLobes(profile.surface,
                lobes, finalReport, folder, true, size, reportFolder);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return result;
        }
    }
}
