using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace ClouDream.LayeredClouds.Editor
{
    [ScriptedImporter(3, "cloudsdf")]
    public sealed class CloudSdfImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            using var input = new BinaryReader(File.OpenRead(context.assetPath));
            int x = input.ReadInt32(), y = input.ReadInt32(), z = input.ReadInt32();
            int shapes = input.ReadInt32();
            if (x < 2 || y < 2 || z < 2 || shapes < 1 || x > 2048 || y > 2048 || (long)z * shapes > 2048)
                throw new InvalidDataException("Invalid cloud SDF atlas dimensions.");

            Vector3 minimum = ReadVector(input), maximum = ReadVector(input);
            float band = input.ReadSingle();
            long count = (long)x * y * z * shapes;
            long remaining = input.BaseStream.Length - input.BaseStream.Position;
            long boundsBytes = shapes * 24L;
            int channels;
            // A 2x2x2 shape has the same size in R8 with bounds and RGBA8 without bounds.
            if (remaining == count || remaining == count + boundsBytes)
                channels = 1;
            else if (remaining == count * 4 || remaining == count * 4 + boundsBytes)
                channels = 4;
            else
                throw new InvalidDataException("Cloud SDF atlas is truncated or has unexpected data.");
            long payloadBytes = count * channels;
            if (payloadBytes > int.MaxValue)
                throw new InvalidDataException("Cloud SDF atlas is too large to import.");
            byte[] voxels = input.ReadBytes((int)payloadBytes);
            if (voxels.LongLength != payloadBytes)
                throw new EndOfStreamException("Cloud SDF atlas payload was truncated.");

            var atlas = ScriptableObject.CreateInstance<CloudSdfAtlas>();
            atlas.minimum = minimum;
            atlas.maximum = maximum;
            atlas.band = band;
            atlas.shapeCount = shapes;
            atlas.channels = channels;
            if (remaining == payloadBytes + boundsBytes)
            {
                atlas.shapeMinimum = new Vector3[shapes];
                atlas.shapeMaximum = new Vector3[shapes];
                for (int i = 0; i < shapes; i++)
                {
                    atlas.shapeMinimum[i] = ReadVector(input);
                    atlas.shapeMaximum[i] = ReadVector(input);
                }
            }

            TextureFormat format = channels == 4 ? TextureFormat.RGBA32 : TextureFormat.R8;
            var volume = new Texture3D(x, y, z * shapes, GraphicsFormatUtility.GetGraphicsFormat(format, false),
                TextureCreationFlags.None)
            {
                name = Path.GetFileNameWithoutExtension(context.assetPath) + (channels == 4 ? " RGBA8" : " R8"),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            volume.SetPixelData(voxels, 0);
            volume.Apply(false, true);
            atlas.texture = volume;
            context.AddObjectToAsset("SdfAtlas", atlas);
            context.AddObjectToAsset("Volume", volume);
            context.SetMainObject(atlas);
        }

        private static Vector3 ReadVector(BinaryReader input) =>
            new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
    }
}
