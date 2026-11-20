using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CloudTransferStudy
{
    public class CloudFieldFlightCamera : MonoBehaviour
    {
        public float BaseSpeed = 35;
        public float SprintMultiplier = 4;
        public float InspectMultiplier = .2f;
        public float MouseSensitivity = .12f;
        public CloudViewRenderer Field;
        public Text Status;
        public Canvas HelpCanvas;

        public float TravelDistance;
        public int InputMoveFrames;
        public float AppliedMovementSeconds;
        public float ActualSpeed;

        private Vector3 homePosition;
        private Quaternion homeRotation;
        private float yaw;
        private float pitch;
        private bool looking;
        private float smoothedFrameSeconds;
        private float nextStatus;

        /// <summary>Remember the authored field overview without taking the user's cursor on entering Play.</summary>
        private void OnEnable()
        {
            homePosition = transform.position;
            homeRotation = transform.rotation;
            SyncAngles();
        }

        /// <summary>Keep mouse angles synchronized when resetting or teleporting to an inspection viewpoint.</summary>
        private void SyncAngles()
        {
            yaw = transform.eulerAngles.y;
            pitch = transform.eulerAngles.x;
            if (pitch > 180)
            {
                pitch -= 360;
            }
        }

        /// <summary>Leave the editor usable after stopping Play or disabling the flight camera.</summary>
        private void OnDisable()
        {
            ReleasePointer();
        }

        /// <summary>Release mouse capture when the Game view or application loses focus.</summary>
        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                ReleasePointer();
            }
        }

        /// <summary>Restore the normal pointer independently of movement and quality controls.</summary>
        private void ReleasePointer()
        {
            looking = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>Return to the saved overview while retaining the user's chosen flight speed.</summary>
        public void ResetView()
        {
            transform.SetPositionAndRotation(homePosition, homeRotation);
            SyncAngles();
            ReleasePointer();
        }

        /// <summary>Move to one of three deliberate inspection points without bypassing normal camera rendering.</summary>
        public void Visit(int viewpoint)
        {
            Vector3 generatedPosition;
            Vector3 generatedTarget;
            if (Field.TryGetViewPose(viewpoint, out generatedPosition, out generatedTarget))
            {
                transform.position = generatedPosition;
                Vector3 up = Vector3.up;
                if (Mathf.Abs((generatedTarget - generatedPosition).normalized.y) > .999f)
                {
                    up = Vector3.forward;
                }
                transform.LookAt(generatedTarget, up);
                SyncAngles();
                return;
            }
            if (viewpoint == 1)
            {
                transform.position = new Vector3(-20, 45, 15);
                transform.LookAt(new Vector3(-20, 44, 28));
            }
            else if (viewpoint == 2)
            {
                transform.position = new Vector3(110, 82, 90);
                transform.LookAt(new Vector3(0, 45, 90));
            }
            else
            {
                ResetView();
                return;
            }
            SyncAngles();
        }

        /// <summary>Read real Input System keyboard/mouse state for fast free flight with an optional precision modifier.</summary>
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
            {
                return;
            }
            if (!Application.isFocused && InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus)
            {
                ActualSpeed = 0;
                return;
            }
            if (mouse.rightButton.wasPressedThisFrame)
            {
                looking = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (mouse.rightButton.wasReleasedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            {
                ReleasePointer();
            }
            if (looking)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * MouseSensitivity;
                pitch = Mathf.Clamp(pitch - delta.y * MouseSensitivity, -89, 89);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .01f)
            {
                BaseSpeed = Mathf.Clamp(BaseSpeed * Mathf.Pow(1.2f, scroll / 120), 2, 300);
            }
            Vector3 movement = Vector3.zero;
            if (keyboard.wKey.isPressed) { movement.z += 1; }
            if (keyboard.sKey.isPressed) { movement.z -= 1; }
            if (keyboard.dKey.isPressed) { movement.x += 1; }
            if (keyboard.aKey.isPressed) { movement.x -= 1; }
            if (keyboard.eKey.isPressed || keyboard.spaceKey.isPressed) { movement.y += 1; }
            if (keyboard.qKey.isPressed) { movement.y -= 1; }

            ActualSpeed = BaseSpeed;
            if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
            {
                ActualSpeed *= SprintMultiplier;
            }
            if (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)
            {
                ActualSpeed *= InspectMultiplier;
            }
            Vector3 horizontal = transform.right * movement.x + transform.forward * movement.z;
            Vector3 velocity = horizontal + Vector3.up * movement.y;
            if (velocity.sqrMagnitude > 0)
            {
                // Editor stalls or returning from a background pause must not teleport the camera.
                float inputSeconds = Mathf.Min(Time.unscaledDeltaTime, .1f);
                AppliedMovementSeconds += inputSeconds;
                Vector3 displacement = velocity.normalized * ActualSpeed * inputSeconds;
                transform.position += displacement;
                TravelDistance += displacement.magnitude;
                InputMoveFrames++;
            }
            if (keyboard.rKey.wasPressedThisFrame) { ResetView(); }
            if (keyboard.f1Key.wasPressedThisFrame) { Visit(0); }
            if (keyboard.f2Key.wasPressedThisFrame) { Visit(1); }
            if (keyboard.f3Key.wasPressedThisFrame) { Visit(2); }
            if (keyboard.digit1Key.wasPressedThisFrame) { Field.SetQuality(0); }
            if (keyboard.digit2Key.wasPressedThisFrame) { Field.SetQuality(1); }
            if (keyboard.digit3Key.wasPressedThisFrame) { Field.SetQuality(2); }
            if (keyboard.hKey.wasPressedThisFrame && HelpCanvas != null)
            {
                HelpCanvas.enabled = !HelpCanvas.enabled;
            }
        }

        /// <summary>Keep help and live generation status current even while the input pointer belongs to another app.</summary>
        private void LateUpdate()
        {
            smoothedFrameSeconds = Mathf.Lerp(smoothedFrameSeconds, Time.unscaledDeltaTime, .08f);
            if (Status != null && Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .15f;
                Status.text = Field.StatusLabel
                    + "\n" + BaseSpeed.ToString("0") + " m/s   SHIFT " + (BaseSpeed * SprintMultiplier).ToString("0") + " m/s"
                    + "   |   " + Field.QualityName + "   |   " + (smoothedFrameSeconds * 1000).ToString("0.0") + " ms frame"
                    + "\nWASD fly   RMB look   Q/E down/up   SHIFT boost   CTRL precision   Wheel speed"
                    + "\nR reset   F1 overview   F2 near   F3 side   1/2/3 quality   H hide help   ESC release mouse" + Field.ExtraControlHint;
            }
        }
    }
}
