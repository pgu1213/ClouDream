using System;
using UnityEngine;

namespace ClouDream.LayeredClouds
{
    public enum CloudTechnique { Surface, Volume, Sculpted }

    [CreateAssetMenu(menuName = "ClouDream/Vertical cloud world")]
    public sealed class CloudColumnProfile : ScriptableObject
    {
        [Serializable]
        public struct Biome
        {
            public string name;
            public float altitudeKm;
            [Range(0, 1)] public float coverage, towers, shelves;
            public Biome(string name, float km, float coverage, float towers, float shelves)
            {
                this.name = name;
                altitudeKm = km;
                this.coverage = coverage;
                this.towers = towers;
                this.shelves = shelves;
            }
            internal Vector4 Pack() => new(altitudeKm, coverage, towers, shelves);
        }

        public const int MaxBiomes = 16;
        public int seed = 723;
        [Tooltip("World altitude limits in kilometres. One Unity unit is one metre.")]
        public Vector2 limitsKm = new(-4, 124);
        [Tooltip("Add up to 16 altitude keys. The field blends them across warped weather fronts.")]
        public Biome[] biomes =
        {
            new("Island sea", 0, .47f, .65f, .12f),
            new("Open channels", 9, .26f, .54f, .06f),
            new("Thunderheads", 29, .65f, .95f, .1f),
            new("Wind shelves", 45, .41f, .18f, .91f),
            new("Blue gulf", 57, .21f, .42f, .05f),
            new("Citadels", 77, .63f, 1f, .28f),
            new("Streamers", 99, .44f, .28f, .82f),
            new("Crown", 119, .48f, .68f, .22f)
        };
        [Range(0, 2)] public float relief = 1;
        [Range(0, 2)] public float detail = 1;
        public Vector2 windMetresPerSecond = new(4, 1.5f);
        public CloudTechnique technique = CloudTechnique.Sculpted;

        [NonSerialized] internal int version;
        private void OnValidate()
        {
            limitsKm.y = Mathf.Max(limitsKm.x + 1, limitsKm.y);
            version++;
        }

        public void Refresh() => version++;

        public static void ApplyView(Camera camera, int index)
        {
            (Vector3 position, float pitch, float yaw) = index switch
            {
                1 => (new Vector3(37, 144, 0), 4, 0),
                2 => (new Vector3(37, 4400, 0), 6, 7),
                3 => (new Vector3(1300, 16300, -2450), 27, 329),
                4 => (new Vector3(1300, 34500, -2450), -12, 63),
                5 => (new Vector3(1300, 55200, -2450), -12, 157),
                6 => (new Vector3(1300, 77000, -2450), 15, 251),
                7 => (new Vector3(1300, 110000, -2450), 27, 32),
                8 => (new Vector3(1300, 126000, -2450), 53, 126),
                _ => (new Vector3(-500, 4300, 2400), 7, 82)
            };
            camera.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0));
            camera.fieldOfView = index == 1 ? 38.45f : 58;
        }
    }
}
