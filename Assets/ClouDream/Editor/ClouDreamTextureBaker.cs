using System.IO;
using ClouDream.Core;
using UnityEditor;
using UnityEngine;

namespace ClouDream.Editor
{
    /// <summary>
    /// Holds asset references to all baked/imported textures in Assets/ClouDream/Textures/.
    /// </summary>
    public struct ClouDreamTextureSet
    {
        public Texture3D DetailVolume3D;
        public Texture2D LowerDeckCutout;
        public Texture2D UpperCirrusStreaks;
        public Texture2D PainterlyBrushTile;
        public Texture2D LightingRampLUT;
    }

    /// <summary>
    /// Deterministic editor baker for ClouDream's 3D cauliflower Worley/Curl volume
    /// and 2D painterly cutout/cirrus/brush/LUT textures.
    /// Preserves custom user-dropped PNGs unless forceRebuild is explicitly requested.
    /// </summary>
    public static class ClouDreamTextureBaker
    {
        public const string TexturesFolder = "Assets/ClouDream/Textures";
        public const string DetailVolume3DPath = TexturesFolder + "/ClouDream_CauliflowerDetail3D.asset";
        public const string LowerDeckCutoutPath = TexturesFolder + "/ClouDream_LowerDeckCutout.png";
        public const string UpperCirrusStreaksPath = TexturesFolder + "/ClouDream_UpperCirrusStreaks.png";
        public const string PainterlyBrushTilePath = TexturesFolder + "/ClouDream_PainterlyBrushTile.png";
        public const string LightingRampLUTPath = TexturesFolder + "/ClouDream_LightingRampLUT.png";

        [MenuItem("ClouDream/Textures/Bake Missing Textures", priority = 100)]
        public static void BakeMissingMenu()
        {
            BakeAllTextures(forceRebuild: false, lightingProfile: null, overwrite2DPngs: false);
        }

        [MenuItem("ClouDream/Textures/Rebake 3D Volume & LUT (Preserve 2D PNGs)", priority = 101)]
        public static void RebakeProceduralPreservingPngsMenu()
        {
            BakeAllTextures(forceRebuild: true, lightingProfile: null, overwrite2DPngs: false);
        }

        [MenuItem("ClouDream/Textures/Force Rebake All Procedural Textures (Overwrite PNGs)", priority = 102)]
        public static void ForceRebakeMenu()
        {
            BakeAllTextures(forceRebuild: true, lightingProfile: null, overwrite2DPngs: true);
        }

