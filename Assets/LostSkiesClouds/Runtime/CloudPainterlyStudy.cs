using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>단일 구름의 고정 환경과 회전 비교를 공급합니다. 실제 게임 날씨 시스템과 독립적입니다.</summary>
    public sealed class CloudPainterlyStudy : CloudEnvironmentSource
    {
        public Camera studyCamera;

        public CloudHybridSwitch routing;

        public CloudPainterlyStyleProfile style;

        public CloudFormationProfile formation;

        public CloudFormationProfile paintedFormation;

        public CloudPainterlyStyleProfile paintedStyle;

        public Shader volumeShader;

        public Shader originalComposite;

        public bool painted;

        public bool volumeStudy;

        public bool sculpted = true;

        public Vector3 center;

        public Vector3 lookOffset;

        [Range(0f, 360f)] public float azimuth = 155f;

        [Range(-45f, 60f)] public float elevation = 8f;

        [Range(7000f, 24000f)] public float distance = 12500f;

        [Range(0, 2)] public int lightPreset;

        [Range(0f, 360f)] public float studySunAzimuth = 105f;

        [Range(0f, 90f)] public float studySunElevation = 32f;

        public bool painterly = true;

        public bool referenceSky;

        public Color referenceSkyTop = new Color(0.40f, 0.55f, 0.70f);

        public Color referenceSkyHorizon = new Color(0.72f, 0.84f, 0.91f);

        public Color referenceSkyLower = new Color(0.13f, 0.23f, 0.36f);

        public bool orbit;

        public bool showControls = true;

        private CloudPainterlyStyleProfile runtimeStyle;

        private CloudFormationProfile runtimeFormation;

        private CloudFormationProfile runtimePaintedFormation;

        private CloudPainterlyStyleProfile runtimePaintedStyle;

        private bool previousVolume;

        /// <summary>Play 조작이 저장된 스타일 에셋을 수정하지 않도록 소유 복사본을 연결합니다.</summary>
        private void OnEnable()
        {
            if (!Application.isPlaying || routing == null || style == null || !routing.Connect())
            {
                return;
            }
            runtimeStyle = Instantiate(style);
            runtimeStyle.name = style.name + " (Study Play copy)";
            runtimeStyle.hideFlags = HideFlags.HideAndDontSave;
            routing.Hybrid.quality.painterlyStyle = runtimeStyle;
            if (formation != null)
            {
                runtimeFormation = Instantiate(formation);
                runtimeFormation.name = formation.name + " (Study Play copy)";
                runtimeFormation.hideFlags = HideFlags.HideAndDontSave;
            }
            if (paintedFormation != null)
            {
                runtimePaintedFormation = Instantiate(paintedFormation);
                runtimePaintedFormation.hideFlags = HideFlags.HideAndDontSave;
            }
            if (paintedStyle != null)
            {
                runtimePaintedStyle = Instantiate(paintedStyle);
                runtimePaintedStyle.hideFlags = HideFlags.HideAndDontSave;
            }
            previousVolume = false;
            ApplyPose();
        }

        /// <summary>회전만 변경하며 조명·시드·바람은 고정해 화면에 붙는 질감이 있는지 확인합니다.</summary>
        private void LateUpdate()
        {
            if (orbit)
            {
                azimuth = Mathf.Repeat(azimuth + Time.unscaledDeltaTime * 9f, 360f);
            }
            ApplyRenderingSettings();
            ApplyPose();
        }

        /// <summary>수동 카메라 렌더도 다음 게임 프레임을 기다리지 않고 같은 표현 설정을 적용합니다.</summary>
        public void ApplyRenderingSettings()
        {
            CloudPainterlyStyleProfile activeStyle = runtimeStyle;
            if (painted && runtimePaintedStyle != null)
            {
                activeStyle = runtimePaintedStyle;
            }
            if (activeStyle != null)
            {
                activeStyle.amount = 0f;
                if (painterly)
                {
                    activeStyle.amount = 1f;
                }
            }
            if (routing != null && routing.Hybrid != null && routing.Hybrid.quality != null)
            {
                routing.Hybrid.quality.formationOverride = null;
                if (sculpted && runtimeFormation != null)
                {
                    routing.Hybrid.quality.formationOverride = runtimeFormation;
                }
                if (sculpted && painted && runtimePaintedFormation != null)
                {
                    routing.Hybrid.quality.formationOverride = runtimePaintedFormation;
                }
                CloudHybridQualityProfile quality = routing.Hybrid.quality;
                quality.painterlyStyle = activeStyle;
                quality.studyGrid = CloudHybridQualityProfile.StudyMeshGrid.Grid96;
                quality.rootRefinementSteps = 2;
                if (painted)
                {
                    quality.studyGrid = CloudHybridQualityProfile.StudyMeshGrid.Grid192;
                    quality.rootRefinementSteps = 0;
                }
                bool useVolume = painted && volumeStudy && volumeShader != null;
                if (useVolume != previousVolume)
                {
                    routing.Hybrid.ReleaseRenderer();
                    routing.Hybrid.compositeShader = originalComposite;
                    if (useVolume)
                    {
                        routing.Hybrid.compositeShader = volumeShader;
                    }
                    previousVolume = useVolume;
                }
                quality.surfaceExterior = !useVolume;
                quality.volumeNear = 1000f;
                quality.volumeFar = 2000f;
                if (useVolume)
                {
                    // 비교용 볼륨은 표면 전환 가중치에 가려지지 않도록 전체 연구 시점 범위를 덮습니다.
                    quality.volumeNear = 200000f;
                    quality.volumeFar = 300000f;
                    quality.primarySamples = 96;
                }
            }
        }

        /// <summary>외부 검증도 UI와 같은 카메라 배치를 사용합니다.</summary>
        public void ApplyPose()
        {
            if (studyCamera == null)
            {
                return;
            }
            Vector3 offset = Quaternion.Euler(elevation, azimuth, 0f) * Vector3.back * distance;
            Vector3 target = center + lookOffset;
            studyCamera.transform.position = target + offset;
            studyCamera.transform.LookAt(target);
        }

        /// <summary>공통 환경 공급 계약으로 고정된 낮·석양·밤을 반환합니다. 날씨나 분포를 변경하지 않습니다.</summary>
        public override CloudEnvironment Evaluate(Vector3 worldPosition)
        {
            CloudEnvironment environment = CloudEnvironment.ClearDay();
            CloudLightingState lighting = CloudLightingState.ConceptDay();
            if (lightPreset == 1)
            {
                lighting = CloudLightingState.ConceptSunset();
            }
            else if (lightPreset == 2)
            {
                lighting = CloudLightingState.MoonlitNight();
            }
            if (lightPreset == 0)
            {
                lighting.skyTopColor = new Color(0.15f, 0.32f, 0.56f);
                lighting.skyHorizonColor = new Color(0.44f, 0.64f, 0.78f);
                lighting.skyLowerColor = new Color(0.25f, 0.43f, 0.64f);
                if (referenceSky)
                {
                    // The separate study can use the reference's desaturated sky and dark lower horizon.
                    lighting.skyTopColor = referenceSkyTop;
                    lighting.skyHorizonColor = referenceSkyHorizon;
                    lighting.skyLowerColor = referenceSkyLower;
                }
                lighting.sunAzimuth = studySunAzimuth;
                lighting.sunElevation = studySunElevation;
                lighting.atmosphereAzimuth = lighting.sunAzimuth;
                lighting.atmosphereElevation = lighting.sunElevation;
            }
            lighting.aerialStrength = 0.08f;
            lighting.celestialDiskIntensity = 0f;
            lighting.skyGlowStrength = 0f;
            environment.lighting = lighting;
            environment.brightness = 1.4f;
            return environment;
        }

        /// <summary>같은 포즈의 기준 A와 새 표면을 즉시 비교하고 여러 방향·광원을 검사합니다.</summary>
        private void OnGUI()
        {
            if (!showControls)
            {
                return;
            }
            GUILayout.BeginArea(new Rect(20f, 20f, 330f, 350f), GUI.skin.box);
            GUILayout.Label("CLOUD / SURFACE STUDY");
            GUILayout.Label("One cloud · 3D formation · frozen wind");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Hybrid A"))
            {
                painterly = false;
            }
            if (GUILayout.Button("Painterly"))
            {
                painterly = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Original shape"))
            {
                sculpted = false;
                painted = false;
            }
            if (GUILayout.Button("Sculpted shape"))
            {
                sculpted = true;
                painted = false;
            }
            if (GUILayout.Button("Puff coat"))
            {
                sculpted = true;
                painted = true;
            }
            GUILayout.EndHorizontal();
            volumeStudy = GUILayout.Toggle(volumeStudy, "Volume comparison");
            if (painted && sculpted && runtimePaintedStyle != null)
            {
                runtimePaintedStyle.cottonBoundary = GUILayout.Toggle(runtimePaintedStyle.cottonBoundary, "Soft cloud boundary");
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Day"))
            {
                lightPreset = 0;
            }
            if (GUILayout.Button("Sunset"))
            {
                lightPreset = 1;
            }
            if (GUILayout.Button("Night"))
            {
                lightPreset = 2;
            }
            GUILayout.EndHorizontal();
            orbit = GUILayout.Toggle(orbit, "Orbit camera");
            GUILayout.Label("Azimuth / elevation");
            azimuth = GUILayout.HorizontalSlider(azimuth, 0f, 360f);
            elevation = GUILayout.HorizontalSlider(elevation, -35f, 55f);
            distance = GUILayout.HorizontalSlider(distance, 7000f, 24000f);
            string mode = "Hybrid A";
            if (painterly)
            {
                mode = "Painterly";
            }
            string appearance = "exterior surface";
            if (painted && sculpted && runtimePaintedStyle != null && runtimePaintedStyle.UsesCottonBoundary)
            {
                appearance = "soft cloud";
            }
            GUILayout.Label(mode + " · " + appearance);
            if (routing.Hybrid.Pending > 0)
            {
                GUILayout.Label("Preparing cloud...");
            }
            GUILayout.EndArea();
        }

        /// <summary>Play 복사본을 해제하고 편집용 참조를 복구합니다.</summary>
        private void OnDisable()
        {
            if (previousVolume && routing != null && routing.Hybrid != null && originalComposite != null)
            {
                routing.Hybrid.ReleaseRenderer();
                routing.Hybrid.compositeShader = originalComposite;
                previousVolume = false;
            }
            if (runtimeStyle == null)
            {
                return;
            }
            if (routing != null && routing.Hybrid != null && routing.Hybrid.quality != null
                && routing.Hybrid.quality.painterlyStyle == runtimeStyle)
            {
                routing.Hybrid.quality.painterlyStyle = style;
            }
            Destroy(runtimeStyle);
            runtimeStyle = null;
            if (runtimePaintedStyle != null)
            {
                if (routing != null && routing.Hybrid != null && routing.Hybrid.quality != null
                    && routing.Hybrid.quality.painterlyStyle == runtimePaintedStyle)
                {
                    routing.Hybrid.quality.painterlyStyle = paintedStyle;
                }
                Destroy(runtimePaintedStyle);
                runtimePaintedStyle = null;
            }
            if (runtimePaintedFormation != null)
            {
                if (routing != null && routing.Hybrid != null && routing.Hybrid.quality != null
                    && routing.Hybrid.quality.formationOverride == runtimePaintedFormation)
                {
                    routing.Hybrid.quality.formationOverride = paintedFormation;
                }
                Destroy(runtimePaintedFormation);
                runtimePaintedFormation = null;
            }
            if (runtimeFormation != null)
            {
                if (routing != null && routing.Hybrid != null && routing.Hybrid.quality != null
                    && routing.Hybrid.quality.formationOverride == runtimeFormation)
                {
                    routing.Hybrid.quality.formationOverride = formation;
                }
                Destroy(runtimeFormation);
                runtimeFormation = null;
            }
        }
    }
}
