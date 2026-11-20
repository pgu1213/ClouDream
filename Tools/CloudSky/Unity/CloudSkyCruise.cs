using UnityEngine;
using UnityEngine.InputSystem;

namespace CloudTransferStudy.Sky
{
    public sealed class CloudSkyCruise : MonoBehaviour
    {
        public bool Cruise;
        public float DistanceFlown;

        /// <summary>Fly continuously through the environment on P; ordinary movement or reset immediately returns control to the player.</summary>
        private void Update()
        {
            if (!Application.isFocused && InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus) { return; }
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) { return; }
            if (keyboard.pKey.wasPressedThisFrame) { Cruise = !Cruise; }
            if (keyboard.wKey.isPressed || keyboard.aKey.isPressed || keyboard.sKey.isPressed || keyboard.dKey.isPressed
                || keyboard.qKey.isPressed || keyboard.eKey.isPressed || keyboard.rKey.wasPressedThisFrame
                || keyboard.f1Key.wasPressedThisFrame || keyboard.f2Key.wasPressedThisFrame || keyboard.f3Key.wasPressedThisFrame)
            {
                Cruise = false;
            }
            if (!Cruise) { return; }
            CloudFieldFlightCamera flight = GetComponent<CloudFieldFlightCamera>();
            float speed = flight.BaseSpeed;
            if (keyboard.leftShiftKey.isPressed) { speed *= flight.SprintMultiplier; }
            if (keyboard.leftCtrlKey.isPressed) { speed *= flight.InspectMultiplier; }
            float distance = speed * Mathf.Min(Time.unscaledDeltaTime, .1f);
            transform.position += transform.forward * distance;
            DistanceFlown += distance;
        }
    }
}
