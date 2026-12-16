using ClouDream.Core;
using ClouDream.LayeredClouds;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.Runtime.Navigation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class EditorStyleCameraController : MonoBehaviour
    {
        [SerializeField, Min(1)] private float flySpeed = 85f;
        [SerializeField, Min(1)] private float focusDistance = 120f;
        [SerializeField, Min(.01f)] private float mouseSensitivity = .16f;
        [SerializeField] private bool enablePresetKeys = true;
        [SerializeField] private CloudCameraPresetSet presetSet;
        [SerializeField] private CloudCameraPreset[] inlinePresets;

        private const float DefaultFocusDistance = 120f;
        private const float MinFocusDistance = .5f, MaxFocusDistance = 20000f;
        private Camera view;
        private Vector3 pivot;
        private float heldMoveTime, speedPopupEnd;
        private bool flying;
        private LayeredCloudWorld preview;
        private int previewRoute;
        private float previewTime;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            view = GetComponent<Camera>();
            Vector3 angles = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, angles.x), -89f, 89f), angles.y, 0);
            ResetPivot();
            SetFlying(false);
            UpdateStreamingCenter();
        }

        private void OnDisable()
        {
            preview = null;
            if (flying) SetFlying(false);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && flying) SetFlying(false);
        }

        public void SetPresets(CloudCameraPresetSet set, CloudCameraPreset[] fallback = null)
        {
            presetSet = set;
            inlinePresets = fallback;
        }

        private CloudCameraPreset[] Presets
        {
            get
            {
                if (presetSet != null && presetSet.Presets?.Length > 0) return presetSet.Presets;
                if (inlinePresets == null || inlinePresets.Length == 0)
                    inlinePresets = CloudCameraPreset.CreateDefaultPresets();
                return inlinePresets;
            }
        }

        public void ApplyPreset(int index)
        {
            CloudCameraPreset[] presets = Presets;
            if (index < 0 || index >= presets.Length) return;
            CloudCameraPreset preset = presets[index];
            Quaternion rotation = Quaternion.Euler(preset.RotationEuler.x, preset.RotationEuler.y, 0);
            transform.SetPositionAndRotation(preset.Position, rotation);
            if (view == null) view = GetComponent<Camera>();
            if (preset.FieldOfView > 1) view.fieldOfView = preset.FieldOfView;
            focusDistance = DefaultFocusDistance;
            ResetPivot();
            if (Application.isPlaying) UpdateStreamingCenter();
        }

        private void Update()
        {
            if (!Application.isPlaying || !Application.isFocused) return;
            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keys != null)
            {
                if (enablePresetKeys)
                {
                    bool surf = keys.pKey.wasPressedThisFrame;
                    bool ascend = keys.vKey.wasPressedThisFrame;
                    if (surf || ascend || keys.tKey.wasPressedThisFrame)
                    {
                        var world = FindAnyObjectByType<LayeredCloudWorld>();
                        if (world != null && !world.UseLegacyRenderer && world.column != null)
                        {
                            if (keys.tKey.wasPressedThisFrame)
                            {
                                world.TimeOfDay = (Mathf.RoundToInt(world.TimeOfDay) + 1) % 3;
                                HDCamera.GetOrCreate(view).Reset();
                            }
                            if (surf || ascend)
                            {
                                int route = ascend ? CloudFlightPath.Ascent : CloudFlightPath.Surf;
                                if (preview != null && previewRoute == route) EndPreview();
                                else
                                {
                                    preview = world;
                                    previewRoute = route;
                                    previewTime = 0;
                                    HDCamera.GetOrCreate(view).Reset();
                                }
                            }
                        }
                    }
                    for (int i = 0; i < 9; i++)
                        if (keys[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) JumpToView(i);
                }
                if (keys.fKey.wasPressedThisFrame)
                {
                    focusDistance = DefaultFocusDistance;
                    ResetPivot();
                }
            }

            bool alt = keys != null && (keys.leftAltKey.isPressed || keys.rightAltKey.isPressed);
            bool right = mouse != null && mouse.rightButton.isPressed;
            bool pan = mouse != null && mouse.middleButton.isPressed;
            if (preview != null)
            {
                if (alt || right || pan || (mouse != null && mouse.scroll.ReadValue().y != 0) ||
                    keys != null && (keys.wKey.isPressed || keys.aKey.isPressed || keys.sKey.isPressed ||
                        keys.dKey.isPressed || keys.eKey.isPressed || keys.qKey.isPressed || keys.escapeKey.isPressed) ||
                    preview.UseLegacyRenderer || preview.column == null)
                    EndPreview();
                else
                {
                    if (flying) SetFlying(false);
                    float u = Mathf.Clamp01(previewTime / CloudFlightPath.Duration(previewRoute));
                    CloudFlightPath.Pose(view, previewRoute, u);
                    transform.position += preview.WindOffset - preview.OriginOffsetMetres;
                    previewTime += Time.deltaTime;
                    if (u >= 1) preview = null;
                    ResetPivot();
                    UpdateStreamingCenter();
                    return;
                }
            }
            bool fly = right && !alt && !pan;
            if (flying != fly) SetFlying(fly);
            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 8f) scroll /= 120f;
                if (fly)
                    Fly(keys, delta, scroll, Time.unscaledDeltaTime);
                else if (pan)
                    Pan(delta);
                else if (alt && right)
                    Dolly((delta.x + delta.y) * .009f);
                else if (alt && mouse.leftButton.isPressed && delta.sqrMagnitude > 0)
                {
                    Look(delta);
                    transform.position = pivot - transform.forward * focusDistance;
                }
                if (!right && scroll != 0) Dolly(scroll * .135f);
            }
            // Interior mist reads this camera's transform in its own LateUpdate.
            UpdateStreamingCenter();
        }

        private void EndPreview()
        {
            preview = null;
            var angles = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(angles.x, angles.y, 0);
            ResetPivot();
        }

        private void JumpToView(int index)
        {
            preview = null;
            var world = FindAnyObjectByType<LayeredCloudWorld>();
            if (world != null && !world.UseLegacyRenderer && world.column != null)
            {
                CloudColumnProfile.ApplyView(view, index);
                transform.position += world.WindOffset - world.OriginOffsetMetres;
                HDCamera.GetOrCreate(view).Reset();
                focusDistance = DefaultFocusDistance;
                ResetPivot();
            }
            else if (index < 6) ApplyPreset(index);
            else ApplyLayoutPose(index == 6 ? "canyon" : index == 7 ? "deck" : "under");
        }

        private void ApplyLayoutPose(string name)
        {
            var world = FindAnyObjectByType<LayeredCloudWorld>();
            if (world == null || world.field == null || world.capturePoses == null || world.capturePoses.views == null)
                return;
            if ((name is "deck" or "canyon") && world.layeredPassVolume != null)
            {
                foreach (var candidate in world.layeredPassVolume.customPasses)
                {
                    if (candidate is not LayeredCloudPass pass || !pass.TryGetLayoutReviewPose(name, out var current))
                        continue;
                    Apply(current);
                    return;
                }
            }
            foreach (CloudCapturePoses.Pose pose in world.capturePoses.views)
            {
                if (pose.name != name) continue;
                Apply(pose);
                return;
            }

            void Apply(CloudCapturePoses.Pose pose)
            {
                if (view == null) view = GetComponent<Camera>();
                pose.Apply(view, world.field);
                focusDistance = DefaultFocusDistance;
                ResetPivot();
                UpdateStreamingCenter();
            }
        }

        private void Fly(Keyboard keys, Vector2 delta, float scroll, float dt)
        {
            Look(delta);
            if (scroll != 0)
            {
                flySpeed = Mathf.Clamp(flySpeed * Mathf.Pow(1.18f, scroll), 1f, 1500f);
                speedPopupEnd = Time.unscaledTime + 1.15f;
            }
            if (keys != null)
            {
                float x = Axis(keys.dKey.isPressed, keys.aKey.isPressed);
                float y = Axis(keys.eKey.isPressed, keys.qKey.isPressed);
                float z = Axis(keys.wKey.isPressed, keys.sKey.isPressed);
                Vector3 direction = transform.right * x + Vector3.up * y + transform.forward * z;
                heldMoveTime = direction.sqrMagnitude > .0001f ? Mathf.Min(heldMoveTime + dt, 1.4f) : 0f;
                float ramp = 1f + heldMoveTime * 1.5f;
                float boost = keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed ? 2.6f : 1f;
                transform.position += Vector3.ClampMagnitude(direction, 1f) * (flySpeed * ramp * boost * dt);
            }
            ResetPivot();
        }

        private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

        private void Look(Vector2 delta)
        {
            if (delta.sqrMagnitude == 0) return;
            Vector3 euler = transform.eulerAngles;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, euler.x) - delta.y * mouseSensitivity, -89f, 89f);
            transform.rotation = Quaternion.Euler(pitch, euler.y + delta.x * mouseSensitivity, 0);
        }

        private void Pan(Vector2 delta)
        {
            float unitsPerPixel = 2f * focusDistance * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad)
                / Mathf.Max(1, view.pixelHeight);
            Vector3 offset = -(transform.right * delta.x + transform.up * delta.y) * unitsPerPixel;
            transform.position += offset;
            pivot += offset;
        }

        private void Dolly(float amount)
        {
            if (amount == 0) return;
            focusDistance = Mathf.Clamp(focusDistance * Mathf.Exp(-amount), MinFocusDistance, MaxFocusDistance);
            transform.position = pivot - transform.forward * focusDistance;
        }

        private void ResetPivot() => pivot = transform.position + transform.forward * focusDistance;

        private void SetFlying(bool enabled)
        {
            flying = enabled;
            heldMoveTime = 0;
            Cursor.lockState = enabled ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !enabled;
        }

        private void UpdateStreamingCenter() =>
            CloudSystemRegistry.ActiveTowerProvider?.UpdateStreamingCenter(transform.position);

        private void OnGUI()
        {
            if (Application.isPlaying && Time.unscaledTime < speedPopupEnd)
                GUI.Label(new Rect(16, 16, 185, 26), $"Fly speed  {flySpeed:0} m/s", GUI.skin.box);
        }
    }
}
