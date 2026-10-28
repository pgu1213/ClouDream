using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LostSkies
{
    public enum CloudComparisonVariant { HybridA, SurfaceB }

    public enum CloudComparisonView { Full, SurfaceOnly, SurfaceAndVolume, Off, Reference }

    /// <summary>A/B가 같은 상태·수명·계측 계약으로 연결되는 실제 렌더링 확장점입니다.</summary>
    internal abstract class CloudComparisonRenderer : IDisposable
    {
        public readonly ProfilingSampler totalSampler;

        public readonly ProfilingSampler buildSampler;

        public readonly ProfilingSampler surfaceSampler;

        public readonly ProfilingSampler volumeSampler;

        public readonly ProfilingSampler compositeSampler;

        public CloudComparisonView View { get; set; }

        public bool ReverseOrder { get; set; }

        public bool CaptureDiagnostics { get; set; }

        public bool BaseLightingOnly { get; set; }

        public RenderTexture SurfaceWorld { get; protected set; }

        /// <summary>실제 간접 메시를 사용하는 A만 자료를 제공합니다. B는 빈 배열로 미지원임을 나타냅니다.</summary>
        public virtual CloudMeshDiagnostic[] ReadMeshDiagnostics()
        {
            return Array.Empty<CloudMeshDiagnostic>();
        }

        /// <summary>GPU 간접 메시가 없는 표현은 기하 오차 표집을 제공하지 않습니다.</summary>
        public virtual CloudGeometryProbe ProbeGeometry(Vector3Int cell)
        {
            throw new NotSupportedException("This representation has no indirect mesh geometry probe.");
        }

        /// <summary>운해 메시를 제공하는 표현만 전환 끝점의 독립 GPU 검사를 지원합니다.</summary>
        public virtual CloudOceanMorphProbe ProbeOceanMorph(Vector3Int cell)
        {
            throw new NotSupportedException("This representation has no ocean morph probe.");
        }

        /// <summary>두 번째 진단 렌더에서만 rim·공기 원근을 제외합니다. 기본 기록은 최종 표현을 유지합니다.</summary>
        protected void BindDiagnostics(MaterialPropertyBlock properties)
        {
            Vector4 options = Vector4.zero;
            if (BaseLightingOnly)
            {
                options.x = 1f;
            }
            properties.SetVector("_HybridDiagnostic", options);
        }

        public abstract bool Ready { get; protected set; }

        public abstract string Status { get; protected set; }

        public abstract long Bytes { get; }

        public abstract int Builds { get; }

        public abstract int Failures { get; }

        public abstract int Missing { get; }

        public abstract int ResidencyMissing { get; }

        public abstract int Pending { get; }

        /// <summary>원본 메시로 안전 복귀한 세분화 초과 셀 수를 별도로 보고합니다.</summary>
        public virtual int AdaptiveOverflows { get { return 0; } }

        public abstract int DrawnObjects { get; protected set; }

        public abstract int VolumeObjects { get; protected set; }

        public abstract int Allocations { get; protected set; }

        public abstract RenderTexture LastOutput { get; protected set; }

        /// <summary>두 경로의 패스 이름을 분리하되 총 비교 마커는 호출자에서 공유합니다.</summary>
        protected CloudComparisonRenderer(string prefix)
        {
            totalSampler = new ProfilingSampler("Cloud." + prefix + "Total");
            buildSampler = new ProfilingSampler("Cloud." + prefix + "Build");
            surfaceSampler = new ProfilingSampler("Cloud." + prefix + "Surface");
            volumeSampler = new ProfilingSampler("Cloud." + prefix + "Volume");
            compositeSampler = new ProfilingSampler("Cloud." + prefix + "Composite");
        }

        /// <summary>생성·표면·볼륨·합성 GPU 측정을 함께 켜거나 끕니다.</summary>
        public void SetRecording(bool enabled)
        {
            totalSampler.enableRecording = enabled;
            buildSampler.enableRecording = enabled;
            surfaceSampler.enableRecording = enabled;
            volumeSampler.enableRecording = enabled;
            compositeSampler.enableRecording = enabled;
        }

        /// <summary>카메라의 형태·환경·예산을 준비합니다.</summary>
        public abstract bool Prepare(CustomPassContext context, LostSkiesCloudPass source, CloudHybridQualityProfile quality);

        /// <summary>준비된 현재 카메라를 그립니다.</summary>
        public abstract void Render(CustomPassContext context, CloudHybridQualityProfile quality);

        /// <summary>운해·상층·띠의 셀 수를 반환합니다.</summary>
        public abstract int[] PopulationCounts();

        /// <summary>모든 소유 GPU 자원을 반환합니다.</summary>
        public abstract void Dispose();
    }
}
