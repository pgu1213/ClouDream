using ClouDream.Runtime.Strata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LayeredClouds
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class LayeredCloudWorld : MonoBehaviour
    {
        [SerializeField] private bool useLegacyRenderer;
        [Range(0, 2), SerializeField] private float timeOfDay = 1;
        [SerializeField] private int dayTheme;
        [Tooltip("Clear to compare with the baked layered field.")]
        public CloudColumnProfile column;
        [Tooltip("Include the older baked field (~185 MiB) in a vertical-cloud player for runtime switching. Always available in the editor.")]
        public bool includeBakedFallback;
        [System.Serializable]
        public struct Clearing
        {
            public Transform centre;
            [Min(0)] public float radiusMetres;
        }

        [Tooltip("Keep islands and landing areas clear even when wind moves the weather. Up to eight nearby spheres per camera.")]
        public Clearing[] clearings = System.Array.Empty<Clearing>();
        public CloudFieldProfile field;
        public CloudShadingProfile shading;
        public CloudPaletteProfile[] palettes;
        public CloudPaletteProfile[] dayThemes;
        public CloudCapturePoses capturePoses;
        public UpperCirrusLayer cirrus;
        public StylizedAtmosphereController atmosphere;
        public Light directionalLight;
        public CustomPassVolume layeredPassVolume;
        public Volume layeredPostVolume;
        public Behaviour[] legacyComponents;
        public GameObject[] legacyStrata;

        // World-origin shifts can be accumulated here without moving the weather.
        public Vector3 OriginOffsetMetres { get; set; }
        internal Vector3 WindOffset { get; private set; }

        public bool UseLegacyRenderer
        {
            get => useLegacyRenderer;
            set { useLegacyRenderer = value; ApplyMode(); }
        }

        public float TimeOfDay
        {
            get => timeOfDay;
            set { timeOfDay = Mathf.Clamp(value, 0, 2); ApplySun(); }
        }

        public int DayTheme
        {
            get => ClampDayTheme(dayTheme);
            set { dayTheme = ClampDayTheme(value); ApplySun(); }
        }

        private int ClampDayTheme(int value) => Mathf.Clamp(value, 0, Mathf.Max(0, (dayThemes?.Length ?? 0) - 1));

        public void PalettePair(out CloudPaletteProfile a, out CloudPaletteProfile b, out float blend)
        {
            int index = Mathf.Min(Mathf.FloorToInt(timeOfDay), 1);
            a = palettes?.Length == 3 ? palettes[index] : null;
            b = palettes?.Length == 3 ? palettes[index + 1] : null;
            if (index == 0 && dayThemes?.Length > 0 && dayThemes[DayTheme] != null)
                a = dayThemes[DayTheme];
            blend = timeOfDay - index;
        }

        private void OnEnable() => ApplyMode();
        private void Update()
        {
            ApplyMode();
            if (!Application.isPlaying || column == null) return;
            Vector2 velocity = column.windMetresPerSecond;
            WindOffset += new Vector3(velocity.x, 0, velocity.y) * Time.deltaTime;
        }
        private void OnValidate() => dayTheme = DayTheme;

        private void OnDrawGizmosSelected()
        {
            if (useLegacyRenderer || column == null || clearings == null) return;
            var saved = Gizmos.color;
            Gizmos.color = new Color(.25f, .85f, 1f, .75f);
            foreach (var clearing in clearings)
                if (clearing.centre && clearing.radiusMetres > 0)
                    Gizmos.DrawWireSphere(clearing.centre.position, clearing.radiusMetres);
            Gizmos.color = saved;
        }

        public void ApplyMode()
        {
            if (layeredPassVolume == null) return;
            bool layered = !useLegacyRenderer;
            bool changed = layeredPassVolume.enabled != layered;
            foreach (Behaviour component in legacyComponents)
                if (component != null && component.enabled != useLegacyRenderer) component.enabled = useLegacyRenderer;
            foreach (GameObject strata in legacyStrata)
                if (strata != null && strata.activeSelf != useLegacyRenderer) strata.SetActive(useLegacyRenderer);
            layeredPassVolume.enabled = layered;
            if (layeredPostVolume != null) layeredPostVolume.enabled = layered;

            if (layered) ApplySun();
            else if (changed && atmosphere != null) atmosphere.ApplyAll();
        }

        private void ApplySun()
        {
            if (useLegacyRenderer || directionalLight == null) return;
            PalettePair(out var a, out var b, out float blend);
            if (a == null || b == null) return;
            directionalLight.transform.rotation = Quaternion.LookRotation(-Vector3.Slerp(a.SunDirection, b.SunDirection, blend), Vector3.up);
            Color irradiance = Color.Lerp(a.sunRadiance, b.sunRadiance, blend);
            float peak = irradiance.maxColorComponent;
            directionalLight.color = (irradiance / Mathf.Max(peak, .001f)).gamma;
            directionalLight.intensity = peak * 1000f;
        }
    }
}
