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
            var column = serializedObject.FindProperty(nameof(LayeredCloudWorld.column));
            bool vertical = column.objectReferenceValue != null && !serializedObject.FindProperty("useLegacyRenderer").boolValue;
            if (vertical)
                DrawPropertiesExcluding(serializedObject, "dayTheme", "field", "shading", "capturePoses");
            else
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

            if (vertical)
            {
                var profile = (CloudColumnProfile)column.objectReferenceValue;
                if (profile != null)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField($"Cloud column   {profile.limitsKm.x:g} to {profile.limitsKm.y:g} km", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox("Play Mode • P flies along the banks, V climbs through the full column, T changes the light, 1–9 jump between altitudes. Clear Column for the baked field.", MessageType.Info);
                    if (GUILayout.Button("Edit cloud quality and biomes")) Selection.activeObject = profile;
                }
                serializedObject.ApplyModifiedProperties();
                return;
            }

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

        [MenuItem("ClouDream/Layered Clouds/Vertical field")]
        public static void UseColumn()
        {
            var world = UnityEngine.Object.FindAnyObjectByType<LayeredCloudWorld>();
            var profile = AssetDatabase.LoadAssetAtPath<CloudColumnProfile>(LayeredCloudSetup.Root + "Data/Cloud Column.asset");
            if (world == null || profile == null) return;
            Undo.RecordObject(world, "Use vertical clouds");
            world.column = profile;
            world.UseLegacyRenderer = false;
            EditorUtility.SetDirty(world);
        }

        public static void UseField(string path)
        {
            var world = UnityEngine.Object.FindAnyObjectByType<LayeredCloudWorld>();
            var profile = AssetDatabase.LoadAssetAtPath<CloudFieldProfile>(path);
            if (world == null || profile == null || (world.column == null && world.field == profile)) return;
            Undo.RecordObject(world, "Change cloud field scale");
            world.column = null;
            world.field = profile;
            EditorUtility.SetDirty(world);
        }
    }
}
