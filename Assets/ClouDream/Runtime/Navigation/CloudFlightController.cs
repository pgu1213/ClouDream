using System;
using ClouDream.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ClouDream.Runtime.Navigation
{
    /// <summary>
    /// Smooth 3D sky-layer flight controller with banking inertia, mouse/keyboard/gamepad support,
    /// verification camera preset bookmarks (Keys 1-6), and automated fly-through playback (Key 7).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class CloudFlightController : MonoBehaviour
    {
        [Header("Flight Speed & Inertia")]
        [SerializeField] private float _cruiseSpeed = 85f;
        [SerializeField] private float _minCruiseSpeed = 12f;
        [SerializeField] private float _maxCruiseSpeed = 480f;
        [SerializeField] private float _boostMultiplier = 2.6f;
        [SerializeField] private float _acceleration = 8.5f;
        [SerializeField] private float _damping = 5.5f;
        [SerializeField] private float _scrollSpeedStep = 1.18f;

        [Header("Look & Banking")]
        [SerializeField] private float _mouseSensitivity = 0.16f;
        [SerializeField] private float _gamepadLookSensitivity = 115f;
        [SerializeField] private float _lookSmoothing = 18f;
        [SerializeField] private float _pitchLimit = 86f;
        [SerializeField] private float _maxBankAngle = 18f;
        [SerializeField] private float _bankInputWeight = 0.65f;
        [SerializeField] private float _bankTurnWeight = 0.35f;
        [SerializeField] private float _bankSmoothSpeed = 6.5f;
        [SerializeField] private bool _requireMouseButtonForLook = true;

        [Header("Optional Input System Asset")]
        [Tooltip("Optional InputActionAsset (e.g., Assets/InputSystem_Actions.inputactions) using the Player map.")]
#if ENABLE_INPUT_SYSTEM
        [SerializeField] private InputActionAsset _inputActions;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _crouchAction;
#endif

        [Header("Verification Camera Presets (Keys 1-6)")]
        [SerializeField] private CloudCameraPresetSet _presetSet;
        [SerializeField] private CloudCameraPreset[] _inlinePresets = CloudCameraPreset.CreateDefaultPresets();
        [SerializeField] private float _presetBlendDuration = 0.65f;
        [SerializeField] private int _activePresetIndex = 0;

        [Header("Automated Temporal Fly-Through (Key 7)")]
        [SerializeField] private bool _autoFlythroughActive = false;
        [SerializeField] private float _autoFlythroughCycleSeconds = 18f;

        [Header("Interior Mist & HUD")]
        [SerializeField] private CloudInteriorMistController _interiorMist;
        [SerializeField] private bool _showOverlayHud = false;

        private Camera _camera;
        private Vector3 _velocity;
        private float _yaw;
        private float _pitch;
        private float _targetYaw;
        private float _targetPitch;
        private float _currentBank;
        private bool _cursorLocked;

        private bool _isBlendingPreset;
        private float _blendElapsed;
        private Vector3 _blendStartPos;
        private Quaternion _blendStartRot;
        private float _blendStartFov;
        private CloudCameraPreset _blendTargetPreset;

        private float _autoFlythroughTime;

        public int ActivePresetIndex => _activePresetIndex;
        public float CurrentCruiseSpeed => _cruiseSpeed;
        public bool IsAutoFlythroughActive => _autoFlythroughActive;

        public CloudCameraPreset[] Presets
        {
            get
            {
                if (_presetSet != null && _presetSet.Presets != null && _presetSet.Presets.Length > 0)
                {
                    return _presetSet.Presets;
                }
                if (_inlinePresets == null || _inlinePresets.Length == 0)
                {
                    _inlinePresets = CloudCameraPreset.CreateDefaultPresets();
                }
                return _inlinePresets;
            }
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            if (_interiorMist == null)
            {
                _interiorMist = GetComponent<CloudInteriorMistController>();
            }

            SyncAnglesFromTransform();
            BindInputActions();
        }

        private void OnEnable()
        {
            EnableInputActions(true);
            SyncAnglesFromTransform();
            CloudSystemRegistry.ActiveTowerProvider?.UpdateStreamingCenter(transform.position);
        }

        private void OnDisable()
        {
            EnableInputActions(false);
            if (_cursorLocked)
            {
                SetCursorLock(false);
            }
        }

        public void SetPresetSet(CloudCameraPresetSet presetSet)
        {
            _presetSet = presetSet;
        }

#if ENABLE_INPUT_SYSTEM
        public void SetInputActions(InputActionAsset inputActions)
        {
            _inputActions = inputActions;
            BindInputActions();
            if (isActiveAndEnabled)
            {
                EnableInputActions(true);
            }
        }
#endif

        public void SetPresets(CloudCameraPreset[] presets)
        {
            if (presets != null && presets.Length > 0)
            {
                _inlinePresets = presets;
            }
        }

        public void SetHudVisible(bool visible)
        {
            _showOverlayHud = visible;
        }

        public void SetAutoFlythrough(bool active)
        {
            _autoFlythroughActive = active;
            if (active)
            {
                _isBlendingPreset = false;
                _velocity = Vector3.zero;
            }
            else
            {
                SyncAnglesFromTransform();
            }
        }

        /// <summary>
        /// Moves camera to one of the 6 verification presets immediately or via smooth blend.
        /// </summary>
        public bool ApplyPreset(int index, bool instant = false)
        {
            CloudCameraPreset[] presets = Presets;
            if (presets == null || index < 0 || index >= presets.Length)
            {
                return false;
            }

            _autoFlythroughActive = false;
            _activePresetIndex = index;
            CloudCameraPreset preset = presets[index];

            if (instant || !Application.isPlaying || _presetBlendDuration <= 0.01f)
            {
                _isBlendingPreset = false;
                _velocity = Vector3.zero;
                ApplyPresetImmediate(preset);
            }
            else
            {
                _isBlendingPreset = true;
                _blendElapsed = 0f;
                _blendStartPos = transform.position;
                _blendStartRot = transform.rotation;
                _blendStartFov = _camera != null ? _camera.fieldOfView : 60f;
                _blendTargetPreset = preset;
                _velocity = Vector3.zero;
            }

            return true;
        }

        /// <summary>
        /// Immediately positions the flight camera at a specific pose (used by Editor capture tools).
        /// </summary>
        public void ApplyPoseImmediate(Vector3 position, Quaternion rotation, float fieldOfView)
        {
            _isBlendingPreset = false;
            _autoFlythroughActive = false;
            _velocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            if (_camera != null)
            {
                _camera.fieldOfView = Mathf.Clamp(fieldOfView, 20f, 120f);
            }
            SyncAnglesFromTransform();
            CloudSystemRegistry.ActiveTowerProvider?.UpdateStreamingCenter(transform.position);
        }

        /// <summary>
        /// Evaluates a smooth continuous fly-through pose at normalized progress [0..1] across presets 1->2->3->4->5.
        /// Used for deterministic temporal stability captures.
        /// </summary>
        public void EvaluateFlythroughPose(float normalizedT, out Vector3 position, out Quaternion rotation, out float fov)
        {
            CloudCameraPreset[] presets = Presets;
            if (presets == null || presets.Length < 2)
            {
                position = transform.position;
                rotation = transform.rotation;
                fov = _camera != null ? _camera.fieldOfView : 60f;
                return;
            }

            // Traverse through presets 0 -> 1 -> 2 -> 3 -> 4 (hero, corridor, close-up, backlit, interior)
            int count = Mathf.Min(5, presets.Length);
            float scaled = Mathf.Repeat(normalizedT, 1f) * count;
            int idx0 = Mathf.FloorToInt(scaled) % count;
            int idx1 = (idx0 + 1) % count;
            float u = scaled - Mathf.Floor(scaled);
            float smoothU = u * u * (3f - 2f * u);

            CloudCameraPreset a = presets[idx0];
            CloudCameraPreset b = presets[idx1];

            Vector3 midArcOffset = Vector3.up * Mathf.Sin(u * Mathf.PI) * 18f;
            position = Vector3.Lerp(a.Position, b.Position, smoothU) + midArcOffset;
            rotation = Quaternion.Slerp(a.GetWorldRotation(), b.GetWorldRotation(), smoothU);
            fov = Mathf.Lerp(a.FieldOfView, b.FieldOfView, smoothU);
        }

        private void ApplyPresetImmediate(CloudCameraPreset preset)
        {
            transform.SetPositionAndRotation(preset.Position, preset.GetWorldRotation());
            if (_camera != null && preset.FieldOfView > 1f)
            {
                _camera.fieldOfView = preset.FieldOfView;
            }
            _currentBank = preset.RollDegrees;
            SyncAnglesFromTransform();
            CloudSystemRegistry.ActiveTowerProvider?.UpdateStreamingCenter(transform.position);
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            HandleUtilityHotkeys();

            if (_isBlendingPreset)
            {
                UpdatePresetBlend(Time.unscaledDeltaTime);
                return;
            }

            if (_autoFlythroughActive)
            {
                _autoFlythroughTime += Time.unscaledDeltaTime;
                float t = _autoFlythroughCycleSeconds > 0.1f
                    ? (_autoFlythroughTime / _autoFlythroughCycleSeconds)
                    : 0f;
                EvaluateFlythroughPose(t, out Vector3 pos, out Quaternion rot, out float fov);
                transform.SetPositionAndRotation(pos, rot);
                if (_camera != null)
                {
                    _camera.fieldOfView = fov;
                }
                return;
            }

            UpdateFreeFlight(Time.unscaledDeltaTime);
        }

        private void UpdatePresetBlend(float dt)
        {
            _blendElapsed += dt;
            float t = Mathf.Clamp01(_blendElapsed / Mathf.Max(0.01f, _presetBlendDuration));
            float smoothT = t * t * (3f - 2f * t);

            Vector3 targetPos = _blendTargetPreset.Position;
            Quaternion targetRot = _blendTargetPreset.GetWorldRotation();
            float targetFov = _blendTargetPreset.FieldOfView > 1f ? _blendTargetPreset.FieldOfView : 60f;

            transform.SetPositionAndRotation(
                Vector3.Lerp(_blendStartPos, targetPos, smoothT),
                Quaternion.Slerp(_blendStartRot, targetRot, smoothT));

            if (_camera != null)
            {
                _camera.fieldOfView = Mathf.Lerp(_blendStartFov, targetFov, smoothT);
            }

            if (t >= 1f)
            {
                _isBlendingPreset = false;
                _currentBank = _blendTargetPreset.RollDegrees;
                SyncAnglesFromTransform();
            }
        }

        private void UpdateFreeFlight(float dt)
        {
            ReadFlightInput(
                out Vector3 moveInput,
                out Vector2 lookDelta,
                out bool isBoosting,
                out float scrollSteps,
                out bool lookActive);

            if (Mathf.Abs(scrollSteps) > 0.001f)
            {
                float factor = Mathf.Pow(_scrollSpeedStep, scrollSteps);
                _cruiseSpeed = Mathf.Clamp(_cruiseSpeed * factor, _minCruiseSpeed, _maxCruiseSpeed);
            }

            if (moveInput.sqrMagnitude > 0.0001f && _isBlendingPreset)
            {
                _isBlendingPreset = false;
            }

            float prevTargetYaw = _targetYaw;
            if (lookActive && lookDelta.sqrMagnitude > 0f)
            {
                _targetYaw += lookDelta.x;
                _targetPitch = Mathf.Clamp(_targetPitch - lookDelta.y, -_pitchLimit, _pitchLimit);
            }

            float lookLerp = 1f - Mathf.Exp(-_lookSmoothing * dt);
            _yaw = Mathf.LerpAngle(_yaw, _targetYaw, lookLerp);
            _pitch = Mathf.Lerp(_pitch, _targetPitch, lookLerp);

            float yawVelocity = Mathf.DeltaAngle(prevTargetYaw, _targetYaw) / Mathf.Max(dt, 0.0001f);
            float targetBank = (-moveInput.x * _bankInputWeight - Mathf.Clamp(yawVelocity * 0.012f, -1f, 1f) * _bankTurnWeight) * _maxBankAngle;
            _currentBank = Mathf.Lerp(_currentBank, targetBank, 1f - Mathf.Exp(-_bankSmoothSpeed * dt));

            Quaternion orientation = Quaternion.Euler(_pitch, _yaw, 0f) * Quaternion.AngleAxis(_currentBank, Vector3.forward);
            transform.rotation = orientation;

            Quaternion moveBasis = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 desiredDir =
                (moveBasis * Vector3.forward) * moveInput.z +
                (moveBasis * Vector3.right) * moveInput.x +
                Vector3.up * moveInput.y;

            if (desiredDir.sqrMagnitude > 1f)
            {
                desiredDir.Normalize();
            }

            float targetSpeed = _cruiseSpeed * (isBoosting ? _boostMultiplier : 1f);
            Vector3 targetVelocity = desiredDir * targetSpeed;
            float response = desiredDir.sqrMagnitude > 0.001f ? _acceleration : _damping;
            _velocity = Vector3.Lerp(_velocity, targetVelocity, 1f - Mathf.Exp(-response * dt));

            transform.position += _velocity * dt;
            CloudSystemRegistry.ActiveTowerProvider?.UpdateStreamingCenter(transform.position);
        }

        private void HandleUtilityHotkeys()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) ApplyPreset(0, false);
                else if (kb.digit2Key.wasPressedThisFrame) ApplyPreset(1, false);
                else if (kb.digit3Key.wasPressedThisFrame) ApplyPreset(2, false);
                else if (kb.digit4Key.wasPressedThisFrame) ApplyPreset(3, false);
                else if (kb.digit5Key.wasPressedThisFrame) ApplyPreset(4, false);
                else if (kb.digit6Key.wasPressedThisFrame) ApplyPreset(5, false);
                else if (kb.digit7Key.wasPressedThisFrame) SetAutoFlythrough(!_autoFlythroughActive);

                if (kb.hKey.wasPressedThisFrame)
                {
                    _showOverlayHud = !_showOverlayHud;
                }

                if (kb.tabKey.wasPressedThisFrame)
                {
                    SetCursorLock(!_cursorLocked);
                }
                else if (kb.escapeKey.wasPressedThisFrame && _cursorLocked)
                {
                    SetCursorLock(false);
                }
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Alpha1)) ApplyPreset(0, false);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) ApplyPreset(1, false);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) ApplyPreset(2, false);
            else if (Input.GetKeyDown(KeyCode.Alpha4)) ApplyPreset(3, false);
            else if (Input.GetKeyDown(KeyCode.Alpha5)) ApplyPreset(4, false);
            else if (Input.GetKeyDown(KeyCode.Alpha6)) ApplyPreset(5, false);
            else if (Input.GetKeyDown(KeyCode.Alpha7)) SetAutoFlythrough(!_autoFlythroughActive);

            if (Input.GetKeyDown(KeyCode.H))
            {
                _showOverlayHud = !_showOverlayHud;
            }
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                SetCursorLock(!_cursorLocked);
            }
            else if (Input.GetKeyDown(KeyCode.Escape) && _cursorLocked)
            {
                SetCursorLock(false);
            }
