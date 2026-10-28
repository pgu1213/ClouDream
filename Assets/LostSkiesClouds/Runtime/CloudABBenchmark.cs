namespace ClouDream.LostSkies
{
    /// <summary>공통 비행·GPU 측정을 재사용하며 OFF와 A/B 비용 분리 단계를 선택합니다.</summary>
    public sealed class CloudABBenchmark : CloudHybridBenchmark
    {
        private bool lightingBenchmark;

        private bool motionBenchmark;

        private bool surfaceBenchmark;

        private bool proposalBenchmark;

        private bool graphicsBenchmark;

        private bool geometryBenchmark;

        private bool displacementBenchmark;

        private bool oceanStabilityBenchmark;

        private string savedSurfaceQuality;

        private bool savedSkyBudget;

        private float savedSkyInterval;

        private CloudHybridQualityProfile savedQuality;

        private bool savedWorldNormal;

        private bool savedDisplacedNormal;

        private bool savedMacroLighting;

        private bool savedDither;

        private bool savedSegments;

        private bool savedCentral;

        private bool savedOverlap;

        /// <summary>표면 실험의 모든 유효 프레임은 1920×1080을 유지해야 합니다.</summary>
        protected override bool RequiresFhd { get { return surfaceBenchmark || proposalBenchmark || graphicsBenchmark || geometryBenchmark; } }

        /// <summary>128MiB 안에서 준비되지 않는 고해상도 모드를 성능 표본 없이 실패로 남깁니다.</summary>
        protected override double WarmupTimeoutSeconds
        {
            get
            {
                if (proposalBenchmark || graphicsBenchmark || geometryBenchmark)
                {
                    // 새 GPU 프로그램의 초기 준비도 측정 전 워밍업으로 완료합니다. 정상 비행 시간에는 포함하지 않습니다.
                    return 240;
                }
                if (surfaceBenchmark)
                {
                    return 30;
                }
                return base.WarmupTimeoutSeconds;
            }
        }

        protected override string BenchmarkArgument
        {
            get
            {
                if (oceanStabilityBenchmark)
                {
                    return "-cloudOceanStabilityBenchmark";
                }
                if (displacementBenchmark)
                {
                    return "-cloudDisplacementBenchmark";
                }
                if (geometryBenchmark)
                {
                    return "-cloudGeometryBenchmark";
                }
                if (graphicsBenchmark)
                {
                    return "-cloudProposalGraphicsBenchmark";
                }
                if (proposalBenchmark)
                {
                    return "-cloudProposalBenchmark";
                }
                if (surfaceBenchmark)
                {
                    return "-cloudSurfaceBenchmark";
                }
                if (motionBenchmark)
                {
                    return "-cloudMotionBenchmark";
                }
                if (lightingBenchmark)
                {
                    return "-cloudLightingBenchmark";
                }
                return "-cloudABBenchmark";
            }
        }

        protected override int RunCount
        {
            get
            {
                if (oceanStabilityBenchmark)
                {
                    return 4 * repeats;
                }
                if (displacementBenchmark)
                {
                    return 7 * repeats;
                }
                if (geometryBenchmark)
                {
                    return 7 * repeats;
                }
                if (proposalBenchmark || graphicsBenchmark)
                {
                    return 6 * repeats;
                }
                if (surfaceBenchmark)
                {
                    return 8 * repeats;
                }
                if (motionBenchmark)
                {
                    return 4 * repeats;
                }
                if (lightingBenchmark)
                {
                    return 6 * repeats;
                }
                return 7 * repeats;
            }
        }

        /// <summary>기본 반복 시간은 12초이며 임의 프레임 제한 없이 같은 경로를 재생합니다.</summary>
        protected override void Start()
        {
            durationSeconds = 12f;
            lightingBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudLightingBenchmark") >= 0;
            motionBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudMotionBenchmark") >= 0;
            surfaceBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudSurfaceBenchmark") >= 0;
            proposalBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudProposalBenchmark") >= 0;
            graphicsBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudProposalGraphicsBenchmark") >= 0;
            displacementBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudDisplacementBenchmark") >= 0;
            geometryBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudGeometryBenchmark") >= 0;
            oceanStabilityBenchmark = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cloudOceanStabilityBenchmark") >= 0;
            geometryBenchmark |= displacementBenchmark;
            geometryBenchmark |= oceanStabilityBenchmark;
            if (lightingBenchmark || motionBenchmark || surfaceBenchmark || proposalBenchmark || graphicsBenchmark || geometryBenchmark)
            {
                GetComponent<CloudHybridSwitch>().Connect();
                savedQuality = GetComponent<CloudHybridSwitch>().Hybrid.quality;
                savedWorldNormal = savedQuality.worldSpaceVolumeLighting;
                savedDisplacedNormal = savedQuality.displacementAwareNormals;
                savedMacroLighting = savedQuality.macroLighting;
                savedDither = savedQuality.lobeSilhouetteDither;
                savedSegments = savedQuality.fixedLobeSegments;
                savedCentral = savedQuality.centralDifferenceNormals;
                savedOverlap = savedQuality.blendOverlapLighting;
                savedSurfaceQuality = UnityEngine.JsonUtility.ToJson(savedQuality);
                savedSkyBudget = GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment;
                savedSkyInterval = GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval;
            }
            base.Start();
        }

        /// <summary>7개 표시 단계를 정순·역순으로 실행합니다. A 고정 단계는 준비 후 생성을 멈춥니다.</summary>
        protected override void ConfigureRun(int index, out CloudComparisonVariant variant,
            out CloudComparisonView view, out string mode)
        {
            if (geometryBenchmark)
            {
                ConfigureGeometryRun(index, out variant, out view, out mode);
                return;
            }
            if (graphicsBenchmark)
            {
                ConfigureGraphicsRun(index, out variant, out view, out mode);
                return;
            }
            if (proposalBenchmark)
            {
                ConfigureProposalRun(index, out variant, out view, out mode);
                return;
            }
            if (savedQuality != null)
            {
                // 과거 이름의 실험은 새 프로필 기본값과 분리하여 원래 비교 조건을 유지합니다.
                savedQuality.SetOptimizationPreset(false);
                savedQuality.SetSurfaceGraphicsPreset(false);
            }
            if (surfaceBenchmark)
            {
                int surfaceCase = index % 8;
                if ((index / 8) % 2 == 1)
                {
                    surfaceCase = 7 - surfaceCase;
                }
                variant = CloudComparisonVariant.HybridA;
                view = CloudComparisonView.Full;
                savedQuality.SetStabilityPreset(true);
                int[] presets = { 0, 0, 0, 0, 0, 1, 3, 4 };
                savedQuality.SetSurfacePreset(presets[surfaceCase]);
                savedQuality.ownSkyBackground = surfaceCase == 2 || surfaceCase >= 4;
                GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = surfaceCase != 0;
                GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = 0.5f;
                string[] names = { "Off-NativeSky", "Off-NativeBudget", "Off-OwnSky", "A-Legacy50-NativeBudget",
                    "A-Legacy50-OwnSky", "A-Resolution75-OwnSky", "A-Exterior75-OwnSky", "A-Exterior100-OwnSky" };
                mode = names[surfaceCase];
                if (surfaceCase <= 2)
                {
                    variant = CloudComparisonVariant.SurfaceB;
                    view = CloudComparisonView.Off;
                }
                return;
            }
            if (motionBenchmark)
            {
                int motionSelection = index % 4;
                if ((index / 4) % 2 == 1)
                {
                    motionSelection = 3 - motionSelection;
                }
                variant = CloudComparisonVariant.HybridA;
                string prefix = "A-";
                if (motionSelection >= 2)
                {
                    variant = CloudComparisonVariant.SurfaceB;
                    prefix = "B-";
                }
                bool current = motionSelection % 2 == 1;
                savedQuality.SetStabilityPreset(true);
                savedQuality.centralDifferenceNormals = current;
                savedQuality.blendOverlapLighting = current;
                mode = prefix + "Baseline9cc";
                if (current)
                {
                    mode = prefix + "Current";
                }
                view = CloudComparisonView.Full;
                return;
            }
            if (lightingBenchmark)
            {
                ConfigureLightingRun(index, out variant, out view, out mode);
                return;
            }
            int selection = index % 7;
            if ((index / 7) % 2 == 1)
            {
                selection = 6 - selection;
            }
            variant = CloudComparisonVariant.HybridA;
            view = CloudComparisonView.Full;
            mode = "A-Full";
            if (selection == 0)
            {
                variant = CloudComparisonVariant.SurfaceB;
                view = CloudComparisonView.Off;
                mode = "Off";
            }
            else if (selection == 1)
            {
                view = CloudComparisonView.SurfaceOnly;
                mode = "A-Surface";
            }
            else if (selection == 2)
            {
                view = CloudComparisonView.SurfaceAndVolume;
                mode = "A-Local-Frozen";
            }
            else if (selection == 4)
            {
                variant = CloudComparisonVariant.SurfaceB;
                view = CloudComparisonView.SurfaceOnly;
                mode = "B-Surface";
            }
            else if (selection == 5)
            {
                variant = CloudComparisonVariant.SurfaceB;
                mode = "B-Full";
            }
            else if (selection == 6)
            {
                view = CloudComparisonView.Reference;
                mode = "Reference";
            }
        }

        /// <summary>같은 바이너리에서 계획/실제 수 dispatch/분할 임계값/법선 필터를 정순·역순으로 분리합니다.</summary>
        private void ConfigureGeometryRun(int index, out CloudComparisonVariant variant, out CloudComparisonView view, out string mode)
        {
            // 각 반복은 같은 빈 캐시에서 출발합니다. 직전 모드의 상주 메시로 준비 시간을 숨기지 않습니다.
            GetComponent<CloudHybridSwitch>().Hybrid.ReleaseRenderer();
            if (oceanStabilityBenchmark)
            {
                ConfigureOceanStabilityRun(index, out variant, out view, out mode);
                return;
            }
            if (displacementBenchmark)
            {
                ConfigureDisplacementRun(index, out variant, out view, out mode);
                return;
            }
            int selected = index % 7;
            if ((index / 7) % 2 == 1)
            {
                selected = 6 - selected;
            }
            savedQuality.SetStabilityPreset(true);
            savedQuality.SetSurfacePreset(3);
            savedQuality.SetOptimizationPreset(true);
            savedQuality.SetSurfaceGraphicsPreset(true);
            savedQuality.SetGeometryPreset(UnityEngine.Mathf.Min(4, selected));
            savedQuality.geometryErrorPixels = 1f;
            if (selected == 3)
            {
                savedQuality.geometryErrorPixels = 2f;
            }
            if (selected == 4)
            {
                savedQuality.curvatureFilteredNormals = false;
            }
            if (selected == 6)
            {
                savedQuality.geometryErrorPixels = 0.5f;
            }
            savedQuality.ownSkyBackground = true;
            GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = true;
            GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = 0.5f;
            string[] names = { "Geometry-Smooth75", "Geometry-ScreenLod", "Geometry-Indirect", "Geometry-Adaptive2px",
                "Geometry-Adaptive1px", "Geometry-Filtered1px", "Geometry-FilteredHalfPx" };
            mode = names[selected];
            variant = CloudComparisonVariant.HybridA;
            view = CloudComparisonView.Full;
        }

        /// <summary>동일 빌드에서 기존/안정화 A와 G를 세 번 교차 실행합니다. 캡처나 진단 GPU 버퍼는 켜지 않습니다.</summary>
        private void ConfigureOceanStabilityRun(int index, out CloudComparisonVariant variant,
            out CloudComparisonView view, out string mode)
        {
            int selected = index % 4;
            if ((index / 4) % 2 == 1)
            {
                selected = 3 - selected;
            }
            savedQuality.SetStabilityPreset(true);
            savedQuality.SetSurfacePreset(3);
            savedQuality.SetOptimizationPreset(true);
            savedQuality.SetSurfaceGraphicsPreset(true);
            savedQuality.SetDisplacementStudy(0);
            if (selected >= 2)
            {
                savedQuality.SetDisplacementStudy(3);
                savedQuality.volumeInspiredSurface = true;
                savedQuality.conceptArtPalette = true;
            }
            savedQuality.stableMeshStreaming = selected % 2 == 1;
            savedQuality.oceanLodMorph = savedQuality.stableMeshStreaming;
            savedQuality.useStreamingTimeOverride = false;
            savedQuality.ownSkyBackground = true;
            GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = true;
            GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = 0.5f;
            string[] names = { "Ocean-A-Before", "Ocean-A-Stable", "Ocean-G-Before", "Ocean-G-Stable" };
            mode = names[selected];
            variant = CloudComparisonVariant.HybridA;
            view = CloudComparisonView.Full;
        }

        /// <summary>동일 바이너리에서 A/B/C/D와 두께 조명/컨셉 색을 3회 교차 비교합니다.</summary>
        private void ConfigureDisplacementRun(int index, out CloudComparisonVariant variant, out CloudComparisonView view, out string mode)
        {
            int selected = index % 7;
            if ((index / 7) % 2 == 1)
            {
                selected = 6 - selected;
            }
            savedQuality.SetStabilityPreset(true);
            savedQuality.SetSurfacePreset(3);
            savedQuality.SetOptimizationPreset(true);
            savedQuality.SetSurfaceGraphicsPreset(true);
            savedQuality.SetDisplacementStudy(UnityEngine.Mathf.Min(selected, 3));
            if (selected >= 4)
            {
                int geometry = 2;
                if (selected == 6)
                {
                    geometry = 3;
                }
                savedQuality.SetDisplacementStudy(geometry);
                savedQuality.volumeInspiredSurface = true;
                savedQuality.conceptArtPalette = selected >= 5;
            }
            savedQuality.ownSkyBackground = true;
            GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = true;
            GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = 0.5f;
            string[] names = { "Displacement-A", "Displacement-B", "Displacement-C", "Displacement-D", "Displacement-E-Light", "Displacement-F-Art", "Displacement-G-Combined" };
            mode = names[selected];
            variant = CloudComparisonVariant.HybridA;
            view = CloudComparisonView.Full;
        }

        /// <summary>압축·정점 조명·LOD 안정화를 같은 Player의 정순/역순으로 분리합니다. 그래픽 보정은 포함하지 않습니다.</summary>
        private void ConfigureProposalRun(int index, out CloudComparisonVariant variant,
            out CloudComparisonView view, out string mode)
        {
            int selected = index % 6;
            if ((index / 6) % 2 == 1)
            {
                selected = 5 - selected;
            }
            savedQuality.SetStabilityPreset(true);
            savedQuality.SetSurfacePreset(3);
            savedQuality.SetOptimizationPreset(false);
            savedQuality.SetSurfaceGraphicsPreset(false);
            savedQuality.ownSkyBackground = true;
            savedQuality.packedMesh = selected >= 1 && selected <= 4;
            savedQuality.vertexMacroOcclusion = selected >= 2 && selected <= 4;
            savedQuality.lodHysteresis = selected >= 3 && selected <= 4;
            if (selected == 4)
            {
                savedQuality.SetSurfacePreset(4);
            }
            GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = true;
            GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = 0.5f;
            string[] names = { "Proposal-Baseline72", "Proposal-Packed36", "Proposal-VertexShadow", "Proposal-Optimized75",
                "Proposal-Optimized100", "Proposal-Off" };
            mode = names[selected];
            variant = CloudComparisonVariant.HybridA;
            view = CloudComparisonView.Full;
            if (selected == 5)
            {
                variant = CloudComparisonVariant.SurfaceB;
                view = CloudComparisonView.Off;
            }
        }

        /// <summary>동일 빌드에서 최적화와 교차점·법선 보강의 개별 효과를 정순/역순으로 비교합니다.</summary>
        private void ConfigureGraphicsRun(int index, out CloudComparisonVariant variant,
            out CloudComparisonView view, out string mode)
        {
            int selected = index % 6;
            if ((index / 6) % 2 == 1)
            {
                selected = 5 - selected;
            }
            savedQuality.SetStabilityPreset(true);
            savedQuality.SetSurfacePreset(3);
            savedQuality.SetOptimizationPreset(selected != 0);
            savedQuality.SetSurfaceGraphicsPreset(false);
            savedQuality.ownSkyBackground = true;
            if (selected == 2 || selected == 4 || selected == 5)
            {
                savedQuality.rootRefinementSteps = 2;
            }
            if (selected == 3 || selected == 4 || selected == 5)
            {
                savedQuality.normalDetailWeight = 0.5f;
            }
            if (selected == 5)
            {
                savedQuality.SetSurfacePreset(4);
            }
            GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = true;
            GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = 0.5f;
            string[] names = { "Graphics-Baseline72", "Graphics-Optimized75", "Graphics-RootOnly75", "Graphics-NormalOnly75",
                "Graphics-Smooth75", "Graphics-Smooth100" };
            mode = names[selected];
            variant = CloudComparisonVariant.HybridA;
            view = CloudComparisonView.Full;
        }

        /// <summary>원본·법선 수정만·전체 안정화를 같은 비행에서 정순/역순으로 분리 측정합니다.</summary>
        private void ConfigureLightingRun(int index, out CloudComparisonVariant variant,
            out CloudComparisonView view, out string mode)
        {
            int selection = index % 6;
            if ((index / 6) % 2 == 1)
            {
                selection = 5 - selection;
            }
            variant = CloudComparisonVariant.HybridA;
            string prefix = "A-";
            if (selection >= 3)
            {
                variant = CloudComparisonVariant.SurfaceB;
                prefix = "B-";
            }
            int stage = selection % 3;
            savedQuality.SetStabilityPreset(stage == 2);
            mode = prefix + "Legacy";
            if (stage == 1)
            {
                savedQuality.worldSpaceVolumeLighting = true;
                savedQuality.displacementAwareNormals = true;
                mode = prefix + "Normals";
            }
            else if (stage == 2)
            {
                mode = prefix + "Stable";
            }
            view = CloudComparisonView.Full;
        }

        /// <summary>CLI 종료와 Play 중단에서 진단이 바꾼 품질 입력까지 복구합니다.</summary>
        protected override void Restore()
        {
            base.Restore();
            if (savedQuality != null)
            {
                if (!string.IsNullOrEmpty(savedSurfaceQuality))
                {
                    UnityEngine.JsonUtility.FromJsonOverwrite(savedSurfaceQuality, savedQuality);
                    GetComponent<CloudTimeOfDayController>().budgetSkyEnvironment = savedSkyBudget;
                    GetComponent<CloudTimeOfDayController>().skyEnvironmentInterval = savedSkyInterval;
                }
                savedQuality.worldSpaceVolumeLighting = savedWorldNormal;
                savedQuality.displacementAwareNormals = savedDisplacedNormal;
                savedQuality.macroLighting = savedMacroLighting;
                savedQuality.lobeSilhouetteDither = savedDither;
                savedQuality.fixedLobeSegments = savedSegments;
                savedQuality.centralDifferenceNormals = savedCentral;
                savedQuality.blendOverlapLighting = savedOverlap;
            }
        }
    }
}
