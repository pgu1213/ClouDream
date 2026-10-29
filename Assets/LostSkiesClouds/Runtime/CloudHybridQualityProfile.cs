using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>하이브리드의 화면 품질과 스트리밍 예산을 한 에셋에서 관리합니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Hybrid Quality")]
    public sealed class CloudHybridQualityProfile : ScriptableObject
    {
        [Header("독립 단일 구름 표면 연구 (기존 씬은 비활성)")]
        public CloudPainterlyStyleProfile painterlyStyle;

        public CloudFormationProfile formationOverride;

        public bool singleCloudStudy;

        public Vector2Int studyCell;

        public enum StudyMeshGrid
        {
            Grid64 = 64,
            Grid96 = 96,
            Grid192 = 192
        }

        public StudyMeshGrid studyGrid = StudyMeshGrid.Grid64;

        /// <summary>기존 운해 LOD를 건드리지 않고 독립 조형 연구만 고정 정밀도를 선택합니다.</summary>
        public bool UsesStudyGrid
        {
            get { return singleCloudStudy && formationOverride != null; }
        }

        [Header("RTX 4080 / FHD / 144 FPS")]
        [Range(0.25f, 1f)] public float resolutionScale = 0.5f;

        [Header("A 표면 유지 / 독립 해상도 실험")]
        public bool surfaceExterior;

        public bool separateSurfaceResolution;

        // 기존 ArtSky로 가시 배경을 전부 그리는 별도 비교입니다. 원래 물리 하늘은 환경 조명에 남습니다.
        public bool ownSkyBackground;

        [Header("A 메모리·표면 연산 최적화")]
        public bool packedMesh;

        public bool vertexMacroOcclusion;

        public bool lodHysteresis;

        [Range(0f, 0.25f)] public float lodHysteresisRatio = 0.1f;

        public bool meshLodDebug;

        [Header("표시 LOD 안정화 / 운해 곡면 전환")]
        public bool stableMeshStreaming = true;

        public bool oceanLodMorph = true;

        [Range(0.1f, 2f)] public float lodPlanSettleSeconds = 0.35f;

        [Range(0.2f, 3f)] public float lodMinimumResidenceSeconds = 0.8f;

        [Range(0.1f, 2f)] public float oceanMorphSeconds = 0.4f;

        // 오프라인 동적 검증만 사용합니다. 파일 저장 대기 시간을 구름 전환 시간으로 오인하지 않습니다.
        [System.NonSerialized] public bool useStreamingTimeOverride;

        [System.NonSerialized] public double streamingTimeOverride;

        /// <summary>정상 비행은 실시간, 명시적인 오프라인 캡처는 고정 표본 시각을 사용합니다.</summary>
        public double StreamingTime
        {
            get
            {
                if (useStreamingTimeOverride)
                {
                    return streamingTimeOverride;
                }
                return Time.realtimeSinceStartupAsDouble;
            }
        }

        [Header("화면 오차 / 제한된 원본 필드 세분화")]
        public bool screenSpaceLod;

        public bool indirectRefinement;

        public bool adaptiveSubdivision;

        public bool curvatureFilteredNormals;

        [Header("변위 등가면 / A·B·C·D 비교")]
        public bool correctDisplacedVertices;

        [Range(1, 2)] public int adaptiveLevels = 1;

        public bool volumeInspiredSurface;

        public bool conceptArtPalette;

        /// <summary>성능 기준 A, 기존 분할 B, 변위 보정 C, 보정과 2단계 분할 D를 독립 비교합니다.</summary>
        public void SetDisplacementStudy(int mode)
        {
            SetGeometryPreset(2);
            correctDisplacedVertices = mode >= 2;
            adaptiveSubdivision = mode == 1 || mode == 3;
            adaptiveLevels = 1;
            if (mode == 3)
            {
                adaptiveLevels = 2;
            }
            geometryErrorPixels = 1f;
            volumeInspiredSurface = false;
            conceptArtPalette = false;
        }

        [Range(0.5f, 4f)] public float geometryErrorPixels = 1f;

        [Range(1, 4)] public int adaptiveCells = 2;

        [Range(1, 8)] public int screenHighDetailCells = 3;

        [Range(4, 32)] public int screenDetailedCells = 12;

        [Range(128, 2048)] public int adaptiveTrianglesPerFrame = 512;

        /// <summary>기존 Smooth75를 비교 기준으로 보존하고 새 기하 실험을 단계별 선택합니다.</summary>
        public void SetGeometryPreset(int stage)
        {
            correctDisplacedVertices = false;
            adaptiveLevels = 1;
            volumeInspiredSurface = false;
            conceptArtPalette = false;
            screenSpaceLod = stage >= 1;
            indirectRefinement = stage >= 2;
            adaptiveSubdivision = stage >= 3;
            curvatureFilteredNormals = stage >= 4;
        }

        [Header("A 표면 형상·법선 비교")]
        [Range(0, 2)] public int rootRefinementSteps;

        [Range(0f, 1f)] public float normalDetailWeight = 1f;

        /// <summary>삼각형 수와 팔레트를 보존하고 교차점 정확도와 넓은 법선만 보강합니다.</summary>
        public void SetSurfaceGraphicsPreset(bool enabled)
        {
            rootRefinementSteps = 0;
            normalDetailWeight = 1f;
            if (enabled)
            {
                rootRefinementSteps = 2;
                normalDetailWeight = 0.5f;
            }
        }

        /// <summary>기하 보정과 팔레트는 바꾸지 않고 A의 메모리·반복 연산 최적화만 비교합니다.</summary>
        public void SetOptimizationPreset(bool enabled)
        {
            SetGeometryPreset(0);
            packedMesh = enabled;
            vertexMacroOcclusion = enabled;
            lodHysteresis = enabled;
            meshLodDebug = false;
        }

        [Range(0.5f, 1f)] public float surfaceResolutionScale = 0.75f;

        [Min(10f)] public float entryBlendNear = 60f;

        [Min(20f)] public float entryBlendFar = 220f;

        /// <summary>기존 프로필은 단일 타깃을 유지하고 A 실험에서만 표면·볼륨 타깃을 분리합니다.</summary>
        public bool UsesSeparateTargets { get { return surfaceExterior || separateSurfaceResolution; } }

        /// <summary>볼륨 해상도보다 표면 해상도가 낮아지지 않도록 실제 적용 배율을 돌려줍니다.</summary>
        public float SurfaceScale
        {
            get
            {
                if (separateSurfaceResolution)
                {
                    return Mathf.Max(resolutionScale, surfaceResolutionScale);
                }
                return resolutionScale;
            }
        }

        /// <summary>표면 유지와 해상도 증가를 독립적으로 비교합니다. 기존 조명과 생성 설정은 바꾸지 않습니다.</summary>
        public void SetSurfacePreset(int index)
        {
            resolutionScale = 0.5f;
            entryBlendNear = 60f;
            entryBlendFar = 220f;
            surfaceExterior = index >= 2;
            separateSurfaceResolution = index == 1 || index >= 3;
            surfaceResolutionScale = 0.75f;
            if (index == 4)
            {
                surfaceResolutionScale = 1f;
            }
        }

        [Min(100f)] public float volumeNear = 1000f;

        [Min(200f)] public float volumeFar = 2000f;

        [Range(16, 96)] public int primarySamples = 48;

        [Range(0, 4)] public int lightSamples = 2;

        [Header("월드 공간 조명 / 비교 진단")]
        public bool worldSpaceVolumeLighting = true;

        public bool displacementAwareNormals = true;

        public bool macroLighting = true;

        public bool lobeSilhouetteDither = false;

        public bool fixedLobeSegments = true;

        // 6표본은 수치 정확도 비교 실험입니다. Orbit에서 명암 변화 증가가 관찰되어 기본 채택하지 않습니다.
        public bool centralDifferenceNormals = false;

        public bool blendOverlapLighting = true;

        [Header("절대 월드 메시 LOD")]
        public int nearGrid = 64;

        public int middleGrid = 32;

        public int farGrid = 16;

        [Min(2000f)] public float middleDistance = 6000f;

        [Min(4000f)] public float farDistance = 24000f;

        [Min(8000f)] public float viewDistance = 42000f;

        [Min(0f)] public float prefetchDistance = 8000f;

        [Header("예측 준비 영역")]
        public float predictionRear = 4000f;

        public float predictionSide = 6000f;

        public float predictionForward = 12000f;

        public float predictionSeconds = 2f;

        [Header("생성·메모리 예산")]
        [Range(16, 256)] public int memoryMiB = 128;

        [Range(1, 16)] public int buildSlicesPerFrame = 12;

        [Range(1, 4)] public int buildsInFlight = 3;

        [Range(16, 512)] public int maximumCells = 512;

        [Header("검증 합격 기준 (ms)")]
        public float frameP95 = 6.944444f;

        public float cloudMean = 2f;

        public float cloudP95 = 3f;

        /// <summary>동일한 생성·적분 품질에서 원래 A/B와 안정화된 조명만 비교합니다.</summary>
        public void SetStabilityPreset(bool stable)
        {
            worldSpaceVolumeLighting = stable;
            displacementAwareNormals = stable;
            macroLighting = stable;
            lobeSilhouetteDither = !stable;
            fixedLobeSegments = stable;
            centralDifferenceNormals = false;
            blendOverlapLighting = stable;
        }

        /// <summary>불완전한 외부 입력에서도 전환과 LOD 범위를 유효하게 유지합니다.</summary>
        public void Sanitize()
        {
            lodPlanSettleSeconds = Mathf.Clamp(lodPlanSettleSeconds, 0.1f, 2f);
            lodMinimumResidenceSeconds = Mathf.Clamp(lodMinimumResidenceSeconds, lodPlanSettleSeconds, 3f);
            oceanMorphSeconds = Mathf.Clamp(oceanMorphSeconds, 0.1f, lodMinimumResidenceSeconds);
            adaptiveLevels = Mathf.Clamp(adaptiveLevels, 1, 2);
            geometryErrorPixels = Mathf.Clamp(geometryErrorPixels, 0.5f, 4f);
            adaptiveCells = Mathf.Clamp(adaptiveCells, 1, 4);
            screenHighDetailCells = Mathf.Clamp(screenHighDetailCells, 1, 8);
            screenDetailedCells = Mathf.Clamp(screenDetailedCells, screenHighDetailCells, 32);
            adaptiveTrianglesPerFrame = Mathf.Clamp(adaptiveTrianglesPerFrame, 128, 2048);
            rootRefinementSteps = Mathf.Clamp(rootRefinementSteps, 0, 2);
            normalDetailWeight = Mathf.Clamp01(normalDetailWeight);
            lodHysteresisRatio = Mathf.Clamp(lodHysteresisRatio, 0f, 0.25f);
            resolutionScale = Mathf.Clamp(resolutionScale, 0.25f, 1f);
            surfaceResolutionScale = Mathf.Clamp(surfaceResolutionScale, 0.5f, 1f);
            entryBlendNear = Mathf.Max(10f, entryBlendNear);
            entryBlendFar = Mathf.Max(entryBlendNear + 10f, entryBlendFar);
            volumeNear = Mathf.Max(100f, volumeNear);
            volumeFar = Mathf.Max(volumeNear + 100f, volumeFar);
            primarySamples = Mathf.Clamp(primarySamples, 16, 96);
            lightSamples = Mathf.Clamp(lightSamples, 0, 4);
            nearGrid = ValidGrid(nearGrid);
            middleGrid = Mathf.Min(nearGrid, ValidGrid(middleGrid));
            farGrid = Mathf.Min(middleGrid, ValidGrid(farGrid));
            middleDistance = Mathf.Max(volumeFar, middleDistance);
            farDistance = Mathf.Max(middleDistance + 100f, farDistance);
            viewDistance = Mathf.Max(farDistance + 100f, viewDistance);
            prefetchDistance = Mathf.Clamp(prefetchDistance, 0f, 16000f);
            predictionRear = Mathf.Clamp(predictionRear, 0f, 16000f);
            predictionSide = Mathf.Clamp(predictionSide, predictionRear, 16000f);
            predictionForward = Mathf.Clamp(predictionForward, predictionSide, 16000f);
            predictionSeconds = Mathf.Clamp(predictionSeconds, 0f, 4f);
            memoryMiB = Mathf.Clamp(memoryMiB, 16, 256);
            buildSlicesPerFrame = Mathf.Clamp(buildSlicesPerFrame, 1, 16);
            buildsInFlight = Mathf.Clamp(buildsInFlight, 1, 4);
            maximumCells = Mathf.Clamp(maximumCells, 16, 512);
        }

        /// <summary>대각선 방향에 상관없이 보수적인 표면 경계 거리를 기준으로 격자를 고릅니다.</summary>
        public int GridForDistance(float distance)
        {
            if (UsesStudyGrid)
            {
                if (studyGrid == StudyMeshGrid.Grid192 && rootRefinementSteps == 0)
                {
                    // 192 격자는 모서리 ID를 저장하지 않는 직접 등가면 추출에서만 사용합니다.
                    return 192;
                }
                if (studyGrid == StudyMeshGrid.Grid96)
                {
                    return 96;
                }
                return 64;
            }
            if (distance < middleDistance)
            {
                return nearGrid;
            }

            if (distance < farDistance)
            {
                return middleGrid;
            }

            return farGrid;
        }

        /// <summary>GPU 격자는 검증 가능한 16/32/64 단계만 사용합니다.</summary>
        private static int ValidGrid(int value)
        {
            if (value >= 64)
            {
                return 64;
            }

            if (value >= 32)
            {
                return 32;
            }

            return 16;
        }
    }
}
