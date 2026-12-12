using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using ClouDream.Core;

namespace ClouDream.Rendering
{
    /// <summary>
    /// Owns and manages all GPU buffers, compute-baked 3D cauliflower noise volume,
    /// multi-azimuth archetype impostor atlases, proxy geometry, RTHandles, and materials.
    /// Strictly leak-free: all GPU resources are released in Dispose().
    /// </summary>
    public sealed class CloudResourceManager : IDisposable
    {
        public Mesh ProxyCubeMesh { get; private set; }
        public Material CumulusMarchMaterial => m_CumulusMarchMaterial;
        public Material CumulusImpostorMaterial => m_CumulusImpostorMaterial;
        public Material InteriorMistMaterial => m_InteriorMistMaterial;
        public Material BilateralCompositeMaterial => m_BilateralCompositeMaterial;

        public ComputeBuffer TowerBuffer => m_TowerBuffer;
        public ComputeBuffer LobeBuffer => m_LobeBuffer;

        private Material m_CumulusMarchMaterial;
        private Material m_CumulusImpostorMaterial;
        private Material m_InteriorMistMaterial;
        private Material m_BilateralCompositeMaterial;
        private ComputeBuffer m_TowerBuffer;
        private ComputeBuffer m_LobeBuffer;
        private ComputeBuffer m_ArchetypeRangeBuffer;

        private RenderTexture m_RuntimeDetailVolume;
        private RenderTexture m_RuntimeImpostorColorAtlas;
        private RenderTexture m_RuntimeImpostorNormalAtlas;
        private RTHandle m_ScaledCloudTarget;
        private int m_ScaledTargetWidth;
        private int m_ScaledTargetHeight;

        private readonly List<CloudLobeGPU> m_LobeStaging = new List<CloudLobeGPU>(256);
        private Vector2Int[] m_ArchetypeRanges;
        private int m_LastBakedNoiseRes = -1;
        private int m_LastBakedImpostorTile = -1;
        private int m_LastBakedImpostorAzimuths = -1;
        private int m_LastCustomLobeVersion = -1;
        private bool m_HasBakedNoise;
        private bool m_HasBakedImpostors;
        private bool m_Disposed;

        public Vector2Int[] ArchetypeRanges => m_ArchetypeRanges;
        public Texture ActiveDetailVolume => m_BoundExternalDetailVolume != null ? (Texture)m_BoundExternalDetailVolume : m_RuntimeDetailVolume;
        public Texture ActiveImpostorColorAtlas => m_BoundExternalImpostorColor != null ? (Texture)m_BoundExternalImpostorColor : m_RuntimeImpostorColorAtlas;
        public Texture ActiveImpostorNormalAtlas => m_BoundExternalImpostorNormal != null ? (Texture)m_BoundExternalImpostorNormal : m_RuntimeImpostorNormalAtlas;
        public bool HasValidImpostorAtlas => ActiveImpostorColorAtlas != null && ActiveImpostorNormalAtlas != null;

        private Texture3D m_BoundExternalDetailVolume;
        private Texture2D m_BoundExternalImpostorColor;
        private Texture2D m_BoundExternalImpostorNormal;

        public CloudResourceManager()
        {
            ProxyCubeMesh = BuildUnitCubeMesh();
            RebuildLobeBuffer(null, 0);
        }

