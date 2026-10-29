using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>한 카메라의 같은 시점에서 메시·볼륨·하늘이 공유하는 읽기 전용 입력입니다.</summary>
    internal sealed class CloudHybridFrame
    {
        public CloudHybridGeometry ocean;

        public CloudHybridGeometry sky;

        public CloudHybridGeometry style;

        public CloudEnvironment environment;

        public Vector3 origin;

        public Vector3 cameraPosition;

        public Vector3 wind;

        public int shapeHash;

        public bool correctDisplacement;

        private bool paletteBindingInitialized;

        private bool previousConceptPalette;

        /// <summary>카메라 배경 소유권과 실제 렌더가 같은 프로필 지원 계약을 검사합니다.</summary>
        public static bool TryReadGeometry(LostSkiesCloudPass source, out CloudHybridGeometry ocean,
            out CloudHybridGeometry sky, out CloudHybridGeometry style)
        {
            ocean = default(CloudHybridGeometry);
            sky = default(CloudHybridGeometry);
            style = default(CloudHybridGeometry);
            if (source == null || source.useExtractedValues || source.oceanProfile == null
                || source.skyProfile == null || source.styleProfile == null
                || !source.oceanProfile.SupportsHybridRendering || !source.skyProfile.SupportsHybridRendering
                || !source.styleProfile.SupportsHybridRendering)
            {
                return false;
            }

            return source.oceanProfile.TryGetHybridGeometry(out ocean)
                && source.skyProfile.TryGetHybridGeometry(out sky)
                && source.styleProfile.TryGetHybridGeometry(out style);
        }

        /// <summary>미지원 형태와 추출값 전용 모드는 명시적으로 기존 렌더 경로에 남깁니다.</summary>
        public bool Update(LostSkiesCloudPass source, Camera camera, CloudHybridQualityProfile quality = null)
        {
            if (!TryReadGeometry(source, out ocean, out sky, out style))
            {
                return false;
            }

            // 연구용 형태도 기존 프로필 계약을 사용하며 상속 형식별 분기를 추가하지 않습니다.
            if (quality != null && quality.formationOverride != null)
            {
                if (!quality.formationOverride.SupportsHybridRendering
                    || !quality.formationOverride.TryGetHybridGeometry(out sky)
                    || sky.kind != CloudHybridGeometryKind.Sky)
                {
                    return false;
                }
            }

            origin = Vector3.zero;
            if (source.worldOrigin != null)
            {
                origin = source.worldOrigin.SamplingOffset;
            }

            cameraPosition = camera.transform.position + origin;
            environment = source.ResolveEnvironment(cameraPosition);
            environment.densityMultiplier *= Mathf.Max(0f, source.cloudDensity) / 160000f;
            environment.coverageOffset += source.towerCoverage - 0.165f;
            wind = source.GetSamplingWind();
            // 색·밀도·바람·조명은 이 키에 넣지 않아 매 프레임 메시 재생성을 방지합니다.
            shapeHash = HashCode.Combine(ocean.bounds, sky.placement, sky.bounds, sky.shape,
                style.shape.x, style.shape.y, style.detail.z,
                HashCode.Combine(style.detail.w, style.edge.x));
            if (sky.sculpt.x > 0f)
            {
                shapeHash = HashCode.Combine(shapeHash, sky.sculpt, sky.sculptDetail, sky.sculptNoise, sky.sculptVolume);
            }
            return true;
        }

        /// <summary>생성기는 불변 형태만 받습니다. 원본 소유 텍스처를 복제하거나 해제하지 않습니다.</summary>
        public void BindGeneration(CommandBuffer commands, ComputeShader shader, int kernel, Texture noise)
        {
            commands.SetComputeTextureParam(shader, kernel, "_SculptNoise", noise);
            Texture volume = noise;
            if (sky.sculptVolume != null)
            {
                volume = sky.sculptVolume;
            }
            commands.SetComputeTextureParam(shader, kernel, "_HybridSculptVolume", volume);
            commands.SetComputeVectorParam(shader, "_OceanBounds", ocean.bounds);
            commands.SetComputeVectorParam(shader, "_SkyPlacement", sky.placement);
            commands.SetComputeVectorParam(shader, "_SkyAltitude", sky.bounds);
            commands.SetComputeVectorParam(shader, "_SkyShape", sky.shape);
            commands.SetComputeVectorParam(shader, "_HybridSculpt", sky.sculpt);
            commands.SetComputeVectorParam(shader, "_HybridSculptDetail", sky.sculptDetail);
            commands.SetComputeVectorParam(shader, "_HybridSculptNoise", sky.sculptNoise);
            commands.SetComputeVectorParam(shader, "_ConceptShape", style.shape);
            commands.SetComputeVectorParam(shader, "_ConceptDetail", style.detail);
            commands.SetComputeVectorParam(shader, "_StyleShape", style.edge);
            commands.SetComputeFloatParam(shader, "_SkyDensityMultiplier", 1f);
        }

        /// <summary>거시 조명 캐시는 현재 환경의 방향·밀도·바람만 받습니다. 시간대 색과 노출은 포함하지 않습니다.</summary>
        public void BindMaterial(CommandBuffer commands, ComputeShader shader, CloudHybridQualityProfile quality)
        {
            CloudLightingState lighting = environment.lighting;
            if (!lighting.active)
            {
                lighting = CloudLightingState.ConceptDay();
            }
            commands.SetComputeVectorParam(shader, "_HybridLightDirection", lighting.GetKeyDirection());
            commands.SetComputeVectorParam(shader, "_HybridLightSettings", new Vector4(lighting.GetKeyStrength(), quality.lightSamples, lighting.silverLining, lighting.ambientIntensity));
            commands.SetComputeVectorParam(shader, "_HybridStability", new Vector4(1f, 1f, 1f, 0f));
            commands.SetComputeVectorParam(shader, "_HybridWind", wind);
            commands.SetComputeVectorParam(shader, "_HybridEnvironment", new Vector4(Mathf.Max(0f, environment.densityMultiplier),
                Mathf.Max(0f, environment.skyDensityMultiplier), environment.coverageOffset, Mathf.Max(0.25f, style.edge.w)));
            commands.SetComputeFloatParam(shader, "_HybridAnalytic", 0f);
        }

        /// <summary>공유 환경의 팔레트를 선형 RGB로 변환하고 카메라별 자료만 바인딩합니다.</summary>
        public void BindRendering(MaterialPropertyBlock properties, Camera camera,
            CloudHybridQualityProfile quality, Texture noise, int width, int height)
        {
            if (!paletteBindingInitialized || previousConceptPalette != quality.conceptArtPalette)
            {
                // MPB는 같은 ID의 Color→Vector 전환에서도 기존 색 변환 표식을 유지하므로 모드 전환 때 초기화합니다.
                // 두 렌더러 모두 셀/진단 자료를 이 공통 바인딩 이후에 다시 설정합니다.
                properties.Clear();
                paletteBindingInitialized = true;
                previousConceptPalette = quality.conceptArtPalette;
            }
            correctDisplacement = quality.correctDisplacedVertices;
            CloudLightingState lighting = environment.lighting;
            if (!lighting.active)
            {
                lighting = CloudLightingState.ConceptDay();
            }
            if (quality.conceptArtPalette)
            {
                lighting = CloudConceptArtPalette.Apply(lighting);
            }

            float tangent = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            properties.SetTexture("_SculptNoise", noise);
            Texture volume = noise;
            if (sky.sculptVolume != null)
            {
                volume = sky.sculptVolume;
            }
            properties.SetTexture("_HybridSculptVolume", volume);
            Texture hull = volume;
            if (sky.sculptHull != null)
            {
                hull = sky.sculptHull;
            }
            properties.SetTexture("_HybridSculptHull", hull);
            properties.SetVector("_OceanBounds", ocean.bounds);
            properties.SetVector("_SkyPlacement", sky.placement);
            properties.SetVector("_SkyAltitude", sky.bounds);
            properties.SetVector("_SkyShape", sky.shape);
            properties.SetVector("_HybridSculpt", sky.sculpt);
            properties.SetVector("_HybridSculptDetail", sky.sculptDetail);
            properties.SetVector("_HybridSculptNoise", sky.sculptNoise);
            properties.SetVector("_ConceptShape", style.shape);
            properties.SetVector("_ConceptDetail", style.detail);
            properties.SetVector("_ConceptLighting", style.lighting);
            properties.SetVector("_StyleShape", style.edge);
            properties.SetVector("_HybridCamera", cameraPosition);
            properties.SetVector("_HybridOrigin", origin);
            properties.SetVector("_HybridForward", camera.transform.forward);
            properties.SetVector("_HybridRight", camera.transform.right * tangent * camera.aspect);
            properties.SetVector("_HybridUp", camera.transform.up * tangent);
            properties.SetVector("_HybridOutputSize", new Vector4(width, height, 1f / width, 1f / height));
            properties.SetVector("_HybridQuality", new Vector4(quality.volumeNear, quality.volumeFar,
                quality.primarySamples, 0f));
            properties.SetVector("_HybridEnvironment", new Vector4(Mathf.Max(0f, environment.densityMultiplier),
                Mathf.Max(0f, environment.skyDensityMultiplier), environment.coverageOffset, Mathf.Max(0.25f, style.edge.w)));
            properties.SetVector("_HybridWind", wind);
            Vector4 stability = Vector4.zero;
            if (quality.worldSpaceVolumeLighting)
            {
                stability.x = 1f;
            }
            if (quality.displacementAwareNormals)
            {
                stability.y = 1f;
            }
            if (quality.macroLighting)
            {
                stability.z = 1f;
            }
            if (quality.lobeSilhouetteDither)
            {
                stability.w = 1f;
            }
            properties.SetVector("_HybridStability", stability);
            Vector4 stability2 = Vector4.zero;
            if (quality.centralDifferenceNormals)
            {
                stability2.x = 1f;
            }
            if (quality.blendOverlapLighting)
            {
                stability2.y = 1f;
            }
            properties.SetVector("_HybridStability2", stability2);
            Vector4 exterior = new Vector4(0f, quality.entryBlendNear, quality.entryBlendFar, 0f);
            if (quality.surfaceExterior)
            {
                exterior.x = 1f;
            }
            properties.SetVector("_HybridExterior", exterior);
            Vector4 surfaceOptions = new Vector4(0f, quality.normalDetailWeight, 0f, 0f);
            if (quality.curvatureFilteredNormals)
            {
                surfaceOptions.z = 1f;
            }
            if (quality.vertexMacroOcclusion)
            {
                surfaceOptions.x = 1f;
            }
            properties.SetVector("_HybridSurfaceOptions", surfaceOptions);
            Vector4 deformation = Vector4.zero;
            if (quality.correctDisplacedVertices)
            {
                deformation.x = 1f;
            }
            properties.SetVector("_HybridDeformation", deformation);
            Vector4 materialOptions = Vector4.zero;
            if (quality.volumeInspiredSurface)
            {
                materialOptions.x = 1f;
            }
            if (quality.conceptArtPalette)
            {
                materialOptions.y = 1f;
            }
            properties.SetVector("_HybridMaterialOptions", materialOptions);
            properties.SetFloat("_SkyDensityMultiplier", 1f);
            properties.SetVector("_HybridLightDirection", lighting.GetKeyDirection());
            bool legacyColorBinding = !quality.conceptArtPalette;
            BindLinearColor(properties, "_HybridShadow", lighting.cloudShadowColor.linear, legacyColorBinding);
            BindLinearColor(properties, "_HybridMid", lighting.cloudMidColor.linear, legacyColorBinding);
            BindLinearColor(properties, "_HybridHighlight", lighting.cloudLightColor.linear, legacyColorBinding);
            properties.SetVector("_HybridLightSettings", new Vector4(lighting.GetKeyStrength(),
                quality.lightSamples, lighting.silverLining, lighting.ambientIntensity));
            properties.SetVector("_HybridAmbientSky", new Vector4(0f, 0f, 0f, lighting.ambientIntensity));
            properties.SetVector("_HybridAmbientHorizon", new Vector4(0f, 0f, 0f, lighting.silverLining));
            properties.SetVector("_HybridSunColor", new Vector4(0f, 0f, 0f, lighting.GetKeyStrength()));
            properties.SetVector("_HybridAir", new Vector4(lighting.aerialStart, lighting.aerialEnd,
                lighting.aerialStrength * style.lighting.w, 0f));
            BindLinearColor(properties, "_HybridAirColor", lighting.skyHorizonColor.linear, legacyColorBinding);
            properties.SetFloat("_HybridBrightness", environment.brightness);
            properties.SetFloat("_HybridSkyBlend", lighting.skyBlend);
            BindLinearColor(properties, "_HybridSkyTop", lighting.skyTopColor.linear, legacyColorBinding);
            BindLinearColor(properties, "_HybridSkyHorizon", lighting.skyHorizonColor.linear, legacyColorBinding);
            BindLinearColor(properties, "_HybridSkyLower", lighting.skyLowerColor.linear, legacyColorBinding);
            properties.SetVector("_ArtSkyTop", lighting.skyTopColor.linear);
            properties.SetVector("_ArtSkyHorizon", lighting.skyHorizonColor.linear);
            properties.SetVector("_ArtSkyLower", lighting.skyLowerColor.linear);
            properties.SetVector("_ArtKeyDirection", lighting.GetKeyDirection());
            properties.SetVector("_ArtAtmosphereDirection", lighting.GetAtmosphereDirection());
            properties.SetVector("_ArtKeyColor", lighting.GetKeyColor().linear);
            properties.SetVector("_ArtCelestial", new Vector4(lighting.conceptSky,
                lighting.celestialDiskDegrees * Mathf.Deg2Rad * 0.5f, lighting.celestialDiskIntensity, lighting.starsIntensity));
            Color glow = lighting.cloudLightColor.linear;
            properties.SetVector("_ArtGlow", new Vector4(glow.r, glow.g, glow.b, lighting.skyGlowStrength));
            properties.SetVector("_ArtAir", new Vector4(lighting.aerialStart, lighting.aerialEnd,
                lighting.aerialStrength * style.lighting.w, lighting.skyGlowPower));

            // 연구용 외형 입력은 매 프레임 초기화해 이전 프로필의 광학 경계와 하늘 선택이 남지 않게 합니다.
            properties.SetVector("_PainterlySettings", Vector4.zero);
            properties.SetVector("_PainterlySky", Vector4.zero);
            if (quality.painterlyStyle != null)
            {
                quality.painterlyStyle.Bind(properties, lighting);
            }
        }

        /// <summary>컨셉 후보의 선형 RGB는 Vector로 보냅니다. SetColor의 자동 sRGB 변환을 중복 적용하지 않습니다.</summary>
        private static void BindLinearColor(MaterialPropertyBlock properties, string name, Color linearColor, bool legacy)
        {
            if (legacy)
            {
                // A~E는 기존 비교 출력을 재현합니다. F/G에서 색 전달과 새 램프를 함께 검증합니다.
                properties.SetColor(name, linearColor);
                return;
            }
            properties.SetVector(name, linearColor);
        }
    }
}
