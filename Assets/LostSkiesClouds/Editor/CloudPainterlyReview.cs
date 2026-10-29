using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>실제 HDRP 화면과 선형 L/T를 함께 검사하는 오프라인 화질 비교입니다. 성능 수치로 쓰지 않습니다.</summary>
    public static class CloudPainterlyReview
    {
        [Serializable]
        public sealed class Shot
        {
            public string name;
            public string image;
            public bool finite;
            public int cloudPixels;
            public int triangles;
            public float transmissionDifference;
            public float radianceDifference;
            public CloudMeshDiagnostic[] meshes;
        }

        [Serializable]
        public sealed class Report
        {
            public string createdUtc;
            public string scope = "Sculpted formation and painterly exterior. Editor D3D12, 1280x720. Offline GPU readback; not a Player performance benchmark.";
            public bool passed;
            public bool completed;
            public string error;
            public float frozenRepeatDifference;
            public CloudGeometryProbe geometryProbe;
            public List<Shot> shots = new List<Shot>();
        }

        public static bool Running { get; private set; }

        public static string Status { get; private set; } = "Idle";

        public const string Folder = "Docs/Validation/PainterlyStudy/SculptedReview";

        private static readonly string[] Names = { "Day-Baseline", "Day-Painterly", "Sunset-Baseline", "Sunset-Painterly",
            "Night-Baseline", "Night-Painterly", "Orbit-30", "Orbit-120", "Orbit-280", "Above", "Below", "Day-Repeat", "Original-Shape" };

        private static CloudPainterlyStudy study;

        private static Camera camera;

        private static RenderTexture target;

        private static RenderTexture previousTarget;

        private static string previousStudy;

        private static Report report;

        private static Color[] baseline;

        private static Color[] firstPainterly;

        private static int index;

        private static int warm;

        private static double started;

        private static bool previousBackground;

        /// <summary>사용자의 연구 설정을 보관하고 같은 포즈의 기준/회화풍·회전·하부 비교를 예약합니다.</summary>
        public static string Begin()
        {
            if (!Application.isPlaying || Running)
            {
                throw new InvalidOperationException("Start the single cloud scene in Play before review.");
            }
            study = UnityEngine.Object.FindAnyObjectByType<CloudPainterlyStudy>();
            if (study == null)
            {
                throw new InvalidOperationException("Open CloudPainterlyStudy first.");
            }
            camera = study.studyCamera;
            previousStudy = JsonUtility.ToJson(study);
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            previousTarget = camera.targetTexture;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGBHalf);
            target.name = "Painterly offline review";
            target.Create();
            camera.targetTexture = target;
            report = new Report();
            report.createdUtc = DateTime.UtcNow.ToString("O");
            Directory.CreateDirectory(Folder);
            index = 0;
            Running = true;
            Configure();
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += PlayChanged;
            return Folder;
        }

        /// <summary>시드·분포·변위·바람을 유지하고 명암과 카메라만 바꿉니다.</summary>
        private static void Configure()
        {
            study.orbit = false;
            study.showControls = false;
            study.lightPreset = 0;
            study.painterly = true;
            study.sculpted = true;
            study.azimuth = 155f;
            study.elevation = 8f;
            study.distance = 12500f;
            if (index < 6)
            {
                study.lightPreset = index / 2;
                study.painterly = index % 2 == 1;
            }
            else if (index == 6)
            {
                study.azimuth = 30f;
            }
            else if (index == 7)
            {
                study.azimuth = 120f;
            }
            else if (index == 8)
            {
                study.azimuth = 280f;
            }
            else if (index == 9)
            {
                study.elevation = 45f;
            }
            else if (index == 10)
            {
                study.elevation = -30f;
            }
            else if (index == 12)
            {
                study.sculpted = false;
            }
            study.ApplyPose();
            warm = 0;
            started = EditorApplication.timeSinceStartup;
        }

        /// <summary>GPU 생성과 실제 표시가 완료된 뒤 캡처하며 프록시를 성공 이미지로 채택하지 않습니다.</summary>
        private static void Tick()
        {
            try
            {
                if (!Application.isPlaying)
                {
                    throw new InvalidOperationException("Play stopped during review.");
                }
                camera.Render();
                CloudHybridPass hybrid = study.routing.Hybrid;
                warm++;
                Status = Names[index] + " / " + hybrid.Status;
                if (hybrid.Failures > 0)
                {
                    throw new InvalidOperationException(Status);
                }
                if (warm < 20 || hybrid.Pending > 0 || hybrid.Missing > 0 || !MeshReady(hybrid))
                {
                    if (EditorApplication.timeSinceStartup - started > 90)
                    {
                        throw new TimeoutException(Status);
                    }
                    return;
                }
                Capture();
                index++;
                if (index >= Names.Length)
                {
                    report.completed = true;
                    report.passed = report.frozenRepeatDifference <= 0.0001f
                        && report.geometryProbe != null && report.geometryProbe.finiteAndDeterministic;
                    foreach (Shot shot in report.shots)
                    {
                        report.passed &= shot.finite && shot.cloudPixels > 1000 && shot.triangles > 0
                            && shot.transmissionDifference <= 0.0001f;
                    }
                    Finish();
                    return;
                }
                Configure();
            }
            catch (Exception exception)
            {
                report.error = exception.ToString();
                Finish();
                Debug.LogException(exception);
            }
        }

        /// <summary>초기 16→32→64 승격과 비동기 GPU 개수 수신을 모두 기다립니다.</summary>
        private static bool MeshReady(CloudHybridPass hybrid)
        {
            CloudMeshDiagnostic[] meshes = hybrid.ReadMeshDiagnostics();
            if (meshes.Length != 1)
            {
                return false;
            }
            CloudMeshDiagnostic mesh = meshes[0];
            return !mesh.proxy && mesh.countsAvailable
                && mesh.displayedGrid == hybrid.quality.GridForDistance(0f) && mesh.triangleCount > 0;
        }

        /// <summary>실제 선형 방사량·투과율을 검사하며 스타일 전환이 밀도를 바꾸지 않는지 대조합니다.</summary>
        private static void Capture()
        {
            CloudHybridPass hybrid = study.routing.Hybrid;
            Shot shot = new Shot();
            shot.name = Names[index];
            shot.image = shot.name + ".png";
            shot.meshes = hybrid.ReadMeshDiagnostics();
            foreach (CloudMeshDiagnostic mesh in shot.meshes)
            {
                if (mesh.proxy || !mesh.countsAvailable || mesh.displayedGrid != hybrid.quality.GridForDistance(0f))
                {
                    throw new InvalidOperationException("The selected study mesh must be ready before capture.");
                }
                shot.triangles += (int)mesh.triangleCount;
            }
            CloudDisplayCapture.Save(target, Path.Combine(Folder, shot.image));
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(hybrid.LastOutput, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            if (request.hasError)
            {
                throw new InvalidOperationException("Painterly GPU readback failed.");
            }
            Color[] pixels = request.GetData<Color>().ToArray();
            shot.finite = true;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color value = pixels[i];
                for (int channel = 0; channel < 4; channel++)
                {
                    shot.finite &= !float.IsNaN(value[channel]) && !float.IsInfinity(value[channel]);
                }
                if (value.a < 0.5f)
                {
                    shot.cloudPixels++;
                }
                if (index < 6 && index % 2 == 1)
                {
                    shot.transmissionDifference = Mathf.Max(shot.transmissionDifference, Mathf.Abs(value.a - baseline[i].a));
                    shot.radianceDifference = Mathf.Max(shot.radianceDifference,
                        Mathf.Max(Mathf.Abs(value.r - baseline[i].r), Mathf.Abs(value.b - baseline[i].b)));
                }
                if (index == 11)
                {
                    for (int channel = 0; channel < 4; channel++)
                    {
                        report.frozenRepeatDifference = Mathf.Max(report.frozenRepeatDifference,
                            Mathf.Abs(value[channel] - firstPainterly[i][channel]));
                    }
                }
            }
            if (index < 6 && index % 2 == 0)
            {
                baseline = pixels;
            }
            if (index == 1)
            {
                firstPainterly = pixels;
                report.geometryProbe = hybrid.ProbeGeometry(new Vector3Int(0, -1, 1));
            }
            if (index < 6 && index % 2 == 1 && shot.radianceDifference < 0.001f)
            {
                throw new InvalidOperationException("The painterly switch did not change visible radiance.");
            }
            report.shots.Add(shot);
        }

        /// <summary>사용자가 Play를 멈춰도 설정·임시 렌더 타깃·이벤트를 같은 경로로 복구합니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (Running && state == PlayModeStateChange.ExitingPlayMode)
            {
                report.error = "Cancelled by Play exit";
                Finish();
            }
        }

        /// <summary>성공과 실패 모두 JSON 증거를 남기고 연구 씬의 원래 조작 상태를 복원합니다.</summary>
        private static void Finish()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= PlayChanged;
            File.WriteAllText(Path.Combine(Folder, "Report.json"), JsonUtility.ToJson(report, true));
            if (study != null)
            {
                JsonUtility.FromJsonOverwrite(previousStudy, study);
                study.ApplyPose();
            }
            if (camera != null)
            {
                camera.targetTexture = previousTarget;
            }
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
            baseline = null;
            firstPainterly = null;
            Application.runInBackground = previousBackground;
            Running = false;
            Status = "Completed: " + report.passed + " / " + Folder;
        }
    }
}
