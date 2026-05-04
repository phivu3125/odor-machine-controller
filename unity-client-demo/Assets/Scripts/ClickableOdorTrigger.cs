using UnityEngine;

namespace OdorDemo
{
    /// <summary>
    /// Attach to any GameObject. Trigger the odor directly from the Inspector
    /// by ticking one of the action checkboxes:
    ///
    ///   • Diffuse Now  → sends a diffuse_smell request, then auto-resets.
    ///   • Stop Now     → sends a stop_smell request, then auto-resets.
    ///
    /// No need to click the GameObject in the Scene view, and no kebab menu.
    /// Requires Play mode so TCPClientManager is connected and SmellTasteManager
    /// is alive in the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClickableOdorTrigger : MonoBehaviour
    {
        [Header("Odor")]
        [SerializeField] private SmellType smellType = SmellType.Strawberry;

        [Header("Duration")]
        [Tooltip("Milliseconds to diffuse. Used by 'Diffuse Now' only.")]
        [SerializeField, Min(1)] private int durationMs = 5000;

        [Header("Inspector Actions (tick to fire, auto-resets)")]
        [Tooltip("Tick this in the Inspector to diffuse the selected smell once.")]
        [SerializeField] private bool diffuseNow;

        [Tooltip("Tick this in the Inspector to stop the selected smell once.")]
        [SerializeField] private bool stopNow;

        // Re-entry guard: OnValidate can fire repeatedly during inspector edits
        // and domain reloads; we only want to act on the rising edge of each tick.
        [System.NonSerialized] private bool _diffusePrev;
        [System.NonSerialized] private bool _stopPrev;

        private void OnValidate()
        {
            // Rising edge on diffuseNow → fire once, then reset.
            if (diffuseNow && !_diffusePrev)
            {
                // Defer the actual call so we don't run engine-affecting code
                // inside OnValidate (which Unity warns about).
#if UNITY_EDITOR
                UnityEditor.EditorApplication.delayCall += DiffuseFromInspector;
#else
                DiffuseFromInspector();
#endif
                diffuseNow = false;
            }
            _diffusePrev = diffuseNow;

            // Rising edge on stopNow → fire once, then reset.
            if (stopNow && !_stopPrev)
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.delayCall += StopFromInspector;
#else
                StopFromInspector();
#endif
                stopNow = false;
            }
            _stopPrev = stopNow;
        }

        // ------------------------------------------------------------------
        // Public API – also callable from other scripts / tests.
        // ------------------------------------------------------------------

        public void DiffuseFromInspector()
        {
            if (this == null) return; // delayCall safety after domain reload
            if (!CheckManagerReady()) return;

            if (durationMs <= 0)
            {
                Debug.LogWarning(
                    $"[OdorTrigger] refusing to send duration={durationMs}");
                return;
            }

            SmellManager.Instance.DiffuseSmell(smellType, durationMs);
            Debug.Log(
                $"[OdorTrigger] diffuse {smellType} for {durationMs} ms");
        }

        public void StopFromInspector()
        {
            if (this == null) return; // delayCall safety after domain reload
            if (!CheckManagerReady()) return;

            SmellManager.Instance.StopSmell(smellType);
            Debug.Log($"[OdorTrigger] stop {smellType}");
        }

        // ------------------------------------------------------------------

        private bool CheckManagerReady()
        {
            if (SmellManager.Instance == null)
            {
                Debug.LogWarning(
                    "[OdorTrigger] no SmellTasteManager in scene (add the " +
                    "SmellManager GameObject and enter Play mode).");
                return false;
            }
            if (TCPClientManager.Instance == null ||
                !TCPClientManager.Instance.IsConnected)
            {
                Debug.LogWarning(
                    "[OdorTrigger] TCPClientManager is not connected. " +
                    "Enter Play mode first so the client connects to the server.");
                return false;
            }
            return true;
        }
    }
}