        public static ClouDreamTextureSet BakeAllTextures(
            bool forceRebuild = false,
            CloudLightingProfile lightingProfile = null,
            bool overwrite2DPngs = false)
        {
            EnsureFolder(TexturesFolder);

            bool rebuildPngs = forceRebuild && overwrite2DPngs;
            ClouDreamTextureSet result = new ClouDreamTextureSet
            {
                DetailVolume3D = BakeDetailVolume3D(64, forceRebuild),
                LowerDeckCutout = BakeLowerDeckCutout2D(1024, rebuildPngs),
                UpperCirrusStreaks = BakeUpperCirrus2D(1024, rebuildPngs),
                PainterlyBrushTile = BakePainterlyBrushTile2D(512, rebuildPngs),
                LightingRampLUT = BakeLightingRampLUT2D(256, 64, forceRebuild, lightingProfile)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return result;
        }

        public static Texture3D BakeDetailVolume3D(int resolution = 64, bool forceRebuild = false)
        {
            if (!forceRebuild)
            {
                Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(DetailVolume3DPath);
                if (existing != null && existing.width == resolution)
                {
                    return existing;
                }
            }

            resolution = Mathf.Clamp(resolution, 32, 128);
            Texture3D tex3D = new Texture3D(resolution, resolution, resolution, TextureFormat.RGBA32, false)
            {
                name = "ClouDream_CauliflowerDetail3D",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 1
            };

            Color32[] pixels = new Color32[resolution * resolution * resolution];
            float invRes = 1f / resolution;

            int idx = 0;
            for (int z = 0; z < resolution; z++)
            {
                float w = (z + 0.5f) * invRes;
                for (int y = 0; y < resolution; y++)
                {
                    float v = (y + 0.5f) * invRes;
                    for (int x = 0; x < resolution; x++)
                    {
                        float u = (x + 0.5f) * invRes;

                        // R: Macro inverted 3D Worley cauliflower billow (4+8 periods, convex dome + crisp crease)
                        float macroW0 = CloudNoiseMath.TileableWorley3D(u, v, w, 4, 101);
                        float macroW1 = CloudNoiseMath.TileableWorley3D(u, v, w, 8, 211);
                        float macroBillow = Mathf.Clamp01(macroW0 * 0.72f + macroW1 * 0.28f);

                        // G: Medium nested Worley cauliflower cluster field ("puffs on puffs", 8+14 periods)
                        float medW0 = CloudNoiseMath.TileableWorley3D(u, v, w, 8, 409);
                        float medW1 = CloudNoiseMath.TileableWorley3D(u, v, w, 14, 523);
                        float medCluster = Mathf.Clamp01(medW0 * 0.64f + medW1 * 0.36f);

                        // B: Soft painterly dry-brush erosion mask (breaks geometric regularity along silhouettes)
                        float billowBreak = CloudNoiseMath.TileableBillowFbm3D(u, v, w, 5, 3, 701);
                        Vector3 curl = CloudNoiseMath.TileableCurl3D(u, v, w, 4, 881);
                        float brushErode = Mathf.Clamp01(billowBreak * 0.70f + (curl.x * 0.5f + 0.5f) * 0.30f);

                        // A: Fine gouache surface micro-puff detail (16+24 periods)
                        float fineW0 = CloudNoiseMath.TileableWorley3D(u, v, w, 16, 991);
                        float fineW1 = CloudNoiseMath.TileableWorley3D(u, v, w, 24, 1103);
                        float fineMicro = Mathf.Clamp01(fineW0 * 0.65f + fineW1 * 0.35f);

                        pixels[idx++] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(macroBillow * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(medCluster * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(brushErode * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(fineMicro * 255f), 0, 255));
                    }
                }
            }

            tex3D.SetPixels32(pixels);
            tex3D.Apply(false, false);

            Texture3D existingAsset = AssetDatabase.LoadAssetAtPath<Texture3D>(DetailVolume3DPath);
            if (existingAsset != null)
            {
                EditorUtility.CopySerialized(tex3D, existingAsset);
                Object.DestroyImmediate(tex3D);
                EditorUtility.SetDirty(existingAsset);
                return existingAsset;
            }

            AssetDatabase.CreateAsset(tex3D, DetailVolume3DPath);
            EditorUtility.SetDirty(tex3D);
            return tex3D;
        }

        public static Texture2D BakeLowerDeckCutout2D(int size = 1024, bool forceRebuild = false)
        {
            if (forceRebuild || !File.Exists(LowerDeckCutoutPath))
            {
                int count = size * size;
                float[] rawShapes = new float[count];
                float[] rawBillows = new float[count];
                float minS = float.MaxValue, maxS = float.MinValue;
                float minB = float.MaxValue, maxB = float.MinValue;
                float inv = 1f / size;

                int idx = 0;
                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) * inv;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) * inv;
                        CloudNoiseMath.SampleLowerDeckRaw2D(u, v, 4242, out float s, out float b);
                        rawShapes[idx] = s;
                        rawBillows[idx] = b;
                        if (s < minS) minS = s;
                        if (s > maxS) maxS = s;
                        if (b < minB) minB = b;
                        if (b > maxB) maxB = b;
                        idx++;
                    }
                }

                float invRangeS = 1f / Mathf.Max(0.001f, maxS - minS);
                float invRangeB = 1f / Mathf.Max(0.001f, maxB - minB);

                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                Color32[] pixels = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    float normS = Mathf.Clamp01((rawShapes[i] - minS) * invRangeS);
                    float normB = Mathf.Clamp01((rawBillows[i] - minB) * invRangeB);
                    float islandMask = Mathf.SmoothStep(0.14f, 0.86f, normS);
                    float ridge = Mathf.SmoothStep(0.20f, 0.88f, normB);

                    byte r = (byte)Mathf.RoundToInt(islandMask * 255f);
                    byte g = (byte)Mathf.RoundToInt(ridge * 255f);
                    pixels[i] = new Color32(r, g, r, 255);
                }

                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                File.WriteAllBytes(LowerDeckCutoutPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(LowerDeckCutoutPath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureTexture2DImporter(LowerDeckCutoutPath, isSRGB: false, wrapRepeat: true, maxSize: 2048, alphaIsTransparency: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(LowerDeckCutoutPath);
        }

        public static Texture2D BakeUpperCirrus2D(int size = 1024, bool forceRebuild = false)
        {
            if (forceRebuild || !File.Exists(UpperCirrusStreaksPath))
            {
                int count = size * size;
                float[] rawRibbons = new float[count];
                float[] rawStreaks = new float[count];
                float minR = float.MaxValue, maxR = float.MinValue;
                float minSt = float.MaxValue, maxSt = float.MinValue;
                float inv = 1f / size;

                int idx = 0;
                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) * inv;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) * inv;
                        CloudNoiseMath.SampleUpperCirrusRaw2D(u, v, 7331, out float rVal, out float stVal);
                        rawRibbons[idx] = rVal;
                        rawStreaks[idx] = stVal;
                        if (rVal < minR) minR = rVal;
                        if (rVal > maxR) maxR = rVal;
                        if (stVal < minSt) minSt = stVal;
                        if (stVal > maxSt) maxSt = stVal;
                        idx++;
                    }
                }

                float invRangeR = 1f / Mathf.Max(0.001f, maxR - minR);
                float invRangeSt = 1f / Mathf.Max(0.001f, maxSt - minSt);

                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                Color32[] pixels = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    float normR = Mathf.Clamp01((rawRibbons[i] - minR) * invRangeR);
                    float normSt = Mathf.Clamp01((rawStreaks[i] - minSt) * invRangeSt);
                    float ribbonMask = Mathf.SmoothStep(0.18f, 0.84f, normR);
                    float coreMask = Mathf.SmoothStep(0.24f, 0.88f, normSt);

