using UnityEngine;

namespace ClouDream.Runtime.Navigation
{
    /// <summary>
    /// ScriptableObject storing calibrated verification & showcase camera presets for a ClouDream scene.
    /// </summary>
    [CreateAssetMenu(fileName = "ClouDream_CameraPresets", menuName = "ClouDream/Navigation/Camera Preset Set")]
    public sealed class CloudCameraPresetSet : ScriptableObject
    {
        public CloudCameraPreset[] Presets = CloudCameraPreset.CreateDefaultPresets();
    }
}
