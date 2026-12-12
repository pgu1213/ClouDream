using UnityEngine;

namespace ClouDream.LayeredClouds
{
    public sealed class CloudSdfAtlas : ScriptableObject
    {
        public Texture3D texture;
        public Vector3 minimum;
        public Vector3 maximum;
        public int shapeCount;
        public int channels;
        public float band;
        [HideInInspector] public Vector3[] shapeMinimum;
        [HideInInspector] public Vector3[] shapeMaximum;

        public long TextureBytes => (long)texture.width * texture.height * texture.depth * (channels == 0 ? 1 : channels);

        internal Vector3 Minimum(int shape) => shapeMinimum?.Length == shapeCount ? shapeMinimum[shape] : minimum;
        internal Vector3 Maximum(int shape) => shapeMaximum?.Length == shapeCount ? shapeMaximum[shape] : maximum;
    }
}
