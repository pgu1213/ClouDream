using UnityEngine;

namespace ClouDream.LayeredClouds
{
    [CreateAssetMenu(menuName = "ClouDream/Layered Cloud Field")]
    public sealed class CloudFieldProfile : ScriptableObject
    {
        [Tooltip("Optional overrides for the baked atlases in Textures/Baked/ClouDreamSdf.")]
        public CloudSdfAtlas towerNear, towerFar, seaNear, seaFar, isleNear, isleFar;
        [Tooltip("Read/write linear texture. R is sea coverage, G is tower density.")]
        public Texture2D coverage;
        [Min(1)] public float worldUnitsPerShapeUnit = 12f;
        [Min(100)] public float fieldWidth = 3240f;
        [Min(100)] public float coverageMapWorldWidth = 38880f;
        public float seaWorldAltitude;
        public float floorAltitude = -12f;
        [Min(100)] public float farDistance = 1040f;
        public int seed = 2117;
        [Range(0, 1)] public float seaCoverageGate = .29f;
        [Range(0, 1)] public float towerCoverageGate = .50f;
        [Min(100)] public float towerClusterSpacing = 202f;
        [Range(0, 1)] public float towerCompanionChance = .32f;

        // The defaults below build the original field. Cloud Field Large.asset
        // spreads the layout out: hills under the sea, pad families grown into
        // mounds and higher, larger rafts. All values are in shape units.
        [Header("Layout scale")]
        [Tooltip("Height of the rolling hills under the sea. 0 keeps the flat shelves.")]
        [Min(0)] public float hillHeight;
        [Tooltip("Width of one hill and the valley between two.")]
        [Min(40)] public float hillWavelength = 240f;
        [Tooltip("The origin views stand in a flat valley this wide; the hills rise over the next 110 units.")]
        [Min(0)] public float hillValleyRadius = 40f;
        [Tooltip("Shade on the hill slopes that face away from the sun and in the hollows between hills, and extra tilt of the sheets on the slopes. 0 lights the sheets as they lie.")]
        [Range(0, 4)] public float hillShading;
        [Tooltip("1 keeps the pad families. Larger values build each family into a mound of pads this much wider.")]
        [Min(1)] public float moundScale = 1f;
        [Tooltip("Size of the floating rafts and of the gaps between them.")]
        [Min(.25f)] public float raftScale = 1f;
        [Tooltip("Lowest and highest raft deck.")]
        public Vector2 raftDeckHeight = new Vector2(18.5f, 24.5f);
        [Tooltip("Base of the overcast ceiling. Towers under the ceiling grow up to it.")]
        public float ceilingBase = 33f;

        public const int ReconstructionDownsample = 2;
        public float extinction = 27f;
        public float softness = .105f;
        public float minimumStep = .043f;

        private CloudSdfAtlas[] loadedAtlases;
        internal int Revision { get; private set; }

        internal CloudSdfAtlas[] Atlases => loadedAtlases ??= new[]
        {
            Resolve(towerNear, "TowerNear"), Resolve(towerFar, "TowerFar"),
            Resolve(seaNear, "SeaNear"), Resolve(seaFar, "SeaFar"),
            Resolve(isleNear, "IsleNear"), Resolve(isleFar, "IsleFar")
        };

        public long TextureBytes
        {
            get
            {
                long total = 0;
                foreach (CloudSdfAtlas atlas in Atlases) total += atlas.TextureBytes;
                return total;
            }
        }

        private static CloudSdfAtlas Resolve(CloudSdfAtlas atlas, string name)
        {
#if UNITY_EDITOR
            if (atlas == null)
                atlas = UnityEditor.AssetDatabase.LoadAssetAtPath<CloudSdfAtlas>(
                    "Assets/ClouDream/LayeredClouds/Textures/Baked/ClouDreamSdf/" + name + ".cloudsdf");
#endif
            return atlas;
        }

#if UNITY_EDITOR
        // Called on a build-only copy, keeping the editor's references lazy.
        public void BindBakedAtlases()
        {
            var a = Atlases;
            towerNear = a[0]; towerFar = a[1];
            seaNear = a[2]; seaFar = a[3];
            isleNear = a[4]; isleFar = a[5];
            foreach (var atlas in a)
                if (!atlas) throw new UnityEditor.Build.BuildFailedException("Missing baked ClouDream atlas in " + name);
        }
#endif

        private void OnValidate()
        {
            loadedAtlases = null;
            Revision++;
        }
    }
}
