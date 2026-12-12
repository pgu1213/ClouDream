using System;
using System.Collections.Generic;
using ClouDream.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.Runtime.Navigation
{
    /// <summary>
    /// Optional density sampler interface implemented by cloud renderers or distribution managers
    /// to report normalized camera immersion inside a cloud volume [0..1].
    /// </summary>
    public interface ICloudInteriorDensitySampler
    {
        float SampleInteriorDensity(Vector3 worldPosition);
    }

    /// <summary>
    /// Modulates HDRP post-processing and global shader uniforms when the flight camera enters
    /// or grazes a cumulus tower interior, preventing harsh near-plane clipping.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CloudInteriorMistController : MonoBehaviour
    {
        private static readonly int ShaderInteriorMistId = Shader.PropertyToID("_ClouDreamInteriorMist");
        private static readonly int ShaderInteriorColorId = Shader.PropertyToID("_ClouDreamInteriorMistColor");
        private static readonly int ShaderInteriorCamPosId = Shader.PropertyToID("_ClouDreamInteriorCamPos");

        [Header("Sampling")]
        [SerializeField] private Transform _cameraTransform;
        [SerializeField, Range(0f, 1f)] private float _manualMistOverride = 0f;
        [SerializeField] private float _fadeInSpeed = 6.5f;
        [SerializeField] private float _fadeOutSpeed = 4.5f;
        [SerializeField, Range(0f, 1f)] private float _maxMistWeight = 0.85f;

        [Header("Mist Look")]
        [SerializeField] private Color _sunlitMistColor = new Color(0.99f, 0.96f, 0.91f, 1f);
        [SerializeField] private Color _shadowMistColor = new Color(0.76f, 0.91f, 0.96f, 1f);
        [SerializeField, Range(0f, 0.6f)] private float _maxVignetteIntensity = 0.24f;
        [SerializeField, Range(0f, 1.5f)] private float _maxExposureBoost = 0.14f;
        [SerializeField, Range(-50f, 0f)] private float _maxContrastSoftening = -14f;

        [Header("Optional HDRP Volume")]
        [SerializeField] private Volume _interiorVolume;
        [SerializeField] private bool _createRuntimeVolumeIfMissing = true;

        private readonly List<ICloudInteriorDensitySampler> _samplers = new List<ICloudInteriorDensitySampler>(4);
        private readonly List<Bounds> _fallbackCloudBounds = new List<Bounds>(64);
        private Func<Vector3, float> _delegateSampler;

        private Vignette _vignette;
        private ColorAdjustments _colorAdjustments;
        private VolumeProfile _runtimeProfile;
        private bool _ownsRuntimeProfile;

        public float RawInteriorDensity { get; private set; }
        public float CurrentMistWeight { get; private set; }

        private void Awake()
        {
            if (_cameraTransform == null)
            {
                _cameraTransform = transform;
            }

            EnsureVolumeSetup();
            ApplyMistState(0f, _sunlitMistColor);
        }

        private void OnEnable()
        {
            EnsureVolumeSetup();
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(ShaderInteriorMistId, 0f);
            if (_interiorVolume != null)
            {
                _interiorVolume.weight = 0f;
            }
        }

        private void OnDestroy()
        {
            if (_ownsRuntimeProfile && _runtimeProfile != null)
            {
                DestroyImmediate(_runtimeProfile);
                _runtimeProfile = null;
            }
        }

        public void RegisterSampler(ICloudInteriorDensitySampler sampler)
        {
            if (sampler != null && !_samplers.Contains(sampler))
            {
                _samplers.Add(sampler);
            }
        }

        public void UnregisterSampler(ICloudInteriorDensitySampler sampler)
        {
            if (sampler != null)
            {
                _samplers.Remove(sampler);
            }
        }

        public void SetDensityDelegate(Func<Vector3, float> densityFunc)
        {
            _delegateSampler = densityFunc;
        }

        public void SetFallbackCloudBounds(IReadOnlyList<Bounds> boundsList)
        {
            _fallbackCloudBounds.Clear();
            if (boundsList == null)
            {
                return;
            }

            for (int i = 0; i < boundsList.Count; i++)
            {
                _fallbackCloudBounds.Add(boundsList[i]);
            }
        }

        private void LateUpdate()
        {
            Vector3 camPos = _cameraTransform != null ? _cameraTransform.position : transform.position;
            float sampled = EvaluateDensity(camPos);
            RawInteriorDensity = Mathf.Clamp01(Mathf.Max(sampled, _manualMistOverride));

            float targetWeight = RawInteriorDensity * _maxMistWeight;
            float speed = targetWeight > CurrentMistWeight ? _fadeInSpeed : _fadeOutSpeed;
            float dt = Application.isPlaying ? Time.unscaledDeltaTime : 0.016f;
            CurrentMistWeight = Mathf.MoveTowards(CurrentMistWeight, targetWeight, speed * dt);

            Color mistColor = Color.Lerp(_shadowMistColor, _sunlitMistColor, 0.65f);
            ApplyMistState(CurrentMistWeight, mistColor, camPos);
        }

        private float EvaluateDensity(Vector3 camPos)
        {
            float maxDensity = 0f;

            if (CloudSystemRegistry.ActiveRenderTelemetry != null)
            {
                CloudRenderTelemetry telemetry = CloudSystemRegistry.ActiveRenderTelemetry.GetRenderTelemetry();
                maxDensity = Mathf.Max(maxDensity, telemetry.interiorMistFactor);
            }

            for (int i = 0; i < _samplers.Count; i++)
            {
                ICloudInteriorDensitySampler sampler = _samplers[i];
                if (sampler != null)
                {
                    maxDensity = Mathf.Max(maxDensity, sampler.SampleInteriorDensity(camPos));
                }
            }

            if (_delegateSampler != null)
            {
                maxDensity = Mathf.Max(maxDensity, _delegateSampler(camPos));
            }

            if (maxDensity <= 0.001f && _fallbackCloudBounds.Count > 0)
            {
                for (int i = 0; i < _fallbackCloudBounds.Count; i++)
                {
                    Bounds b = _fallbackCloudBounds[i];
                    if (!b.Contains(camPos))
                    {
                        continue;
                    }

                    Vector3 extents = Vector3.Max(b.extents, Vector3.one * 0.01f);
                    Vector3 delta = camPos - b.center;
                    Vector3 norm = new Vector3(
                        Mathf.Abs(delta.x) / extents.x,
                        Mathf.Abs(delta.y) / extents.y,
                        Mathf.Abs(delta.z) / extents.z
                    );
                    float edgeDist = 1f - Mathf.Clamp01(norm.magnitude * 0.85f);
                    maxDensity = Mathf.Max(maxDensity, Mathf.SmoothStep(0f, 1f, edgeDist));
                }
            }

            return Mathf.Clamp01(maxDensity);
        }

        private void EnsureVolumeSetup()
        {
            if (_interiorVolume == null && _createRuntimeVolumeIfMissing)
            {
                GameObject volGo = new GameObject("ClouDream_InteriorMistVolume");
                volGo.transform.SetParent(transform, false);
                volGo.hideFlags = HideFlags.DontSave;
                _interiorVolume = volGo.AddComponent<Volume>();
                _interiorVolume.isGlobal = true;
                _interiorVolume.priority = 120f;
                _interiorVolume.weight = 0f;
            }

            if (_interiorVolume == null)
            {
                return;
            }

            if (_interiorVolume.sharedProfile == null)
            {
                _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _runtimeProfile.name = "ClouDream_RuntimeInteriorMistProfile";
                _runtimeProfile.hideFlags = HideFlags.DontSave;
                _ownsRuntimeProfile = true;
                _interiorVolume.sharedProfile = _runtimeProfile;
            }

            VolumeProfile profile = _interiorVolume.sharedProfile;
            if (!profile.TryGet(out _vignette))
            {
                _vignette = profile.Add<Vignette>(true);
            }
            if (!profile.TryGet(out _colorAdjustments))
            {
                _colorAdjustments = profile.Add<ColorAdjustments>(true);
            }

            if (_vignette != null)
            {
                _vignette.mode.Override(VignetteMode.Procedural);
                _vignette.color.Override(_sunlitMistColor);
                _vignette.smoothness.Override(0.92f);
                _vignette.roundness.Override(0.85f);
                _vignette.intensity.Override(0f);
            }

            if (_colorAdjustments != null)
            {
                _colorAdjustments.postExposure.Override(0f);
                _colorAdjustments.contrast.Override(0f);
                _colorAdjustments.colorFilter.Override(Color.white);
            }
        }

        private void ApplyMistState(float weight, Color mistColor, Vector3 camPos = default)
        {
            Shader.SetGlobalFloat(ShaderInteriorMistId, weight);
            Shader.SetGlobalColor(ShaderInteriorColorId, mistColor);
            Shader.SetGlobalVector(ShaderInteriorCamPosId, camPos);

            if (_interiorVolume == null)
            {
                return;
            }

            _interiorVolume.weight = weight;
            if (_vignette != null)
            {
                _vignette.color.Override(mistColor);
                _vignette.intensity.Override(_maxVignetteIntensity * weight);
            }
            if (_colorAdjustments != null)
            {
                _colorAdjustments.postExposure.Override(_maxExposureBoost * weight);
                _colorAdjustments.contrast.Override(_maxContrastSoftening * weight);
                _colorAdjustments.colorFilter.Override(Color.Lerp(Color.white, mistColor, weight * 0.45f));
            }
        }
    }
}
