using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>원본 메시·원본 거리장·생성 구름을 같은 시점으로 비교하고 카메라와 태양을 별도로 회전합니다.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class CloudMeshGuidedStudyControls : MonoBehaviour
    {
        public CloudPainterlyStudy study;

        public CloudFormationProfile cloud;

        public CloudFormationProfile guide;

        public GameObject rawGuide;

        public bool orbitCamera;

        public bool rotateSun;

        public bool showControls = true;

        public string title = "MESH GUIDED CLOUD / 3D GROWTH";

        public string guideLabel = "Guide volume";

        public string cloudLabel = "Grown cloud";

        [Range(0, 2)] public int view = 2;

        // 비교 캡처만 다른 불변 형상을 빌립니다. 원래 연구 컴포넌트의 Play 복사본은 수정하지 않습니다.
        [System.NonSerialized] public CloudFormationProfile previewFormation;

        /// <summary>저장한 비교 모드를 시작할 때 반영합니다.</summary>
        private void Start()
        {
            ApplyView();
        }

        /// <summary>두 회전 입력을 분리해 조명 변화와 실루엣 시차를 독립적으로 관찰합니다.</summary>
        private void LateUpdate()
        {
            if (study == null)
            {
                return;
            }
            study.orbit = false;
            if (orbitCamera)
            {
                study.azimuth = Mathf.Repeat(study.azimuth + Time.unscaledDeltaTime * 8f, 360f);
            }
            if (rotateSun)
            {
                study.studySunAzimuth = Mathf.Repeat(study.studySunAzimuth + Time.unscaledDeltaTime * 14f, 360f);
            }
            ApplyView();
            study.ApplyPose();
        }

        /// <summary>같은 카메라에서 입력 메시·입력 부피·외부 성장 결과를 전환합니다.</summary>
        public void ApplyView()
        {
            if (study == null)
            {
                return;
            }
            study.painted = view == 2;
            study.sculpted = true;
            study.volumeStudy = false;
            if (rawGuide != null)
            {
                rawGuide.SetActive(view == 0);
            }
            if (study.routing != null && study.routing.Hybrid != null)
            {
                study.routing.Hybrid.enabled = view != 0;
                if (study.routing.Reference != null)
                {
                    // 원본 메시 모드는 하이브리드 중지 시 원래 운해 렌더러로 돌아가는 폴백도 숨깁니다.
                    study.routing.Reference.enabled = view != 0;
                }
            }
            if (Application.isPlaying)
            {
                study.ApplyRenderingSettings();
            }
            else if (study.routing != null && study.routing.Hybrid != null && study.routing.Hybrid.quality != null)
            {
                // 편집 모드에는 Play 복사본이 없으므로 저장할 원본 참조를 명시적으로 유지합니다.
                CloudFormationProfile formation = guide;
                if (view == 2)
                {
                    formation = cloud;
                }
                study.routing.Hybrid.quality.formationOverride = formation;
                study.routing.Hybrid.quality.painterlyStyle = study.paintedStyle;
            }
            if (previewFormation != null && study.routing != null && study.routing.Hybrid != null)
            {
                study.routing.Hybrid.quality.formationOverride = previewFormation;
            }
        }

        /// <summary>입력/결과 비교와 움직이는 시점 검토에 필요한 조작만 표시합니다.</summary>
        private void OnGUI()
        {
            if (!showControls || study == null)
            {
                return;
            }
            GUILayout.BeginArea(new Rect(20f, 20f, 370f, 310f), GUI.skin.box);
            GUILayout.Label(title);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Input mesh"))
            {
                view = 0;
            }
            if (GUILayout.Button(guideLabel))
            {
                view = 1;
            }
            if (GUILayout.Button(cloudLabel))
            {
                view = 2;
            }
            GUILayout.EndHorizontal();
            orbitCamera = GUILayout.Toggle(orbitCamera, "Orbit camera / fixed light");
            rotateSun = GUILayout.Toggle(rotateSun, "Rotate sun");
            GUILayout.Label("View direction / height / distance");
            study.azimuth = GUILayout.HorizontalSlider(study.azimuth, 0f, 360f);
            study.elevation = GUILayout.HorizontalSlider(study.elevation, -25f, 45f);
            study.distance = GUILayout.HorizontalSlider(study.distance, 8000f, 20000f);
            GUILayout.Label("Sun direction / height");
            study.studySunAzimuth = GUILayout.HorizontalSlider(study.studySunAzimuth, 0f, 360f);
            study.studySunElevation = GUILayout.HorizontalSlider(study.studySunElevation, 8f, 80f);
            GUILayout.EndArea();
        }

        /// <summary>비교 조작을 제거할 때 구름 패스가 꺼진 채 남지 않게 합니다.</summary>
        private void OnDisable()
        {
            if (study != null && study.routing != null && study.routing.Hybrid != null)
            {
                study.routing.Hybrid.enabled = true;
                if (study.routing.Reference != null)
                {
                    study.routing.Reference.enabled = true;
                }
            }
        }
    }
}