        public bool EnsureShadersAndMaterials(CloudSystemConfig config)
        {
            Shader marchShader = config != null && config.cumulusMarchShader != null
                ? config.cumulusMarchShader
                : Shader.Find("Hidden/ClouDream/CumulusHybridMarch");

            Shader impostorShader = config != null && config.cumulusImpostorShader != null
                ? config.cumulusImpostorShader
                : Shader.Find("Hidden/ClouDream/CumulusImpostor");

            Shader mistShader = config != null && config.interiorMistShader != null
                ? config.interiorMistShader
                : Shader.Find("Hidden/ClouDream/CloudInteriorMist");

            Shader compositeShader = config != null && config.bilateralCompositeShader != null
                ? config.bilateralCompositeShader
                : Shader.Find("Hidden/ClouDream/CloudBilateralComposite");

            EnsureMaterial(ref m_CumulusMarchMaterial, marchShader);
            EnsureMaterial(ref m_CumulusImpostorMaterial, impostorShader);
            EnsureMaterial(ref m_InteriorMistMaterial, mistShader);
            EnsureMaterial(ref m_BilateralCompositeMaterial, compositeShader);

            return m_CumulusMarchMaterial != null && m_CumulusImpostorMaterial != null;
        }

        private static void EnsureMaterial(ref Material mat, Shader shader)
        {
            if (shader == null)
                return;

            if (mat == null || mat.shader != shader)
            {
                CoreUtils.Destroy(mat);
                mat = new Material(shader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
        }

        public void EnsureTowerBufferCapacity(int requiredCount)
        {
            int targetCapacity = Mathf.Max(64, Mathf.NextPowerOfTwo(Mathf.Max(1, requiredCount)));
            if (m_TowerBuffer == null || !m_TowerBuffer.IsValid() || m_TowerBuffer.count < targetCapacity)
            {
                ReleaseBuffer(ref m_TowerBuffer);
                m_TowerBuffer = new ComputeBuffer(targetCapacity, CloudTowerGPU.Stride, ComputeBufferType.Structured);
            }
        }

        public void RebuildLobeBuffer(IReadOnlyList<CloudLobeDescriptor> customLobes, int version)
        {
            if (m_LobeBuffer != null && m_LobeBuffer.IsValid() && m_LastCustomLobeVersion == version && m_ArchetypeRanges != null)
                return;

            m_LastCustomLobeVersion = version;
            CloudArchetypeLibrary.BuildFlatLobeTable(m_LobeStaging, out m_ArchetypeRanges);

            if (customLobes != null && customLobes.Count > 0)
            {
                for (int i = 0; i < customLobes.Count; i++)
                {
                    m_LobeStaging.Add(customLobes[i].ToGPU());
                }
            }

            int count = Mathf.Max(1, m_LobeStaging.Count);
            if (m_LobeBuffer == null || !m_LobeBuffer.IsValid() || m_LobeBuffer.count < count)
            {
                ReleaseBuffer(ref m_LobeBuffer);
                m_LobeBuffer = new ComputeBuffer(Mathf.NextPowerOfTwo(count), CloudLobeGPU.Stride, ComputeBufferType.Structured);
            }
            m_LobeBuffer.SetData(m_LobeStaging);

            // Upload archetype ranges for impostor baking compute
            int archCount = m_ArchetypeRanges.Length;
            if (m_ArchetypeRangeBuffer == null || !m_ArchetypeRangeBuffer.IsValid() || m_ArchetypeRangeBuffer.count != archCount)
            {
                ReleaseBuffer(ref m_ArchetypeRangeBuffer);
                m_ArchetypeRangeBuffer = new ComputeBuffer(archCount, 16, ComputeBufferType.Structured);
            }

            uint[] rangeData = new uint[archCount * 4];
            for (int i = 0; i < archCount; i++)
            {
                rangeData[i * 4 + 0] = (uint)m_ArchetypeRanges[i].x;
                rangeData[i * 4 + 1] = (uint)m_ArchetypeRanges[i].y;
                rangeData[i * 4 + 2] = (uint)i;
                rangeData[i * 4 + 3] = 0u;
            }
            m_ArchetypeRangeBuffer.SetData(rangeData);
        }

        public int GetCustomLobeBaseOffset()
        {
            if (m_ArchetypeRanges == null || m_ArchetypeRanges.Length == 0)
                return 0;
            Vector2Int last = m_ArchetypeRanges[m_ArchetypeRanges.Length - 1];
            return last.x + last.y;
        }

        public void EnsureBakedVolumesAndAtlases(CommandBuffer cmd, CloudSystemConfig config, bool forceRebake = false)
        {
            if (config == null)
                return;

            m_BoundExternalDetailVolume = config.bakedDetailVolume;
            m_BoundExternalImpostorColor = config.bakedImpostorColorAtlas;
            m_BoundExternalImpostorNormal = config.bakedImpostorNormalAtlas;

            // 1. 3D Cauliflower Worley + Curl Detail Volume
            if (m_BoundExternalDetailVolume == null)
            {
                ComputeShader noiseCompute = ResolveNoiseCompute(config);
                int res = Mathf.Clamp(config.noiseVolumeResolution, 32, 128);
                bool needNoiseBake = forceRebake || !m_HasBakedNoise || m_RuntimeDetailVolume == null ||
                                     !m_RuntimeDetailVolume.IsCreated() || m_LastBakedNoiseRes != res;

                if (needNoiseBake && noiseCompute != null)
                {
                    BakeDetailVolumeGPU(cmd, noiseCompute, res);
                }
            }

            // 2. Multi-Azimuth Archetype Volumetric Impostor Atlas
            if (config.enableBakedImpostorAtlas && (m_BoundExternalImpostorColor == null || m_BoundExternalImpostorNormal == null))
            {
                ComputeShader impCompute = ResolveImpostorCompute(config);
                int tileSize = Mathf.Clamp(config.impostorTileSize, 64, 256);
                int azCount = Mathf.Clamp(config.impostorAzimuthCount, 4, 16);
                bool needImpostorBake = forceRebake || !m_HasBakedImpostors ||
                                        m_RuntimeImpostorColorAtlas == null || !m_RuntimeImpostorColorAtlas.IsCreated() ||
                                        m_RuntimeImpostorNormalAtlas == null || !m_RuntimeImpostorNormalAtlas.IsCreated() ||
                                        m_LastBakedImpostorTile != tileSize || m_LastBakedImpostorAzimuths != azCount;

                if (needImpostorBake && ActiveDetailVolume != null && impCompute != null)
                {
                    BakeImpostorAtlasGPU(cmd, config, impCompute, tileSize, azCount);
                }
            }
        }

        private static ComputeShader ResolveNoiseCompute(CloudSystemConfig config)
        {
            if (config != null && config.noiseBakerCompute != null)
                return config.noiseBakerCompute;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/ClouDream/Shaders/Cumulus/CloudNoiseBaker.compute");
#else
            return null;
#endif
        }

        private static ComputeShader ResolveImpostorCompute(CloudSystemConfig config)
        {
            if (config != null && config.impostorBakerCompute != null)
                return config.impostorBakerCompute;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/ClouDream/Shaders/Cumulus/CloudImpostorBaker.compute");
#else
            return null;
#endif
        }

        public void InvalidateBakes()
        {
            m_HasBakedNoise = false;
            m_HasBakedImpostors = false;
        }

        private void BakeDetailVolumeGPU(CommandBuffer cmd, ComputeShader compute, int resolution)
        {
            if (compute == null)
                return;

            if (m_RuntimeDetailVolume == null || m_RuntimeDetailVolume.width != resolution)
            {
                ReleaseRT(ref m_RuntimeDetailVolume);
                m_RuntimeDetailVolume = new RenderTexture(resolution, resolution, 0, GraphicsFormat.R8G8B8A8_UNorm)
                {
                    dimension = TextureDimension.Tex3D,
                    volumeDepth = resolution,
                    enableRandomWrite = true,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    useMipMap = false,
                    name = "ClouDream_DetailVolume3D",
                    hideFlags = HideFlags.HideAndDontSave
                };
                m_RuntimeDetailVolume.Create();
            }

            int kernel = compute.FindKernel("BakeCloudNoiseVolume");
            int groups = Mathf.CeilToInt(resolution / 8f);

            if (cmd != null)
            {
                cmd.SetComputeIntParam(compute, "_VolumeResolution", resolution);
                cmd.SetComputeTextureParam(compute, kernel, "_ResultVolume", m_RuntimeDetailVolume);
                cmd.DispatchCompute(compute, kernel, groups, groups, groups);
            }
            else
            {
                compute.SetInt("_VolumeResolution", resolution);
                compute.SetTexture(kernel, "_ResultVolume", m_RuntimeDetailVolume);
                compute.Dispatch(kernel, groups, groups, groups);
            }

            m_LastBakedNoiseRes = resolution;
            m_HasBakedNoise = true;
        }

        private void BakeImpostorAtlasGPU(CommandBuffer cmd, CloudSystemConfig config, ComputeShader compute, int tileSize, int azCount)
        {
            if (compute == null || LobeBuffer == null || m_ArchetypeRangeBuffer == null || ActiveDetailVolume == null)
                return;

            int archCount = CloudArchetypeLibrary.ArchetypeCount;
            int width = archCount * tileSize;
            int height = azCount * tileSize;

            if (m_RuntimeImpostorColorAtlas == null || m_RuntimeImpostorColorAtlas.width != width || m_RuntimeImpostorColorAtlas.height != height)
            {
                ReleaseRT(ref m_RuntimeImpostorColorAtlas);
                m_RuntimeImpostorColorAtlas = new RenderTexture(width, height, 0, GraphicsFormat.R8G8B8A8_UNorm)
                {
                    enableRandomWrite = true,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    useMipMap = false,
                    name = "ClouDream_ImpostorColorAtlas",
                    hideFlags = HideFlags.HideAndDontSave
                };
                m_RuntimeImpostorColorAtlas.Create();
            }

            if (m_RuntimeImpostorNormalAtlas == null || m_RuntimeImpostorNormalAtlas.width != width || m_RuntimeImpostorNormalAtlas.height != height)
            {
                ReleaseRT(ref m_RuntimeImpostorNormalAtlas);
                m_RuntimeImpostorNormalAtlas = new RenderTexture(width, height, 0, GraphicsFormat.R8G8B8A8_UNorm)
                {
                    enableRandomWrite = true,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    useMipMap = false,
                    name = "ClouDream_ImpostorNormalAtlas",
                    hideFlags = HideFlags.HideAndDontSave
                };
                m_RuntimeImpostorNormalAtlas.Create();
            }

            int kernel = compute.FindKernel("BakeCloudImpostorAtlas");
            int gx = Mathf.CeilToInt(width / 8f);
            int gy = Mathf.CeilToInt(height / 8f);

            if (cmd != null)
            {
                cmd.SetComputeIntParam(compute, "_TileSize", tileSize);
                cmd.SetComputeIntParam(compute, "_ArchetypeCount", archCount);
                cmd.SetComputeIntParam(compute, "_AzimuthCount", azCount);
                cmd.SetComputeFloatParam(compute, "_BakeDetailAmp", config.cauliflowerDetailStrength);
                cmd.SetComputeFloatParam(compute, "_BakeMacroFreq", config.cauliflowerMacroFreq);
                cmd.SetComputeFloatParam(compute, "_BakeFineFreq", config.cauliflowerFineFreq);
                cmd.SetComputeFloatParam(compute, "_BakeBrushErosion", config.brushErosionStrength);
                cmd.SetComputeFloatParam(compute, "_BakeSmoothScale", config.sdfSmoothnessScale);
                cmd.SetComputeFloatParam(compute, "_BakeNormalSmooth", config.normalSmoothness);
                cmd.SetComputeFloatParam(compute, "_BakeEdgeSoftness", config.silhouetteEdgeSoftness);

                cmd.SetComputeBufferParam(compute, kernel, "_ClouDreamLobeBuffer", LobeBuffer);
                cmd.SetComputeBufferParam(compute, kernel, "_ArchetypeRanges", m_ArchetypeRangeBuffer);
                cmd.SetComputeTextureParam(compute, kernel, "_ClouDreamDetailVolume", ActiveDetailVolume);
                cmd.SetComputeTextureParam(compute, kernel, "_ImpostorColorAtlas", m_RuntimeImpostorColorAtlas);
                cmd.SetComputeTextureParam(compute, kernel, "_ImpostorNormalAtlas", m_RuntimeImpostorNormalAtlas);
                cmd.DispatchCompute(compute, kernel, gx, gy, 1);
            }
            else
            {
                compute.SetInt("_TileSize", tileSize);
                compute.SetInt("_ArchetypeCount", archCount);
                compute.SetInt("_AzimuthCount", azCount);
                compute.SetFloat("_BakeDetailAmp", config.cauliflowerDetailStrength);
                compute.SetFloat("_BakeMacroFreq", config.cauliflowerMacroFreq);
                compute.SetFloat("_BakeFineFreq", config.cauliflowerFineFreq);
                compute.SetFloat("_BakeBrushErosion", config.brushErosionStrength);
                compute.SetFloat("_BakeSmoothScale", config.sdfSmoothnessScale);
                compute.SetFloat("_BakeNormalSmooth", config.normalSmoothness);
                compute.SetFloat("_BakeEdgeSoftness", config.silhouetteEdgeSoftness);

                compute.SetBuffer(kernel, "_ClouDreamLobeBuffer", LobeBuffer);
                compute.SetBuffer(kernel, "_ArchetypeRanges", m_ArchetypeRangeBuffer);
                compute.SetTexture(kernel, "_ClouDreamDetailVolume", ActiveDetailVolume);
                compute.SetTexture(kernel, "_ImpostorColorAtlas", m_RuntimeImpostorColorAtlas);
                compute.SetTexture(kernel, "_ImpostorNormalAtlas", m_RuntimeImpostorNormalAtlas);
                compute.Dispatch(kernel, gx, gy, 1);
            }

            m_LastBakedImpostorTile = tileSize;
            m_LastBakedImpostorAzimuths = azCount;
            m_HasBakedImpostors = true;
        }

        /// <summary>
        /// Allocates or resizes the optional adaptive-resolution offscreen cloud buffer when resolutionScale &lt; 0.99.
        /// </summary>
        public RTHandle GetOrAllocateScaledTarget(int width, int height)
        {
            width = Mathf.Max(64, width);
            height = Mathf.Max(64, height);

            if (m_ScaledCloudTarget == null || m_ScaledTargetWidth != width || m_ScaledTargetHeight != height)
            {
                ReleaseRTHandle(ref m_ScaledCloudTarget);
                m_ScaledCloudTarget = RTHandles.Alloc(
                    width,
                    height,
                    slices: 1,
                    depthBufferBits: DepthBits.None,
                    colorFormat: GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode: FilterMode.Bilinear,
                    wrapMode: TextureWrapMode.Clamp,
                    dimension: TextureDimension.Tex2D,
                    enableRandomWrite: false,
                    useMipMap: false,
                    name: "ClouDream_ScaledCloudTarget");
                m_ScaledTargetWidth = width;
                m_ScaledTargetHeight = height;
            }

            return m_ScaledCloudTarget;
        }

        /// <summary>
        /// Synchronous GPU bake helper for Editor tools (@flight-tools) to export the baked 3D volume / Impostor atlases.
        /// </summary>
        public RenderTexture BakeDetailVolumeImmediate(ComputeShader compute, int resolution)
        {
            BakeDetailVolumeGPU(null, compute, resolution);
            return m_RuntimeDetailVolume;
        }

        /// <summary>
        /// Synchronous GPU bake helper for Editor tools (@flight-tools) to export the baked Impostor atlases.
        /// </summary>
        public void BakeImpostorAtlasesImmediate(CloudSystemConfig config, out RenderTexture colorAtlas, out RenderTexture normalAtlas)
        {
            ComputeShader noiseCompute = ResolveNoiseCompute(config);
            if (ActiveDetailVolume == null && noiseCompute != null)
            {
                BakeDetailVolumeGPU(null, noiseCompute, Mathf.Clamp(config.noiseVolumeResolution, 32, 128));
            }
            ComputeShader impCompute = ResolveImpostorCompute(config);
            BakeImpostorAtlasGPU(null, config, impCompute, Mathf.Clamp(config.impostorTileSize, 64, 256), Mathf.Clamp(config.impostorAzimuthCount, 4, 16));
            colorAtlas = m_RuntimeImpostorColorAtlas;
            normalAtlas = m_RuntimeImpostorNormalAtlas;
        }

        private static Mesh BuildUnitCubeMesh()
        {
            Mesh mesh = new Mesh
            {
                name = "ClouDream_ProxyBox",
                hideFlags = HideFlags.HideAndDontSave
            };

            Vector3[] vertices =
            {
                new Vector3(-0.5f, -0.5f, -0.5f),
                new Vector3( 0.5f, -0.5f, -0.5f),
                new Vector3( 0.5f,  0.5f, -0.5f),
                new Vector3(-0.5f,  0.5f, -0.5f),
                new Vector3(-0.5f, -0.5f,  0.5f),
                new Vector3( 0.5f, -0.5f,  0.5f),
                new Vector3( 0.5f,  0.5f,  0.5f),
                new Vector3(-0.5f,  0.5f,  0.5f)
            };

            int[] triangles =
            {
                // Front (-Z)
                0, 2, 1, 0, 3, 2,
                // Back (+Z)
                4, 5, 6, 4, 6, 7,
                // Left (-X)
                0, 7, 3, 0, 4, 7,
                // Right (+X)
                1, 2, 6, 1, 6, 5,
                // Top (+Y)
                3, 7, 6, 3, 6, 2,
                // Bottom (-Y)
                0, 1, 5, 0, 5, 4
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static void ReleaseBuffer(ref ComputeBuffer buffer)
        {
            if (buffer != null)
            {
                buffer.Release();
                buffer = null;
            }
        }

        private static void ReleaseRT(ref RenderTexture rt)
        {
            if (rt != null)
            {
                rt.Release();
                CoreUtils.Destroy(rt);
                rt = null;
            }
        }

        private static void ReleaseRTHandle(ref RTHandle handle)
        {
            if (handle != null)
            {
                RTHandles.Release(handle);
                handle = null;
            }
        }

        public void Dispose()
        {
            if (m_Disposed)
                return;
            m_Disposed = true;

            ReleaseBuffer(ref m_TowerBuffer);
            ReleaseBuffer(ref m_LobeBuffer);
            ReleaseBuffer(ref m_ArchetypeRangeBuffer);
            ReleaseRT(ref m_RuntimeDetailVolume);
            ReleaseRT(ref m_RuntimeImpostorColorAtlas);
            ReleaseRT(ref m_RuntimeImpostorNormalAtlas);
            ReleaseRTHandle(ref m_ScaledCloudTarget);

            CoreUtils.Destroy(m_CumulusMarchMaterial);
            CoreUtils.Destroy(m_CumulusImpostorMaterial);
            CoreUtils.Destroy(m_InteriorMistMaterial);
            CoreUtils.Destroy(m_BilateralCompositeMaterial);
            CoreUtils.Destroy(ProxyCubeMesh);

            m_CumulusMarchMaterial = null;
            m_CumulusImpostorMaterial = null;
            m_InteriorMistMaterial = null;
            m_BilateralCompositeMaterial = null;
            ProxyCubeMesh = null;
        }
    }
}