#endif
        }

        private void ReadFlightInput(
            out Vector3 moveInput,
            out Vector2 lookDelta,
            out bool isBoosting,
            out float scrollSteps,
            out bool lookActive)
        {
            moveInput = Vector3.zero;
            lookDelta = Vector2.zero;
            isBoosting = false;
            scrollSteps = 0f;
            lookActive = false;

#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;

            if (_moveAction != null && _moveAction.enabled)
            {
                Vector2 move2D = _moveAction.ReadValue<Vector2>();
                moveInput.x = move2D.x;
                moveInput.z = move2D.y;
            }
            else if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveInput.z += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveInput.z -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveInput.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveInput.x -= 1f;
            }

            if (kb != null)
            {
                if (kb.eKey.isPressed || kb.spaceKey.isPressed) moveInput.y += 1f;
                if (kb.qKey.isPressed || kb.cKey.isPressed) moveInput.y -= 1f;
                isBoosting = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }

            if (_sprintAction != null && _sprintAction.enabled && _sprintAction.IsPressed())
            {
                isBoosting = true;
            }
            if (_jumpAction != null && _jumpAction.enabled && _jumpAction.IsPressed())
            {
                moveInput.y = Mathf.Max(moveInput.y, 1f);
            }
            if (_crouchAction != null && _crouchAction.enabled && _crouchAction.IsPressed())
            {
                moveInput.y = Mathf.Min(moveInput.y, -1f);
            }

            bool rmbPressed = mouse != null && mouse.rightButton.isPressed;
            lookActive = _cursorLocked || !_requireMouseButtonForLook || rmbPressed;

            if (lookActive && mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                lookDelta += delta * _mouseSensitivity;
            }

            if (pad != null)
            {
                Vector2 stickMove = pad.leftStick.ReadValue();
                if (stickMove.sqrMagnitude > 0.02f)
                {
                    moveInput.x = Mathf.Clamp(moveInput.x + stickMove.x, -1f, 1f);
                    moveInput.z = Mathf.Clamp(moveInput.z + stickMove.y, -1f, 1f);
                }

                Vector2 stickLook = pad.rightStick.ReadValue();
                if (stickLook.sqrMagnitude > 0.01f)
                {
                    lookActive = true;
                    lookDelta += stickLook * (_gamepadLookSensitivity * Time.unscaledDeltaTime);
                }

                if (pad.rightTrigger.ReadValue() > 0.1f) moveInput.y += pad.rightTrigger.ReadValue();
                if (pad.leftTrigger.ReadValue() > 0.1f) moveInput.y -= pad.leftTrigger.ReadValue();
                if (pad.leftStickButton.isPressed) isBoosting = true;
            }

            if (mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    scrollSteps = Mathf.Sign(scrollY);
                }
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            moveInput.x = Input.GetAxisRaw("Horizontal");
            moveInput.z = Input.GetAxisRaw("Vertical");
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space)) moveInput.y += 1f;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.C)) moveInput.y -= 1f;
            isBoosting = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            bool rmbPressed = Input.GetMouseButton(1);
            lookActive = _cursorLocked || !_requireMouseButtonForLook || rmbPressed;
            if (lookActive)
            {
                lookDelta.x = Input.GetAxis("Mouse X") * (_mouseSensitivity * 18f);
                lookDelta.y = Input.GetAxis("Mouse Y") * (_mouseSensitivity * 18f);
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.001f)
            {
                scrollSteps = Mathf.Sign(scroll);
            }
