using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>새 연구의 런타임 팔레트 복사본만 조절하고 이전 프리셋은 보존합니다.</summary>
    public sealed class CloudPaintStudyControls : MonoBehaviour
    {
        public CloudMeshGuidedStudyControls controls;

        /// <summary>입체감·경계 붓터치·외곽을 별도로 비교할 수 있는 연구 조작을 표시합니다.</summary>
        private void OnGUI()
        {
            if (controls == null || !controls.showControls || controls.study.routing.Hybrid.quality == null)
            {
                return;
            }
            CloudPainterlyStyleProfile style = controls.study.routing.Hybrid.quality.painterlyStyle;
            if (style == null)
            {
                return;
            }
            GUILayout.BeginArea(new Rect(20, 340, 370, 260), GUI.skin.box);
            GUILayout.Label("PAINT / runtime copy");
            GUILayout.Label("Shading dimensionality " + style.shadingDimensionality.ToString("F2"));
            style.shadingDimensionality = GUILayout.HorizontalSlider(style.shadingDimensionality, 0, 1);
            GUILayout.Label("Self occlusion " + style.paintSelfOcclusion.ToString("F2"));
            style.paintSelfOcclusion = GUILayout.HorizontalSlider(style.paintSelfOcclusion, 0, 1);
            GUILayout.Label("Shading softness " + style.paintSoftness.ToString("F2"));
            style.paintSoftness = GUILayout.HorizontalSlider(style.paintSoftness, 0.015f, 0.25f);
            GUILayout.Label("Terminator brush " + style.terminatorBrushStrength.ToString("F2"));
            style.terminatorBrushStrength = GUILayout.HorizontalSlider(style.terminatorBrushStrength, 0, 0.5f);
            GUILayout.Label("Border coverage " + style.paintBorderIntensity.ToString("F2"));
            style.paintBorderIntensity = GUILayout.HorizontalSlider(style.paintBorderIntensity, 0, 1);
            GUILayout.EndArea();
        }
    }
}
