using UnityEngine;

namespace ClouDream.Runtime.Strata
{
    /// <summary>
    /// Controls the Lower Sweeping Cloud-Floor Deck (Stratum 1).
    /// Renders multi-sheet perspective painterly cloud ribbons below the cumulus towers
    /// with warm cream sunlit tops, cerulean-cyan shadow rifts, parallax sub-sheets, and horizon fade.
    /// </summary>
    [ExecuteAlways]
    public class LowerCloudDeckController : MonoBehaviour
    {
        [Header("Shader & Optional Painted Texture")]
        [SerializeField] private Shader deckShader;
        [SerializeField] private Texture2D deckPatternTexture;
        [Range(0f, 1f)]
        [SerializeField] private float useTextureBlend = 1.0f;

        [Header("Lower Deck Sheet Parameters")]
        [Range(0.25f, 0.85f)]
        [SerializeField] private float primaryCoverage = 0.56f;
        [Range(0.0001f, 0.005f)]
        [SerializeField] private float worldScale = 0.00068f;
        [Range(1.0f, 6.0f)]
        [SerializeField] private float windRibbonStretch = 1.25f;
        [Range(0.01f, 0.22f)]
        [SerializeField] private float edgeCrispness = 0.115f;
        [Range(10f, 120f)]
        [SerializeField] private float parallaxSheetSpacing = 38f;
        [Range(0f, 1f)]
        [SerializeField] private float opacity = 0.96f;

        private Material _material;

        private static readonly int DeckPatternTexId = Shader.PropertyToID("_DeckPatternTex");
        private static readonly int UseDeckTextureId = Shader.PropertyToID("_UseDeckTexture");
        private static readonly int DeckCoverageId = Shader.PropertyToID("_DeckCoverage");
        private static readonly int DeckScaleId = Shader.PropertyToID("_DeckScale");
        private static readonly int DeckStretchId = Shader.PropertyToID("_DeckStretch");
        private static readonly int DeckEdgeCrispnessId = Shader.PropertyToID("_DeckEdgeCrispness");
        private static readonly int DeckSheetSpacingId = Shader.PropertyToID("_DeckSheetSpacing");
        private static readonly int DeckOpacityId = Shader.PropertyToID("_DeckOpacity");

        public Texture2D DeckPatternTexture
        {
            get => deckPatternTexture;
            set => deckPatternTexture = value;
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
            if (deckShader == null)
            {
                deckShader = Shader.Find("ClouDream/Strata/LowerCloudFloor");
            }

            if (_material == null && deckShader != null)
            {
                _material = new Material(deckShader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            if (_material != null)
            {
                if (deckPatternTexture != null)
                {
                    _material.SetTexture(DeckPatternTexId, deckPatternTexture);
                }

                _material.SetFloat(UseDeckTextureId, deckPatternTexture != null ? useTextureBlend : 0f);
                _material.SetFloat(DeckCoverageId, primaryCoverage);
                _material.SetFloat(DeckScaleId, worldScale);
                _material.SetFloat(DeckStretchId, windRibbonStretch);
                _material.SetFloat(DeckEdgeCrispnessId, edgeCrispness);
                _material.SetFloat(DeckSheetSpacingId, parallaxSheetSpacing);
                _material.SetFloat(DeckOpacityId, opacity);
            }

            return _material;
        }
    }
}
