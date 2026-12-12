using UnityEditor;
using UnityEngine;

namespace ClouDream.LayeredClouds.Editor
{
    [CustomEditor(typeof(CloudPaletteProfile))]
    public sealed class CloudPaletteEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var profile = (CloudPaletteProfile)target;
            if (GUILayout.Button("Bake palette LUT"))
            {
                BakeLut(profile);
                AssetDatabase.SaveAssetIfDirty(profile);
            }
        }

        internal static void BakeLut(CloudPaletteProfile profile)
        {
            const int size = 2048;
            if (profile.lut == null)
            {
                profile.lut = new Texture2D(size, 1, TextureFormat.RGBAHalf, false, true)
                {
                    name = "Linear palette LUT",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                AssetDatabase.AddObjectToAsset(profile.lut, profile);
            }
            var colors = new Color[size];
            for (int i = 0; i < size; i++)
                colors[i] = profile.Evaluate(i / (float)(size - 1));
            profile.lut.SetPixels(colors);
            profile.lut.Apply(false);
            EditorUtility.SetDirty(profile.lut);
            EditorUtility.SetDirty(profile);
        }
    }
}