                    byte r = (byte)Mathf.RoundToInt(ribbonMask * 255f);
                    byte g = (byte)Mathf.RoundToInt(coreMask * 255f);
                    pixels[i] = new Color32(r, g, r, 255);
                }

                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                File.WriteAllBytes(UpperCirrusStreaksPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(UpperCirrusStreaksPath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureTexture2DImporter(UpperCirrusStreaksPath, isSRGB: false, wrapRepeat: true, maxSize: 2048, alphaIsTransparency: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(UpperCirrusStreaksPath);
        }

        public static Texture2D BakePainterlyBrushTile2D(int size = 512, bool forceRebuild = false)
        {
            if (forceRebuild || !File.Exists(PainterlyBrushTilePath))
            {
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                Color32[] pixels = new Color32[size * size];
                float inv = 1f / size;

                int idx = 0;
                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) * inv;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) * inv;
                        float coarse = CloudNoiseMath.SamplePainterlyBrush2D(u, v, 1515);
                        float fine = CloudNoiseMath.SamplePainterlyBrush2D(u * 2f, v * 2f, 2626);
                        float fbm = CloudNoiseMath.TileableFbm2D(u, v, 8, 3, 3737);
                        pixels[idx++] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(coarse * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(fine * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(fbm * 255f), 0, 255),
                            255);
                    }
                }

                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                File.WriteAllBytes(PainterlyBrushTilePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(PainterlyBrushTilePath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureTexture2DImporter(PainterlyBrushTilePath, isSRGB: false, wrapRepeat: true, maxSize: 2048, alphaIsTransparency: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(PainterlyBrushTilePath);
        }

        public static Texture2D BakeLightingRampLUT2D(int width = 256, int height = 64, bool forceRebuild = false, CloudLightingProfile profile = null)
        {
            if (forceRebuild || !File.Exists(LightingRampLUTPath))
            {
                Color crest = profile != null ? Clamp01Color(profile.sunlitCrestColor) : new Color(0.974f, 0.880f, 0.768f, 1f).gamma;
                Color term = profile != null ? Clamp01Color(profile.terminatorBounceColor) : new Color(0.960f, 0.831f, 0.738f, 1f).gamma;
                Color shadow = profile != null ? Clamp01Color(profile.shadowBodyColor) : new Color(0.366f, 0.655f, 0.720f, 1f).gamma;
                Color crevice = profile != null ? Clamp01Color(profile.creviceAoColor) : new Color(0.223f, 0.562f, 0.659f, 1f).gamma;

                Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
                Color32[] pixels = new Color32[width * height];

                int idx = 0;
                for (int y = 0; y < height; y++)
                {
                    float ao = (y + 0.5f) / height;
                    for (int x = 0; x < width; x++)
                    {
                        float u = (x + 0.5f) / width;

                        float shadowToLit = Mathf.SmoothStep(0.32f, 0.72f, u);
                        float termBell = Mathf.Exp(-Mathf.Pow((u - 0.52f) / 0.16f, 2f));

                        Color shadowZone = Color.Lerp(crevice, shadow, Mathf.SmoothStep(0.05f, 0.90f, ao));
                        Color baseColor = Color.Lerp(shadowZone, crest, shadowToLit);
                        baseColor = Color.Lerp(baseColor, term, termBell * 0.58f);
                        baseColor.a = 1f;

                        pixels[idx++] = baseColor;
                    }
                }

                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                File.WriteAllBytes(LightingRampLUTPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(LightingRampLUTPath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureTexture2DImporter(LightingRampLUTPath, isSRGB: true, wrapRepeat: false, maxSize: 512, alphaIsTransparency: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(LightingRampLUTPath);
        }

        public static void ConfigureTexture2DImporter(string assetPath, bool isSRGB, bool wrapRepeat, int maxSize, bool alphaIsTransparency)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            bool dirty = false;
            if (importer.sRGBTexture != isSRGB)
            {
                importer.sRGBTexture = isSRGB;
                dirty = true;
            }
            TextureWrapMode targetWrap = wrapRepeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (importer.wrapMode != targetWrap)
            {
                importer.wrapMode = targetWrap;
                dirty = true;
            }
            if (importer.maxTextureSize != maxSize)
            {
                importer.maxTextureSize = maxSize;
                dirty = true;
            }
            if (importer.alphaIsTransparency != alphaIsTransparency)
            {
                importer.alphaIsTransparency = alphaIsTransparency;
                dirty = true;
            }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed && assetPath == LightingRampLUTPath)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                dirty = true;
            }
            if (importer.mipmapEnabled != (assetPath != LightingRampLUTPath))
            {
                importer.mipmapEnabled = (assetPath != LightingRampLUTPath);
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        private static Color Clamp01Color(Color c)
        {
            return new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
        }

        private static void EnsureFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
