using System;
using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>명목 품질과 실제 표시 메시를 구분합니다. 삼각형 수는 비동기 GPU 계측 완료 여부와 함께 읽습니다.</summary>
    [Serializable]
    public sealed class CloudMeshDiagnostic
    {
        public Vector3Int cell;

        public int cameraId;

        public int rootRefinementSteps;

        public bool adaptive;

        public bool materialCacheReady;

        public uint baseTriangles;

        public uint refinedTriangles;

        public bool refinementOverflow;

        public float projectedBoundsPixels;

        public float estimatedChordErrorPixels;

        public float maximumSampledEdgeErrorPixels;

        public int requestedGrid;

        public int plannedGrid;

        public int displayedGrid;

        public int adoptedTargetGrid;

        public int presentationVersion;

        public bool oceanTransition;

        public int transitionTargetGrid;

        public float oceanFineWeight;

        public int discardedJobs;

        public int emergencyTransitionReleases;

        public bool memoryDowngraded;

        public bool proxy;

        public bool countsAvailable;

        public uint triangleCount;

        public int triangleCapacity;

        public int triangleStride;

        public long bytes;

        public float surfaceBoundsDistance;
    }
}
