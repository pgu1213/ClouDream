using UnityEngine;

namespace ClouDream.Runtime.Strata
{
    /// <summary>
    /// Controls the High-Altitude Graphic Cirrus Layer (Stratum 3).
    /// Renders crisp wind-streaked gouache cirrus ribbons high above the cumulus towers
    /// with cool pale-ice fills and warm rose-peach translucency near the sun.
    /// </summary>
    [ExecuteAlways]
    public class UpperCirrusLayer : MonoBehaviour
    {
        [Header("Shader & Optional Painted Texture")]
        [SerializeField] private Shader cirrusShader;
        [SerializeField] private Texture2D cirrusMaskTexture;
        [Range(0f, 1f)]
        [SerializeField] private float useTextureBlend = 1.0f;

        [Header("Cirrus Distribution & Graphic Style")]
        [Range(0.05f, 0.65f)]
        [SerializeField] private float coverage = 0.28f;
        [Range(0.01f, 0.30f)]
        [SerializeField] private float edgeCrispness = 0.22f;
        [Range(0.00005f, 0.003f)]
        [SerializeField] private float worldScale = 0.00062f;
        [Range(1.0f, 8.0f)]
        [SerializeField] private float windStreakStretch = 1.15f;
        [Range(0f, 0.00008f)]
        [SerializeField] private float canopyCurvature = 0.000018f;
        [Range(0f, 1f)]
        [SerializeField] private float opacity = 0.90f;

        private Material _material;

        private static readonly int CirrusMaskTexId = Shader.PropertyToID("_CirrusMaskTex");
        private static readonly int UseCirrusTextureId = Shader.PropertyToID("_UseCirrusTexture");
        private static readonly int CirrusCoverageId = Shader.PropertyToID("_CirrusCoverage");
        private static readonly int CirrusEdgeCrispnessId = Shader.PropertyToID("_CirrusEdgeCrispness");
        private static readonly int CirrusScaleId = Shader.PropertyToID("_CirrusScale");
        private static readonly int CirrusStretchId = Shader.PropertyToID("_CirrusStretch");
        private static readonly int CirrusCurvatureId = Shader.PropertyToID("_CirrusCurvature");
        private static readonly int CirrusOpacityId = Shader.PropertyToID("_CirrusOpacity");

        public Texture2D CirrusMaskTexture
        {
            get => cirrusMaskTexture;
            set => cirrusMaskTexture = value;
        }

        private void OnDisable()
        {
            if (_material != null)
            {
                if (Application.isPlaying) Destroy(_material);
                else DestroyImmediate(_material);
                _material = null;
            }
        }

        public Material GetOrCreateMaterial()
        {
            if (cirrusShader == null)
            {
                cirrusShader = Shader.Find("ClouDream/Strata/UpperCirrusGraphic");
            }

            if (_material == null && cirrusShader != null)
            {
                _material = new Material(cirrusShader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            if (_material != null)
            {
                if (cirrusMaskTexture != null)
                {
                    _material.SetTexture(CirrusMaskTexId, cirrusMaskTexture);
                }

                _material.SetFloat(UseCirrusTextureId, cirrusMaskTexture != null ? useTextureBlend : 0f);
                _material.SetFloat(CirrusCoverageId, coverage);
                _material.SetFloat(CirrusEdgeCrispnessId, edgeCrispness);
                _material.SetFloat(CirrusScaleId, worldScale);
                _material.SetFloat(CirrusStretchId, windStreakStretch);
                _material.SetFloat(CirrusCurvatureId, canopyCurvature);
                _material.SetFloat(CirrusOpacityId, opacity);
            }

            return _material;
        }
    }
}