#endif
        }

        private void BindInputActions()
        {
#if ENABLE_INPUT_SYSTEM
            if (_inputActions == null)
            {
                return;
            }

            InputActionMap playerMap = _inputActions.FindActionMap("Player", false);
            if (playerMap == null)
            {
                return;
            }

            _moveAction = playerMap.FindAction("Move", false);
            _lookAction = playerMap.FindAction("Look", false);
            _sprintAction = playerMap.FindAction("Sprint", false);
            _jumpAction = playerMap.FindAction("Jump", false);
            _crouchAction = playerMap.FindAction("Crouch", false);
#endif
        }

        private void EnableInputActions(bool enable)
        {
#if ENABLE_INPUT_SYSTEM
            if (_inputActions == null)
            {
                return;
            }

            if (enable)
            {
                _inputActions.Enable();
            }
            else
            {
                _inputActions.Disable();
            }
#endif
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void SyncAnglesFromTransform()
        {
            Vector3 euler = transform.rotation.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            _pitch = Mathf.Clamp(_pitch, -_pitchLimit, _pitchLimit);
            _targetYaw = _yaw;
            _targetPitch = _pitch;
        }

        private void OnGUI()
        {
            if (!_showOverlayHud || !Application.isPlaying)
            {
                return;
            }

            CloudCameraPreset[] presets = Presets;
            string presetName = (_activePresetIndex >= 0 && _activePresetIndex < presets.Length)
                ? presets[_activePresetIndex].DisplayName
                : "Free Flight";

            GUI.Box(new Rect(14f, 14f, 405f, 108f), string.Empty);
            GUI.Label(new Rect(24f, 20f, 385f, 22f),
                $"ClouDream Flight | Preset [{_activePresetIndex + 1}]: {presetName}");
            GUI.Label(new Rect(24f, 42f, 385f, 22f),
                $"Speed: {_cruiseSpeed:F0} m/s (Scroll) | Shift: Boost | Tab: Lock Look | H: Hide HUD");
            GUI.Label(new Rect(24f, 64f, 385f, 22f),
                $"Keys 1-6: Camera Presets | Key 7: Auto Flythrough ({(_autoFlythroughActive ? "ON" : "OFF")})");
            float mist = _interiorMist != null ? _interiorMist.CurrentMistWeight : 0f;
            GUI.Label(new Rect(24f, 86f, 385f, 22f),
                $"Alt: {transform.position.y:F1}m | Mist: {mist:F2} | Pos: {transform.position:F0}");
        }
    }
}
