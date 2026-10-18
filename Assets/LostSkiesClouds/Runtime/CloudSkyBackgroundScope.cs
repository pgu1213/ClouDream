using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LostSkies
{
    /// <summary>가시 물리 하늘만 생략하고 기존 ArtSky가 배경을 채웁니다. 환경 큐브맵과 광원은 유지합니다.</summary>
    internal sealed class CloudSkyBackgroundScope : IDisposable
    {
        private static readonly HashSet<HDAdditionalCameraData> owners = new HashSet<HDAdditionalCameraData>();

        private readonly Dictionary<HDAdditionalCameraData, HDAdditionalCameraData.ClearColorMode> originals
            = new Dictionary<HDAdditionalCameraData, HDAdditionalCameraData.ClearColorMode>();

        private readonly CloudHybridSwitch routing;

        /// <summary>패스가 실행되는 시점의 실제 카메라 설정 소유권을 계측합니다.</summary>
        public static bool Owns(HDAdditionalCameraData data)
        {
            return data != null && owners.Contains(data);
        }

        /// <summary>HDRP 카메라 준비 이전에만 설정을 바꾸고 같은 렌더 문맥 종료에서 복원합니다.</summary>
        public CloudSkyBackgroundScope(CloudHybridSwitch routing)
        {
            this.routing = routing;
            RenderPipelineManager.beginContextRendering += Begin;
            RenderPipelineManager.endContextRendering += End;
        }

        /// <summary>지원하는 실제 하이브리드 경로가 준비된 Game 카메라만 일시적으로 소유합니다.</summary>
        private void Begin(ScriptableRenderContext context, List<Camera> cameras)
        {
            Restore();
            if (!Application.isPlaying || routing == null || !routing.useHybrid || routing.Hybrid == null
                || !routing.Hybrid.CanOwnSkyBackground)
            {
                return;
            }
            foreach (Camera camera in cameras)
            {
                if (camera == null || camera.cameraType != CameraType.Game || camera.orthographic)
                {
                    continue;
                }
                HDAdditionalCameraData data;
                if (!camera.TryGetComponent(out data) || !CanRenderBackground(camera, data) || !owners.Add(data))
                {
                    continue;
                }
                originals.Add(data, data.clearColorMode);
                data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            }
        }

        /// <summary>비교용 전역 패스를 실제로 볼 수 있는 카메라만 최적화합니다. 로컬 볼륨은 원래 하늘을 유지합니다.</summary>
        private bool CanRenderBackground(Camera camera, HDAdditionalCameraData data)
        {
            CustomPassVolume volume = routing.GetComponent<CustomPassVolume>();
            if (volume == null || !volume.isActiveAndEnabled || !routing.Hybrid.enabled
                || !routing.Hybrid.CanOwnSkyForCamera(camera))
            {
                return false;
            }
            if (volume.targetCamera != null)
            {
                if (volume.targetCamera != camera)
                {
                    return false;
                }
            }
            else if (!volume.isGlobal || (data.volumeLayerMask & (1 << volume.gameObject.layer)) == 0)
            {
                return false;
            }
            if (data.customRenderingSettings
                && data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass]
                && !data.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.CustomPass))
            {
                return false;
            }
            return true;
        }

        /// <summary>카메라 에셋/씬의 설정을 렌더 뒤에 그대로 되돌립니다.</summary>
        private void End(ScriptableRenderContext context, List<Camera> cameras)
        {
            Restore();
        }

        /// <summary>다른 소유자가 설정을 다시 바꿨다면 덮어쓰지 않습니다. 비활성화·예외 뒤에도 호출할 수 있습니다.</summary>
        private void Restore()
        {
            foreach (KeyValuePair<HDAdditionalCameraData, HDAdditionalCameraData.ClearColorMode> pair in originals)
            {
                if (pair.Key != null && pair.Key.clearColorMode == HDAdditionalCameraData.ClearColorMode.Color)
                {
                    pair.Key.clearColorMode = pair.Value;
                }
                owners.Remove(pair.Key);
            }
            originals.Clear();
        }

        /// <summary>패스 연결 해제와 Play 종료에서 이벤트·카메라 설정 소유권을 함께 해제합니다.</summary>
        public void Dispose()
        {
            RenderPipelineManager.beginContextRendering -= Begin;
            RenderPipelineManager.endContextRendering -= End;
            Restore();
        }
    }
}
