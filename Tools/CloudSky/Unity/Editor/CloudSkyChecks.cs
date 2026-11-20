using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    public static class CloudSkyChecks
    {
        [Serializable]
        public class TextureRecord
        {
            public string Asset;
            public string Texture;
            public string Dimensions;
            public string Format;
            public bool Readable;
            public long TexelBytes;
            public long ReportedRuntimeBytes;
        }

        [Serializable]
        public class SourceBudget
        {
            public string Label;
            public long TexelBytes;
            public long ReportedRuntimeBytes;
            public int ReadableTextures;
            public List<TextureRecord> Textures = new List<TextureRecord>();
        }

        [Serializable]
        public class SourceBudgets
        {
            public string Note = "TexelBytes is uncompressed texture storage, not the process working set.Profiler reported bytes can include CPU copies and driver padding; editor may also retain baseline assets loaded for comparisons.";
            public List<SourceBudget> Sets = new List<SourceBudget>();
        }

        [Serializable]
        public class SeedRecord
        {
            public int Seed;
            public int Nodes;
            public int Upper;
            public int High;
            public int OutsideVerticalBounds;
            public float MinWidth;
            public float MaxWidth;
        }

        [Serializable]
        public class GenerationResult
        {
            public bool IdenticalRepeat;
            public int InteriorOverlapNodes;
            public int ChangedOverlapNodes;
            public List<SeedRecord> Seeds = new List<SeedRecord>();
        }

        /// <summary>Measure all source representations without equating asset texel budgets with the editor process's resident RAM.</summary>
        public static void Memory(string folder)
        {
            SourceBudgets result = new SourceBudgets();
            foreach (string label in new string[] { "Full", "Half", "Compact", "Quarter" })
            {
                SourceBudget set = new SourceBudget();
                set.Label = label;
                foreach (CloudTransferAsset asset in CloudSkyEvidence.Sources(label))
                {
                    foreach (Texture3D texture in new Texture3D[] { asset.FineDensity, asset.ProxyDensity, asset.BaseNormal,
                        asset.PaintNormal, asset.BaseVisibility, asset.PaintVisibility })
                    {
                        int bytes = 8;
                        if (texture.format == TextureFormat.RHalf) { bytes = 2; }
                        if (texture.format == TextureFormat.RGBA32) { bytes = 4; }
                        TextureRecord record = new TextureRecord();
                        record.Asset = asset.Identifier;
                        record.Texture = texture.name;
                        record.Dimensions = texture.width + "x" + texture.height + "x" + texture.depth;
                        record.Format = texture.graphicsFormat.ToString();
                        record.Readable = texture.isReadable;
                        record.TexelBytes = (long)texture.width * texture.height * texture.depth * bytes;
                        record.ReportedRuntimeBytes = Profiler.GetRuntimeMemorySizeLong(texture);
                        set.TexelBytes += record.TexelBytes;
                        set.ReportedRuntimeBytes += record.ReportedRuntimeBytes;
                        if (record.Readable) { set.ReadableTextures++; }
                        set.Textures.Add(record);
                    }
                }
                result.Sets.Add(set);
            }
            Directory.CreateDirectory(folder + "/02_Validation");
            File.WriteAllText(folder + "/02_Validation/source_memory.json", JsonUtility.ToJson(result, true));
        }

        /// <summary>Serialize only numeric node recipes so Unity instance IDs cannot affect deterministic comparisons.</summary>
        private static string Recipe(CloudWorldNode node)
        {
            return JsonUtility.ToJson(node);
        }

        /// <summary>Evaluate repeated and overlapping regions plus three seeds, preserving the saved sky profile and environment.</summary>
        public static string Generation(string folder)
        {
            CloudProceduralRenderer field = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            CloudSkyFormationProfile profile = UnityEngine.Object.Instantiate(field.Profile) as CloudSkyFormationProfile;
            CloudFormationData a = profile.GenerateRegion(field.Sources, field.Environment, Vector3.zero);
            CloudFormationData repeat = profile.GenerateRegion(field.Sources, field.Environment, Vector3.zero);
            CloudFormationData shifted = profile.GenerateRegion(field.Sources, field.Environment, Vector3.right * profile.StreamingQuantum);
            GenerationResult result = new GenerationResult();
            result.IdenticalRepeat = a.Nodes.Length == repeat.Nodes.Length;
            for (int index = 0; index < Mathf.Min(a.Nodes.Length, repeat.Nodes.Length); index++)
            {
                result.IdenticalRepeat &= Recipe(a.Nodes[index]) == Recipe(repeat.Nodes[index]);
            }
            HashSet<string> recipes = new HashSet<string>();
            foreach (CloudWorldNode node in shifted.Nodes) { recipes.Add(Recipe(node)); }
            foreach (CloudWorldNode node in a.Nodes)
            {
                if (Mathf.Abs(node.OriginScale.x) < 20000 && Mathf.Abs(node.OriginScale.z) < 20000)
                {
                    result.InteriorOverlapNodes++;
                    if (!recipes.Contains(Recipe(node))) { result.ChangedOverlapNodes++; }
                }
            }
            UnityEngine.Object.DestroyImmediate(a.Map);
            UnityEngine.Object.DestroyImmediate(repeat.Map);
            UnityEngine.Object.DestroyImmediate(shifted.Map);
            foreach (int seed in new int[] { 1184, 1185, 1186 })
            {
                profile.Seed = seed;
                CloudFormationData data = profile.GenerateRegion(field.Sources, field.Environment, Vector3.zero);
                SeedRecord record = new SeedRecord();
                record.Seed = seed;
                record.Nodes = data.Nodes.Length;
                record.Upper = data.UpperCount;
                record.MinWidth = data.MinimumWidth;
                record.MaxWidth = data.MaximumWidth;
                for (int index = 0; index < data.Nodes.Length; index++)
                {
                    if (data.Nodes[index].KindSeedDensityLayer.w == 2) { record.High++; }
                    if (data.NodeBounds[index].min.y < data.Bounds.min.y || data.NodeBounds[index].max.y > data.Bounds.max.y)
                    {
                        record.OutsideVerticalBounds++;
                    }
                }
                result.Seeds.Add(record);
                UnityEngine.Object.DestroyImmediate(data.Map);
            }
            UnityEngine.Object.DestroyImmediate(profile);
            string json = JsonUtility.ToJson(result, true);
            File.WriteAllText(folder + "/02_Validation/generation_continuity.json", json);
            return json;
        }
    }
}
