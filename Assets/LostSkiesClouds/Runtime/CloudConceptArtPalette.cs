using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>사용자가 제공한 낮·석양·밤 컨셉의 색 역할을 공유 조명 상태 위에 연속 적용합니다.</summary>
    internal static class CloudConceptArtPalette
    {
        /// <summary>시드·날씨·광원 방향·노출을 보존하고 렌더 팔레트만 비교합니다. 색은 sRGB로 바인딩 시 한 번 선형화합니다.</summary>
        public static CloudLightingState Apply(CloudLightingState state)
        {
            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 24f, state.sunElevation));
            float night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, -13f, state.sunElevation));
            state.cloudShadowColor = Blend(new Color(0.36f, 0.40f, 0.61f), new Color(0.38f, 0.68f, 0.76f), new Color(0.12f, 0.20f, 0.50f), day, night);
            state.cloudMidColor = Blend(new Color(0.95f, 0.66f, 0.68f), new Color(0.94f, 0.90f, 0.85f), new Color(0.40f, 0.49f, 0.82f), day, night);
            state.cloudLightColor = Blend(new Color(1.55f, 1.02f, 0.49f), new Color(1.18f, 1.12f, 0.95f), new Color(0.66f, 0.88f, 1.22f), day, night);
            state.skyTopColor = Blend(new Color(0.28f, 0.51f, 0.72f), new Color(0.27f, 0.69f, 0.83f), new Color(0.025f, 0.055f, 0.17f), day, night);
            state.skyHorizonColor = Blend(new Color(1.12f, 0.68f, 0.39f), new Color(0.67f, 0.87f, 0.90f), new Color(0.16f, 0.32f, 0.61f), day, night);
            state.skyLowerColor = Blend(new Color(0.64f, 0.47f, 0.62f), new Color(0.50f, 0.76f, 0.83f), new Color(0.08f, 0.16f, 0.38f), day, night);
            return state;
        }

        /// <summary>석양 중간색을 낮과 밤 양쪽으로 부드럽게 보간합니다.</summary>
        private static Color Blend(Color sunset, Color day, Color night, float dayWeight, float nightWeight)
        {
            return Color.Lerp(Color.Lerp(sunset, day, dayWeight), night, nightWeight);
        }
    }
}
