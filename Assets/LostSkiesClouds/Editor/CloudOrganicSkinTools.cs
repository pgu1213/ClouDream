using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using P = ClouDream.LostSkies.Editor.CloudOrganicPrimitiveMath.Primitive;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>원시 도형의 실제 표면에 큰 캡·중간 돔·얕은 볼록 잔주름을 순서대로 붙입니다.</summary>
    public static class CloudOrganicSkinTools
    {
        private struct Sample
        {
            public Vector3 position;
            public Vector3 normal;
            public uint key;
        }

        [Serializable]
        public sealed class Report
        {
            public int guidePrimitives;
            public int parentCaps;
            public int mesoDomes;
            public int shallowWrinkles;
            public int correctionCaps;
            public int totalPrimitives;
            public int coverageSamples;
            public int coveredSamples;
            public float coveredFraction;
        }

        /// <summary>상한이 있는 세 조형 단계를 베이크하고 이전 연구가 소유한 에셋은 수정하지 않습니다.</summary>
        public static Report Bake(CloudOrganicFormationProfile formation, string folder, string reports)
        {
            if (EditorApplication.isPlaying || formation.guide == null || formation.guide.Length < 1 || formation.guide.Length > 32)
            {
                throw new InvalidOperationException("Stop Play and provide 1..32 structural primitives.");
            }
            CloudBillowFormationProfile volume = formation.volume;
            volume.bakedStepBound = 3f;
            Quaternion orientation = Quaternion.Euler(0, volume.orientation, 0);
            List<P> guides = new List<P>();
            List<P> skin = new List<P>();
            for (int index = 0; index < formation.guide.Length; index++)
            {
                CloudGuidePrimitive definition = formation.guide[index];
                CloudOrganicPrimitiveMath.Validate(definition);
                guides.Add(CloudOrganicPrimitiveMath.Create(definition, orientation, 0, Random((uint)index, 3)));
                CloudGuidePrimitive interior = definition;
                interior.size *= 0.72f;
                interior.rounding *= 0.72f;
                skin.Add(CloudOrganicPrimitiveMath.Create(interior, orientation, 0, Random((uint)index, 3)));
            }
            Texture3D guideField = CloudOrganicFieldTools.Bake(formation, guides, folder, "GuideField", 128, true, false, reports);
            CloudSurfaceClusterTools.FieldReader guide = new CloudSurfaceClusterTools.FieldReader(guideField, volume.surface.foundation.radii);
            List<Sample> candidates = SurfaceSamples(formation, guide);
            List<Sample> chosen = SelectCaps(formation, candidates);
            List<P> parents = new List<P>();
            foreach (Sample sample in chosen)
            {
                P cap = MakeParent(formation, guide, sample);
                skin.Add(cap);
                parents.Add(cap);
            }
            if (parents.Count < 8)
            {
                throw new InvalidOperationException("Insufficient visible organic parent caps.");
            }
            Report report = new Report();
            report.guidePrimitives = guides.Count;
            Texture3D field = CloudOrganicFieldTools.Bake(formation, skin, folder, "SurfaceField", 384, false, true, reports);
            CloudSurfaceClusterTools.FieldReader reader = new CloudSurfaceClusterTools.FieldReader(field, volume.surface.foundation.radii);
            List<Vector3> repaired = new List<Vector3>();
            int stride = Mathf.Max(1, candidates.Count / 2000);
            for (int index = 0; index < candidates.Count; index += stride)
            {
                Sample sample = candidates[index];
                if (reader.Sample(sample.position) <= -4 || Nearby(repaired, sample.position, 400))
                {
                    continue;
                }
                P cap = MakeParent(formation, guide, sample);
                parents.Add(cap);
                skin.Add(cap);
                repaired.Add(sample.position);
                report.correctionCaps++;
                if (report.correctionCaps > 96)
                {
                    throw new InvalidOperationException("Organic coverage repair budget exceeded.");
                }
            }
            if (report.correctionCaps > 0)
            {
                field = CloudOrganicFieldTools.Bake(formation, skin, folder, "SurfaceField", 384, false, true, reports);
                reader = new CloudSurfaceClusterTools.FieldReader(field, volume.surface.foundation.radii);
            }
            List<P> lighting = new List<P>(guides);
            SelectLightingParents(parents, lighting);
            volume.macroHull = CloudOrganicFieldTools.Bake(formation, lighting, folder, "MacroHull", 128, true, true, reports);
            report.parentCaps = parents.Count;

            List<P> meso = new List<P>();
            AddGrowth(formation, parents, reader, meso, false);
            report.mesoDomes = meso.Count;
            skin.AddRange(meso);
            field = CloudOrganicFieldTools.Bake(formation, skin, folder, "SurfaceField", 384, false, true, reports);
            reader = new CloudSurfaceClusterTools.FieldReader(field, volume.surface.foundation.radii);
            List<P> hosts = new List<P>(parents);
            hosts.AddRange(meso);
            List<P> wrinkles = new List<P>();
            AddGrowth(formation, hosts, reader, wrinkles, true);
            report.shallowWrinkles = wrinkles.Count;
            skin.AddRange(wrinkles);
            volume.surface.volume = CloudOrganicFieldTools.Bake(formation, skin, folder, "SurfaceField", 384, false, true, reports);
            reader = new CloudSurfaceClusterTools.FieldReader(volume.surface.volume, volume.surface.foundation.radii);
            for (int index = 0; index < candidates.Count; index += stride)
            {
                report.coverageSamples++;
                if (reader.Sample(candidates[index].position) <= 0)
                {
                    report.coveredSamples++;
                }
            }
            report.coveredFraction = report.coveredSamples / (float)Mathf.Max(1, report.coverageSamples);
            report.totalPrimitives = skin.Count;
            Directory.CreateDirectory(reports);
            File.WriteAllText(reports + "/Morphology.json", JsonUtility.ToJson(report, true));
            if (report.coveredFraction < 0.97f)
            {
                throw new InvalidOperationException("Insufficient sampled organic coverage.");
            }
            volume.bakeRevision++;
            EditorUtility.SetDirty(volume);
            EditorUtility.SetDirty(volume.surface);
            EditorUtility.SetDirty(formation);
            AssetDatabase.SaveAssets();
            return report;
        }

        /// <summary>모든 원시 도형의 실제 GPU 표면에서 후보를 구하고 시간과 무관한 순서로 섞습니다.</summary>
        private static List<Sample> SurfaceSamples(CloudOrganicFormationProfile formation, CloudSurfaceClusterTools.FieldReader field)
        {
            Vector2 radius = formation.volume.surface.foundation.radii;
            List<Sample> samples = new List<Sample>();
            const int size = 64;
            for (int z = 0; z < size; z++)
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        Vector3 point = new Vector3(((x + 0.5f) / size * 2.7f - 1.35f) * radius.x,
                            ((y + 0.5f) / size * 2.5f - 1.15f) * radius.y, ((z + 0.5f) / size * 2.7f - 1.35f) * radius.x);
                        if (Mathf.Abs(field.Sample(point)) > 200)
                        {
                            continue;
                        }
                        for (int step = 0; step < 7; step++)
                        {
                            point -= field.Normal(point) * Mathf.Clamp(field.Sample(point), -120, 120);
                        }
                        if (Mathf.Abs(field.Sample(point)) > 16 || point.y < Bottom(formation, point) + 280)
                        {
                            continue;
                        }
                        Sample sample = new Sample();
                        sample.position = point;
                        sample.normal = field.Normal(point);
                        sample.key = (uint)(formation.volume.seed + x + size * (y + size * z));
                        samples.Add(sample);
                    }
                }
            }
            for (int index = samples.Count - 1; index > 0; index--)
            {
                int other = Mathf.FloorToInt(Random((uint)(formation.volume.seed + index), 91) * (index + 1));
                Sample temporary = samples[index];
                samples[index] = samples[other];
                samples[other] = temporary;
            }
            return samples;
        }

        /// <summary>프리미티브 종류나 삼각형 분할에 의존하지 않는 성긴 표면 분포를 만듭니다.</summary>
        private static List<Sample> SelectCaps(CloudOrganicFormationProfile formation, List<Sample> candidates)
        {
            List<Sample> result = new List<Sample>();
            List<Vector3> positions = new List<Vector3>();
            foreach (Sample sample in candidates)
            {
                float spacing = formation.capSpacing * Mathf.Lerp(0.85f, 1.15f, Random(sample.key, 10));
                if (Nearby(positions, sample.position, spacing))
                {
                    continue;
                }
                positions.Add(sample.position);
                result.Add(sample);
                if (result.Count >= 256)
                {
                    break;
                }
            }
            return result;
        }

        /// <summary>얇은 원반과 작은 끝단에 지나치게 큰 캡이 붙지 않도록 실제 내부 두께로 반경을 제한합니다.</summary>
        private static P MakeParent(CloudOrganicFormationProfile formation, CloudSurfaceClusterTools.FieldReader guide, Sample sample)
        {
            float thickness = 1800;
            for (int step = 1; step <= 12; step++)
            {
                if (guide.Sample(sample.position - sample.normal * (step * 150)) > 0)
                {
                    thickness = step * 150;
                    break;
                }
            }
            float radius = Mathf.Lerp(formation.volume.secondaryRadius.x, formation.volume.secondaryRadius.y, Random(sample.key, 0));
            radius = Mathf.Min(radius, Mathf.Max(180, thickness * 0.50f));
            Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, sample.normal)
                * Quaternion.AngleAxis(Random(sample.key, 1) * 360, Vector3.forward);
            Vector3 radii = new Vector3(radius * Mathf.Lerp(0.95f, 1.2f, Random(sample.key, 2)),
                radius * Mathf.Lerp(0.95f, 1.15f, Random(sample.key, 3)), radius * Mathf.Lerp(1.3f, 1.55f, Random(sample.key, 4)));
            Vector3 center = sample.position - sample.normal * radius * Mathf.Lerp(0.35f, 0.75f, Random(sample.key, 5));
            return CloudOrganicPrimitiveMath.Cap(center, rotation, radii, 1, Random(sample.key, 6));
        }

        /// <summary>이웃에 묻힌 후보는 버리고, 노출된 부모 표면에 중간 돔 또는 24~46m 높이 잔주름을 붙입니다.</summary>
        private static void AddGrowth(CloudOrganicFormationProfile formation, List<P> hosts,
            CloudSurfaceClusterTools.FieldReader field, List<P> output, bool shallow)
        {
            for (int host = 0; host < hosts.Count; host++)
            {
                P parent = hosts[host];
                float parentSize = Mathf.Min(parent.right.w, Mathf.Min(parent.up.w, parent.forward.w));
                if (parentSize < 260)
                {
                    continue;
                }
                int count = formation.mesoPerCap;
                if (shallow)
                {
                    count = formation.wrinklesPerCap;
                    if (parent.metadata.z > 1.5f)
                    {
                        count = Mathf.Max(1, count / 2);
                    }
                }
                for (int site = 0; site < count; site++)
                {
                    uint key = (uint)(formation.volume.seed + host * 7919 + site * 3571);
                    float angle = site * 2.399963f + Random(key, 1) * 1.4f;
                    float z = Mathf.Lerp(0.2f, 0.90f, Random(key, 2));
                    float radial = Mathf.Sqrt(1 - z * z);
                    Vector3 q = new Vector3(Mathf.Cos(angle) * radial, Mathf.Sin(angle) * radial, z);
                    Vector3 point = CloudOrganicPrimitiveMath.Xyz(parent.center)
                        + CloudOrganicPrimitiveMath.Xyz(parent.right) * parent.right.w * q.x
                        + CloudOrganicPrimitiveMath.Xyz(parent.up) * parent.up.w * q.y
                        + CloudOrganicPrimitiveMath.Xyz(parent.forward) * parent.forward.w * q.z;
                    if (point.y < Bottom(formation, point) + 350 || field.Sample(point) < -90)
                    {
                        continue;
                    }
                    Vector3 normal = (CloudOrganicPrimitiveMath.Xyz(parent.right) * (q.x / parent.right.w)
                        + CloudOrganicPrimitiveMath.Xyz(parent.up) * (q.y / parent.up.w)
                        + CloudOrganicPrimitiveMath.Xyz(parent.forward) * (q.z / parent.forward.w)).normalized;
                    Vector3 boundary;
                    if (!FindBoundary(field, point, normal, out boundary))
                    {
                        continue;
                    }
                    normal = field.Normal(boundary);
                    float radius = Mathf.Lerp(formation.mesoRadius.x, formation.mesoRadius.y, Random(key, 3));
                    float depth = radius * 0.64f;
                    Vector3 radii = new Vector3(radius * 1.15f, radius * 0.98f, radius * 1.10f);
                    int layer = 2;
                    if (shallow)
                    {
                        radius = Mathf.Lerp(formation.wrinkleRadius.x, formation.wrinkleRadius.y, Random(key, 3));
                        float height = Mathf.Lerp(formation.wrinkleHeight.x, formation.wrinkleHeight.y, Random(key, 4));
                        depth = radius - height;
                        radii = new Vector3(radius * 1.15f, radius, radius);
                        layer = 3;
                    }
                    Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, normal)
                        * Quaternion.AngleAxis(Random(key, 5) * 360, Vector3.forward);
                    output.Add(CloudOrganicPrimitiveMath.Cap(boundary - normal * depth, rotation, radii, layer, Random(key, 6)));
                }
            }
        }

        /// <summary>보정을 200m 구간으로 제한해 숨은 후보를 다른 면까지 밀어내지 않습니다.</summary>
        private static bool FindBoundary(CloudSurfaceClusterTools.FieldReader field, Vector3 point, Vector3 normal, out Vector3 result)
        {
            Vector3 low = point - normal * 200;
            Vector3 high = point + normal * 200;
            result = point;
            if (field.Sample(low) >= 0 || field.Sample(high) <= 0)
            {
                return false;
            }
            for (int step = 0; step < 12; step++)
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
            result = (low + high) * 0.5f;
            return true;
        }

        /// <summary>큰 캡 중 공간적으로 떨어진 16개만 조명용 부모 계층에 포함합니다.</summary>
        private static void SelectLightingParents(List<P> parents, List<P> lighting)
        {
            List<P> remaining = new List<P>(parents);
            List<Vector3> chosen = new List<Vector3>();
            for (int slot = 0; slot < 16; slot++)
            {
                int best = -1;
                float largest = 0;
                for (int index = 0; index < remaining.Count; index++)
                {
                    P candidate = remaining[index];
                    float size = Mathf.Min(candidate.right.w, Mathf.Min(candidate.up.w, candidate.forward.w));
                    if (size > largest && !Nearby(chosen, CloudOrganicPrimitiveMath.Xyz(candidate.center), 800))
                    {
                        best = index;
                        largest = size;
                    }
                }
                if (best < 0)
                {
                    break;
                }
                lighting.Add(remaining[best]);
                chosen.Add(CloudOrganicPrimitiveMath.Xyz(remaining[best].center));
                remaining.RemoveAt(best);
            }
        }

        /// <summary>기존 말림 밑면과 같은 높이를 후보 제외에 사용합니다.</summary>
        private static float Bottom(CloudOrganicFormationProfile formation, Vector3 position)
        {
            float t = Mathf.Clamp01((new Vector2(position.x, position.z).magnitude / 1850 - 0.45f) / 0.70f);
            return formation.volume.baseHeight + t * t * (3 - 2 * t) * 450;
        }

        /// <summary>상한 256개의 부모 후보에 대해 가까운 배치를 제외합니다.</summary>
        private static bool Nearby(List<Vector3> points, Vector3 position, float spacing)
        {
            foreach (Vector3 point in points)
            {
                if ((point - position).sqrMagnitude < spacing * spacing)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>기존 결정적 해시를 재사용해 카메라나 프레임과 무관하게 배치합니다.</summary>
        private static float Random(uint key, uint salt)
        {
            return CloudSurfaceClusterTools.Random(key, salt);
        }
    }
}
