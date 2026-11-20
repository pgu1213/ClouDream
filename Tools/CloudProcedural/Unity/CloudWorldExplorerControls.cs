using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CloudTransferStudy.Procedural
{
    public sealed class CloudWorldExplorerControls : MonoBehaviour
    {
        public CloudProceduralRenderer Renderer;
        public RawImage MapImage;
        public GameObject MapPanel;
        public Text Legend;

        /// <summary>Regenerate by seed or reveal the actual distribution input without any hand-placed cloud edits.</summary>
        private void Update()
        {
            if (Renderer.Formation != null && MapImage != null)
            {
                MapImage.texture = Renderer.Formation.Map;
                Legend.text = "Seed " + Renderer.Formation.Seed + "\nR coverage / G growth / B size\nN next seed / M map / F4 above";
            }
            if (!Application.isFocused && InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus) { return; }
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) { return; }
            if (keyboard.nKey.wasPressedThisFrame)
            {
                int seed = Renderer.Profile.Seed;
                if (Renderer.Formation != null) { seed = Renderer.Formation.Seed; }
                Renderer.RuntimeSeed = seed + 1;
                Renderer.Rebuild();
            }
            if (keyboard.mKey.wasPressedThisFrame && MapPanel != null)
            {
                MapPanel.SetActive(!MapPanel.activeSelf);
            }
            if (keyboard.f4Key.wasPressedThisFrame)
            {
                GetComponent<CloudFieldFlightCamera>().Visit(3);
            }
        }
    }
}
