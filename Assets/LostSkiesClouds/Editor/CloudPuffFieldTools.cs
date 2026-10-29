using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>작은 구름 덩어리의 두 겹 코팅을 오프라인 3D 필드로 생성합니다.</summary>
    public static class CloudPuffFieldTools
    {
        public const string Folder = "Assets/LostSkiesClouds/Presets/PainterlyStudy/CloudPaint";

        public const int Size = 256;

        /// <summary>독립 형상 프로필을 만들고 Unity GPU에서 모체·큰 코팅·작은 코팅을 순서대로 생성합니다.</summary>
        public static string Bake()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before baking the independent sculpt field.");
            }
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/LostSkiesClouds/Presets/PainterlyStudy", "CloudPaint");
            }
            CloudPuffFormationProfile formation = AssetDatabase.LoadAssetAtPath<CloudPuffFormationProfile>(Folder + "/Formation.asset");
            if (formation == null)
            {
                formation = ScriptableObject.CreateInstance<CloudPuffFormationProfile>();
                AssetDatabase.CreateAsset(formation, Folder + "/Formation.asset");
            }
            CloudSculptedFormationProfile scaffold = AssetDatabase.LoadAssetAtPath<CloudSculptedFormationProfile>(Folder + "/Scaffold.asset");
            if (scaffold == null)
            {
                scaffold = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<CloudSculptedFormationProfile>(
                    "Assets/LostSkiesClouds/Presets/PainterlyStudy/SculptedFormation.asset"));
                AssetDatabase.CreateAsset(scaffold, Folder + "/Scaffold.asset");
            }
            scaffold.horizontalRadius = 3700f;
            scaffold.verticalRadius = 4200f;
            scaffold.shoulderWidth = 1f;
            scaffold.fusion = 0.11f;
            scaffold.mesoAmount = 0.85f;
            scaffold.billowRelief = 0.06f;
            scaffold.tissueRelief = 0f;
            scaffold.orientation = 155f;
            scaffold.baseFlattening = 0.25f;
            formation.scaffold = scaffold;
            formation.coarseSpacing = 280f;
            formation.fineSpacing = 100f;
            formation.puffRadius = 0.68f;
            ComputeShader shader = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/LostSkiesClouds/Runtime/CloudPuffFieldBaker.compute"));
            RenderTexture first = Create("Paint macro");
            RenderTexture second = Create("Paint coarse puffs");
            RenderTexture third = Create("Paint fine puffs");
            try
            {
                using (CommandBuffer commands = new CommandBuffer())
                {
                    scaffold.Apply(commands, shader);
                    CloudHybridGeometry geometry;
                    scaffold.TryGetHybridGeometry(out geometry);
                    geometry.sculpt.x = 3f;
                    commands.SetComputeVectorParam(shader, "_HybridSculpt", geometry.sculpt);
                    commands.SetComputeIntParam(shader, "_PaintSize", Size);
                    Vector4 radius = new Vector4(geometry.shape.x, geometry.bounds.z, geometry.shape.x,
                        Mathf.Min(geometry.shape.x, geometry.bounds.z));
                    commands.SetComputeVectorParam(shader, "_PaintRadius", radius);
                    int macro = shader.FindKernel("BakeMacro");
                    int puffs = shader.FindKernel("BakePuffs");
                    commands.SetComputeTextureParam(shader, macro, "_SculptNoise", CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f));
                    commands.SetComputeTextureParam(shader, macro, "_PaintOutput", first);
                    commands.DispatchCompute(shader, macro, Size / 4, Size / 4, Size / 4);
                    commands.SetComputeVectorParam(shader, "_PaintPuffs", new Vector4(formation.coarseSpacing, formation.puffRadius, 17f, 0.55f));
                    commands.SetComputeTextureParam(shader, puffs, "_PaintInput", first);
                    commands.SetComputeTextureParam(shader, puffs, "_PaintOutput", second);
                    commands.DispatchCompute(shader, puffs, Size / 4, Size / 4, Size / 4);
                    commands.SetComputeVectorParam(shader, "_PaintPuffs", new Vector4(formation.fineSpacing, 0.65f, 41f, 0.55f));
                    commands.SetComputeTextureParam(shader, puffs, "_PaintInput", second);
                    commands.SetComputeTextureParam(shader, puffs, "_PaintOutput", third);
                    commands.DispatchCompute(shader, puffs, Size / 4, Size / 4, Size / 4);
                    Graphics.ExecuteCommandBuffer(commands);
                }
                AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(third, 0, TextureFormat.RHalf);
                request.WaitForCompletion();
                if (request.hasError)
                {
                    throw new InvalidOperationException("3D sculpt field readback failed.");
                }
                ushort[] data = new ushort[Size * Size * Size];
                for (int layer = 0; layer < request.layerCount; layer++)
                {
                    ushort[] slice = request.GetData<ushort>(layer).ToArray();
                    Array.Copy(slice, 0, data, layer * Size * Size, slice.Length);
                }
                Texture3D volume = new Texture3D(Size, Size, Size, TextureFormat.RHalf, false);
                volume.name = "Cloud Paint independent puff field";
                volume.wrapMode = TextureWrapMode.Clamp;
                volume.filterMode = FilterMode.Bilinear;
                volume.SetPixelData(data, 0);
                volume.Apply(false, false);
                string path = Folder + "/PuffField.asset";
                Texture3D previous = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
                if (previous == null)
                {
                    AssetDatabase.CreateAsset(volume, path);
                    formation.volume = volume;
                }
                else
                {
                    EditorUtility.CopySerialized(volume, previous);
                    UnityEngine.Object.DestroyImmediate(volume);
                    formation.volume = previous;
                    EditorUtility.SetDirty(previous);
                }
                EditorUtility.SetDirty(scaffold);
                EditorUtility.SetDirty(formation);
                AssetDatabase.SaveAssets();
                return Folder + "/Formation.asset";
            }
            finally
            {
                first.Release();
                second.Release();
                third.Release();
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
                UnityEngine.Object.DestroyImmediate(third);
                UnityEngine.Object.DestroyImmediate(shader);
            }
        }

        /// <summary>모체를 읽는 텍스처와 출력 UAV의 수명을 분리합니다.</summary>
        private static RenderTexture Create(string name)
        {
            RenderTexture texture = new RenderTexture(Size, Size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            texture.name = name;
            texture.dimension = TextureDimension.Tex3D;
            texture.volumeDepth = Size;
            texture.enableRandomWrite = true;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.Create();
            return texture;
        }
    }
}
