using UnityEditor;
using UnityEngine;

namespace ClouDream.LayeredClouds.Editor
{
    [CustomEditor(typeof(LayeredCloudWorld)), CanEditMultipleObjects]
    public sealed class LayeredCloudWorldEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "dayTheme");

            var themes = serializedObject.FindProperty(nameof(LayeredCloudWorld.dayThemes));
            var selected = serializedObject.FindProperty("dayTheme");
            var names = new GUIContent[Mathf.Max(1, themes.arraySize)];
            names[0] = new GUIContent("No day themes");
            for (int i = 0; i < themes.arraySize; i++)
            {
                var theme = themes.GetArrayElementAtIndex(i).objectReferenceValue as CloudPaletteProfile;
                string name = theme == null ? "Unassigned" : $"{theme.code} {theme.label}".Trim();
                names[i] = new GUIContent(name.Length == 0 ? theme.name : name);
            }

            var rect = EditorGUILayout.GetControlRect();
            var label = EditorGUI.BeginProperty(rect, new GUIContent("Day Theme"), selected);
            using (new EditorGUI.DisabledScope(themes.arraySize == 0))
            {
                EditorGUI.BeginChangeCheck();
                int index = EditorGUI.Popup(rect, label, Mathf.Clamp(selected.intValue, 0, names.Length - 1), names);
                if (EditorGUI.EndChangeCheck()) selected.intValue = index;
            }
            EditorGUI.EndProperty();

            // The original field and its spread-out variant (hills, mounds, higher rafts).
            var field = serializedObject.FindProperty(nameof(LayeredCloudWorld.field));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Field Scale");
                FieldButton(field, OriginalField, "Original");
                FieldButton(field, LargeField, "Large");
            }
            serializedObject.ApplyModifiedProperties();
        }

        public const string OriginalField = "Assets/ClouDream/LayeredClouds/Data/Cloud Field.asset";
        public const string LargeField = "Assets/ClouDream/LayeredClouds/Data/Cloud Field Large.asset";

        private static void FieldButton(SerializedProperty field, string path, string label)
        {
            var profile = AssetDatabase.LoadAssetAtPath<CloudFieldProfile>(path);
            using (new EditorGUI.DisabledScope(profile == null))
            {
                bool on = profile != null && field.objectReferenceValue == profile;
                if (GUILayout.Toggle(on, label, EditorStyles.miniButton) && !on) field.objectReferenceValue = profile;
            }
        }

        [MenuItem("ClouDream/Layered Clouds/Field Scale/Original")]
        public static void UseOriginalField() => UseField(OriginalField);

        [MenuItem("ClouDream/Layered Clouds/Field Scale/Large")]
        public static void UseLargeField() => UseField(LargeField);

        public static void UseField(string path)
        {
            var world = UnityEngine.Object.FindAnyObjectByType<LayeredCloudWorld>();
            var profile = AssetDatabase.LoadAssetAtPath<CloudFieldProfile>(path);
            if (world == null || profile == null || world.field == profile) return;
            Undo.RecordObject(world, "Change cloud field scale");
            world.field = profile;
            EditorUtility.SetDirty(world);
        }
    }
}
