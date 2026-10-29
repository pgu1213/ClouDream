using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>기존 연구 씬·프리셋을 보존하고 실제 메시 기반 구름을 독립 씬에 연결합니다.</summary>
    public static class CloudMeshGuidedStudyTools
    {
        public const string Folder = "Assets/LostSkiesClouds/Presets/MeshGuidedStudy";

        public const string ScenePath = "Assets/LostSkiesClouds/Scenes/CloudMeshGuidedStudy.unity";

        public static string Status { get; private set; } = "Idle";

        public static bool Running { get; private set; }

        [Serializable]
        public sealed class BakeReport
        {
            public string input;
            public int triangles;
            public int bvhNodes;
            public int resolution;
            public bool finite = true;
            public bool domainClear = true;
            public int guideVoxels;
            public int cloudVoxels;
            public int exteriorVoxels;
            public float exteriorFraction;
            public float voxelSize;
        }

        /// <summary>Unity MCP 또는 메뉴에서 독립 씬을 구축하고 완료 상태를 반환합니다.</summary>
        [MenuItem("ClouDream/Lost Skies/Mesh Guided/Create Independent Study")]
        public static string BeginBuild()
        {
            if (EditorApplication.isPlaying || Running)
            {
                throw new InvalidOperationException("Stop Play before building the independent scene.");
            }
            Running = true;
            Status = "Preparing mesh-guided scene";
            BuildAndReport();
            return Status;
        }

        /// <summary>실패도 상태와 콘솔에 남겨 비동기 작업이 완료된 것으로 오인하지 않게 합니다.</summary>
        private static void BuildAndReport()
        {
            try
            {
                BuildScene();
                Status = "Completed " + ScenePath;
            }
            catch (Exception exception)
            {
                Status = "Failed " + exception.Message;
                Debug.LogException(exception);
            }
            finally
            {
                Running = false;
            }
        }

        /// <summary>새 씬과 전용 설정을 복제한 뒤 메시·필드·비교 조작을 연결합니다.</summary>
        private static void BuildScene()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/LostSkiesClouds/Presets", "MeshGuidedStudy");
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(CloudPainterlyStudyTools.ScenePath, ScenePath))
                {
                    throw new InvalidOperationException("Could not copy the independent scene.");
                }
            }
            var scene = EditorSceneManager.OpenScene(ScenePath);
            CloudPainterlyStudy study = UnityEngine.Object.FindAnyObjectByType<CloudPainterlyStudy>();
            study.routing.Connect();
            LostSkiesCloudPass source = study.routing.Reference;
            source.skyProfile = Copy(source.skyProfile, "Sky.asset");
            source.oceanProfile = Copy(source.oceanProfile, "Ocean.asset");
            source.styleProfile = Copy(source.styleProfile, "Shape.asset");
            CloudHybridQualityProfile quality = Copy(study.routing.Hybrid.quality, "Quality.asset");
            study.routing.Hybrid.quality = quality;
            int environmentIndex = 0;
            foreach (Volume environment in UnityEngine.Object.FindObjectsByType<Volume>())
            {
                if (environment.sharedProfile != null)
                {
                    environment.sharedProfile = Copy(environment.sharedProfile, "Environment-" + environmentIndex + ".asset");
                    environmentIndex++;
                }
            }

            CloudPainterlyStyleProfile palette = Copy(study.paintedStyle, "Palette.asset");
            palette.boundaryWidth = 44f;
            palette.boundaryErosion = 28f;
            palette.boundaryExtinction = 0.017f;
            palette.boundaryNoiseScale = 850f;
            palette.boundaryNormalBlend = 0.18f;
            palette.boundarySamples = 256;
            palette.reliefScale = 85f;
            palette.shadowFormScale = 300f;
            palette.cavityStrength = 0.25f;
            palette.dayShadow = new Color(0.40f, 0.56f, 0.64f);
            palette.dayMid = new Color(0.65f, 0.76f, 0.79f);
            palette.dayPenumbra = new Color(0.81f, 0.85f, 0.85f);
            palette.dayLight = new Color(1.16f, 1.12f, 1.04f);
            palette.lightGain = 1.2f;

            CloudMeshGuidedFormationProfile formation = LoadOrCreate<CloudMeshGuidedFormationProfile>("Formation.asset");
            formation.placement = source.skyProfile;
            formation.guideMesh = LoadMesh(2, "ControlMesh.asset", formation.radii);
            Bake(formation, "Cloud", 256);
            CloudMeshGuidedFormationProfile guide = Copy(formation, "GuideFormation.asset");
            guide.volume = AssetDatabase.LoadAssetAtPath<Texture3D>(Folder + "/Cloud-Guide.asset");

            study.formation = guide;
            study.paintedFormation = formation;
            study.style = palette;
            study.paintedStyle = palette;
            study.painted = true;
            study.sculpted = true;
            study.volumeStudy = false;
            study.painterly = true;
            study.showControls = false;
            study.orbit = false;
            study.azimuth = 155f;
            study.elevation = -3f;
            study.distance = 14500f;
            study.lookOffset = new Vector3(0f, 250f, 0f);
            study.studySunAzimuth = 105f;
            study.studySunElevation = 32f;
            study.referenceSky = true;
            study.referenceSkyTop = new Color(0.40f, 0.55f, 0.70f);
            study.referenceSkyHorizon = new Color(0.72f, 0.84f, 0.91f);
            study.referenceSkyLower = new Color(0.32f, 0.46f, 0.54f);
            source.environmentSource = study;
            source.windSpeed = 0f;
            quality.formationOverride = formation;
            quality.painterlyStyle = palette;
            quality.singleCloudStudy = true;
            quality.screenSpaceLod = false;
            quality.studyGrid = CloudHybridQualityProfile.StudyMeshGrid.Grid192;
            quality.normalDetailWeight = 0f;
            study.routing.Hybrid.surfaceShader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/LostSkiesClouds/Runtime/CloudMeshGuidedSurface.shader");

            CloudMeshGuidedStudyControls controls = study.GetComponent<CloudMeshGuidedStudyControls>();
            if (controls == null)
            {
                controls = study.gameObject.AddComponent<CloudMeshGuidedStudyControls>();
            }
            controls.study = study;
            controls.rawGuide = CreateGuideObject(formation.guideMesh, study.center);
            controls.cloud = formation;
            controls.guide = guide;
            controls.orbitCamera = true;
            controls.ApplyView();
            study.ApplyPose();
            EditorUtility.SetDirty(palette);
            EditorUtility.SetDirty(quality);
            EditorUtility.SetDirty(source.skyProfile);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = study.gameObject;
        }

        /// <summary>구 하나와 연결된 두 덩어리도 같은 삼각형 변환 파이프라인으로 베이크합니다.</summary>
        public static string BakeSimpleExamples()
        {
            CloudMeshGuidedFormationProfile main = AssetDatabase.LoadAssetAtPath<CloudMeshGuidedFormationProfile>(Folder + "/Formation.asset");
            for (int example = 0; example < 2; example++)
            {
                string label = "Example-" + example;
                CloudMeshGuidedFormationProfile formation = LoadOrCreate<CloudMeshGuidedFormationProfile>(label + ".asset");
                formation.placement = main.placement;
                formation.guideMesh = LoadMesh(example, label + "-Mesh.asset", formation.radii);
                Bake(formation, label, 128);
            }
            AssetDatabase.SaveAssets();
            return "Sphere and connected-pair fields baked from their closed meshes.";
        }

        /// <summary>실제 메시에서 거리장을 만들고 읽기/쓰기 텍스처를 분리해 세 단계의 외부 성장을 베이크합니다.</summary>
        public static BakeReport Bake(CloudMeshGuidedFormationProfile formation, string label, int size)
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before baking a mesh-guided field.");
            }
            Status = "Baking " + label;
            CloudMeshGuideGeometry.Triangle[] triangles;
            CloudMeshGuideGeometry.Node[] nodes;
            CloudMeshGuideGeometry.BuildBvh(formation.guideMesh, out triangles, out nodes);
            ComputeShader shader = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/LostSkiesClouds/Runtime/CloudMeshGuidedBaker.compute"));
            RenderTexture[] fields = new RenderTexture[4];
            ComputeBuffer nodeBuffer = new ComputeBuffer(nodes.Length, 48);
            ComputeBuffer triangleBuffer = new ComputeBuffer(triangles.Length, 36);
            try
            {
                nodeBuffer.SetData(nodes);
                triangleBuffer.SetData(triangles);
                for (int level = 0; level < fields.Length; level++)
                {
                    fields[level] = CreateField(size);
                }
                shader.SetInt("_GuideSize", size);
                shader.SetInt("_GuideNodeCount", nodes.Length);
                shader.SetVector("_GuideRadius", new Vector4(formation.radii.x, formation.radii.y, formation.radii.x,
                    Mathf.Min(formation.radii.x, formation.radii.y)));
                int meshKernel = shader.FindKernel("MeshDistance");
                shader.SetBuffer(meshKernel, "_GuideNodes", nodeBuffer);
                shader.SetBuffer(meshKernel, "_GuideTriangles", triangleBuffer);
                shader.SetTexture(meshKernel, "_GuideOutput", fields[0]);
                DispatchSlices(shader, meshKernel, size);

                int growthKernel = shader.FindKernel("GrowBillows");
                float[] spacing = { formation.largeSpacing, formation.mediumSpacing, formation.smallSpacing };
                for (int level = 0; level < 3; level++)
                {
                    float retreat = 0f;
                    if (level == 0)
                    {
                        retreat = 0.16f;
                    }
                    shader.SetVector("_GuideGrowth", new Vector4(spacing[level], formation.levelRadius[level], formation.exteriorGrowth, retreat));
                    shader.SetVector("_GuideVariation", new Vector4(formation.seed + level * 13f, formation.levelCoverage[level], formation.fusion, -3600f));
                    shader.SetTexture(growthKernel, "_GuideInput", fields[level]);
                    shader.SetTexture(growthKernel, "_GuideOutput", fields[level + 1]);
                    DispatchSlices(shader, growthKernel, size);
                }

                ushort[] guideData = ReadHalf(fields[0], size);
                ushort[] cloudData = ReadHalf(fields[3], size);
                BakeReport report = Inspect(guideData, cloudData, size, formation);
                report.input = AssetDatabase.GetAssetPath(formation.guideMesh);
                report.triangles = triangles.Length;
                report.bvhNodes = nodes.Length;
                if (!report.finite || !report.domainClear || report.exteriorFraction < 0.10f)
                {
                    throw new InvalidOperationException("Invalid mesh-guided bake: " + JsonUtility.ToJson(report));
                }
                WriteVolume(label + "-Guide.asset", guideData, size);
                formation.volume = WriteVolume(label + "-Cloud.asset", cloudData, size);
                EditorUtility.SetDirty(formation);
                Directory.CreateDirectory("Docs/Validation/MeshGuidedStudy");
                File.WriteAllText("Docs/Validation/MeshGuidedStudy/" + label + "-Bake.json", JsonUtility.ToJson(report, true));
                return report;
            }
            finally
            {
                nodeBuffer.Dispose();
                triangleBuffer.Dispose();
                foreach (RenderTexture field in fields)
                {
                    if (field != null)
                    {
                        field.Release();
                        UnityEngine.Object.DestroyImmediate(field);
                    }
                }
                UnityEngine.Object.DestroyImmediate(shader);
            }
        }

        /// <summary>현재 연구 씬의 입력 메시를 다시 읽어 사용자 편집과 프리셋 조정을 베이크합니다.</summary>
        [MenuItem("ClouDream/Lost Skies/Mesh Guided/Rebake Active Guide")]
        public static string RebakeActiveGuide()
        {
            CloudMeshGuidedStudyControls controls = UnityEngine.Object.FindAnyObjectByType<CloudMeshGuidedStudyControls>();
            if (controls == null || EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Open the mesh-guided scene and stop Play before rebaking.");
            }
            CloudMeshGuidedFormationProfile cloud = controls.cloud as CloudMeshGuidedFormationProfile;
            CloudMeshGuidedFormationProfile guide = controls.guide as CloudMeshGuidedFormationProfile;
            if (cloud == null || guide == null)
            {
                throw new InvalidOperationException("Use the dedicated surface refinement bake menu for this formation type.");
            }
            Bake(cloud, "Cloud", 256);
            guide.guideMesh = cloud.guideMesh;
            guide.volume = AssetDatabase.LoadAssetAtPath<Texture3D>(Folder + "/Cloud-Guide.asset");
            controls.rawGuide.GetComponent<MeshFilter>().sharedMesh = cloud.guideMesh;
            CreateGuideWire(controls.rawGuide, cloud.guideMesh);
            EditorUtility.SetDirty(guide);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(controls.gameObject.scene);
            EditorSceneManager.SaveScene(controls.gameObject.scene);
            return "Rebaked actual guide mesh and all three growth levels.";
        }

        /// <summary>디스패치를 8개 슬라이스로 제한해 GPU의 긴 연속 점유를 피합니다.</summary>
        private static void DispatchSlices(ComputeShader shader, int kernel, int size)
        {
            for (int z = 0; z < size; z += 8)
            {
                shader.SetInt("_GuideSlice", z);
                shader.Dispatch(kernel, size / 4, size / 4, 2);
            }
        }

        /// <summary>부호가 있는 거리장을 RFloat UAV에 저장합니다.</summary>
        private static RenderTexture CreateField(int size)
        {
            RenderTexture texture = new RenderTexture(size, size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            texture.dimension = TextureDimension.Tex3D;
            texture.volumeDepth = size;
            texture.enableRandomWrite = true;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.Create();
            return texture;
        }

        /// <summary>GPU 결과를 정규화된 반정밀도 거리로 읽습니다.</summary>
        private static ushort[] ReadHalf(RenderTexture texture, int size)
        {
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(texture, 0, TextureFormat.RHalf);
            request.WaitForCompletion();
            if (request.hasError)
            {
                throw new InvalidOperationException("Mesh-guided GPU readback failed.");
            }
            ushort[] result = new ushort[size * size * size];
            for (int layer = 0; layer < request.layerCount; layer++)
            {
                ushort[] slice = request.GetData<ushort>(layer).ToArray();
                Array.Copy(slice, 0, result, layer * size * size, slice.Length);
            }
            return result;
        }

        /// <summary>모든 복셀의 유한 값·빈 경계·원본 메시 바깥에 증가한 부피를 함께 검사합니다.</summary>
        private static BakeReport Inspect(ushort[] guide, ushort[] cloud, int size, CloudMeshGuidedFormationProfile formation)
        {
            BakeReport report = new BakeReport();
            report.resolution = size;
            report.voxelSize = formation.radii.x * 2.7f / size;
            for (int i = 0; i < cloud.Length; i++)
            {
                float a = Mathf.HalfToFloat(guide[i]);
                float b = Mathf.HalfToFloat(cloud[i]);
                report.finite &= !float.IsNaN(a) && !float.IsInfinity(a) && !float.IsNaN(b) && !float.IsInfinity(b);
                if (a < 0f)
                {
                    report.guideVoxels++;
                }
                if (b < 0f)
                {
                    report.cloudVoxels++;
                    if (a > 0f)
                    {
                        report.exteriorVoxels++;
                    }
                }
                int x = i % size;
                int y = (i / size) % size;
                int z = i / (size * size);
                if (x == 0 || y == 0 || z == 0 || x == size - 1 || y == size - 1 || z == size - 1)
                {
                    report.domainClear &= b > 0f;
                }
            }
            report.exteriorFraction = report.exteriorVoxels / (float)Math.Max(1, report.cloudVoxels);
            return report;
        }

        /// <summary>같은 에셋의 GUID를 유지하면서 베이크 결과만 갱신합니다.</summary>
        private static Texture3D WriteVolume(string name, ushort[] data, int size)
        {
            Texture3D texture = new Texture3D(size, size, size, TextureFormat.RHalf, false);
            texture.name = Path.GetFileNameWithoutExtension(name);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.SetPixelData(data, 0);
            texture.Apply(false, false);
            Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(Folder + "/" + name);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(texture, Folder + "/" + name);
                return texture;
            }
            EditorUtility.CopySerialized(texture, existing);
            UnityEngine.Object.DestroyImmediate(texture);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>예제 메시를 새로 만들고 기존 사용자 편집 메시가 있으면 보존합니다.</summary>
        private static Mesh LoadMesh(int example, string name, Vector2 radii)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/" + name);
            if (mesh == null)
            {
                mesh = CloudMeshGuideGeometry.CreateExample(example, radii);
                AssetDatabase.CreateAsset(mesh, Folder + "/" + name);
            }
            return mesh;
        }

        /// <summary>원본 메시를 구름과 같은 중심에서 비교할 수 있는 독립 표시 오브젝트를 만듭니다.</summary>
        private static GameObject CreateGuideObject(Mesh mesh, Vector3 center)
        {
            GameObject target = GameObject.Find("Mesh Guide Preview");
            if (target == null)
            {
                target = new GameObject("Mesh Guide Preview");
                target.AddComponent<MeshFilter>();
                target.AddComponent<MeshRenderer>();
            }
            target.transform.position = center;
            target.GetComponent<MeshFilter>().sharedMesh = mesh;
            Material material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Guide.mat");
            if (material == null)
            {
                material = new Material(Shader.Find("HDRP/Unlit"));
                material.SetColor("_UnlitColor", new Color(0.29f, 0.38f, 0.46f));
                AssetDatabase.CreateAsset(material, Folder + "/Guide.mat");
            }
            target.GetComponent<MeshRenderer>().sharedMaterial = material;
            CreateGuideWire(target, mesh);
            return target;
        }

        /// <summary>입력의 삼각형 구조를 확인할 수 있도록 같은 메시의 모서리를 선 토폴로지로 표시합니다.</summary>
        private static void CreateGuideWire(GameObject target, Mesh source)
        {
            Mesh wire = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/ControlWire.asset");
            if (wire == null)
            {
                wire = new Mesh();
                AssetDatabase.CreateAsset(wire, Folder + "/ControlWire.asset");
            }
            wire.Clear();
            Vector3[] positions = source.vertices;
            Vector3[] normals = source.normals;
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] += normals[i] * 4f;
            }
            List<int> lines = new List<int>();
            HashSet<ulong> unique = new HashSet<ulong>();
            int[] triangles = source.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                for (int edge = 0; edge < 3; edge++)
                {
                    int a = triangles[i + edge];
                    int b = triangles[i + (edge + 1) % 3];
                    ulong key = ((ulong)(uint)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
                    if (unique.Add(key))
                    {
                        lines.Add(a);
                        lines.Add(b);
                    }
                }
            }
            wire.vertices = positions;
            wire.SetIndices(lines.ToArray(), MeshTopology.Lines, 0);
            wire.RecalculateBounds();
            EditorUtility.SetDirty(wire);
            Transform child = target.transform.Find("Guide triangles");
            if (child == null)
            {
                GameObject created = new GameObject("Guide triangles");
                created.transform.SetParent(target.transform, false);
                created.AddComponent<MeshFilter>();
                created.AddComponent<MeshRenderer>();
                child = created.transform;
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/GuideWire.mat");
            if (material == null)
            {
                material = new Material(Shader.Find("HDRP/Unlit"));
                material.SetColor("_UnlitColor", new Color(0.92f, 0.55f, 0.22f));
                AssetDatabase.CreateAsset(material, Folder + "/GuideWire.mat");
            }
            child.GetComponent<MeshFilter>().sharedMesh = wire;
            child.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>이미 분리한 에셋은 재사용하고 기존 연구 에셋만 복사합니다.</summary>
        private static T Copy<T>(T source, string name) where T : UnityEngine.Object
        {
            T target = AssetDatabase.LoadAssetAtPath<T>(Folder + "/" + name);
            if (target == null)
            {
                target = UnityEngine.Object.Instantiate(source);
                target.name = Path.GetFileNameWithoutExtension(name);
                AssetDatabase.CreateAsset(target, Folder + "/" + name);
            }
            VolumeProfile environment = target as VolumeProfile;
            if (environment != null)
            {
                OwnVolumeComponents(environment);
            }
            return target;
        }

        /// <summary>VolumeProfile 복사의 외부 컴포넌트 참조도 분리해 이후 환경 편집이 원본에 전파되지 않게 합니다.</summary>
        private static void OwnVolumeComponents(VolumeProfile profile)
        {
            string path = AssetDatabase.GetAssetPath(profile);
            for (int index = 0; index < profile.components.Count; index++)
            {
                VolumeComponent component = profile.components[index];
                if (AssetDatabase.GetAssetPath(component) == path)
                {
                    continue;
                }
                VolumeComponent copy = UnityEngine.Object.Instantiate(component);
                copy.name = component.name;
                AssetDatabase.AddObjectToAsset(copy, profile);
                profile.components[index] = copy;
                EditorUtility.SetDirty(profile);
            }
        }

        /// <summary>형상 설정이 없을 때만 새 ScriptableObject를 생성합니다.</summary>
        private static T LoadOrCreate<T>(string name) where T : ScriptableObject
        {
            T target = AssetDatabase.LoadAssetAtPath<T>(Folder + "/" + name);
            if (target == null)
            {
                target = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(target, Folder + "/" + name);
            }
            return target;
        }
    }
}
