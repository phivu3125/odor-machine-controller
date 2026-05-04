using System.Collections.Generic;
using UnityEngine;

namespace OdorDemo
{
    /// <summary>
    /// Semantic smell categories used by the demo scene.
    /// Mapping: Strawberry→odor4, Lemon→odor5, Coffee→odor6 (see SmellTypeNames).
    ///
    /// NOTE: Numeric values are pinned explicitly to preserve compatibility with
    /// scenes/prefabs that already serialized SmellType as an integer index
    /// (e.g. Demo.unity stores smellType: 5 = Strawberry). Do NOT renumber.
    /// </summary>
    public enum SmellType
    {
        None = 0,
        Strawberry = 5,
        Lemon = 6,
        Coffee = 7
    }

    /// <summary>
    /// Maps SmellType enum values to the string odor names the Python server expects.
    /// Kept deliberately static / simple — no StreamingAssets overrides in the demo.
    /// </summary>
    public static class SmellTypeNames
    {
        public static readonly Dictionary<SmellType, string> Names =
            new Dictionary<SmellType, string>
            {
                { SmellType.None,       ""       },
                { SmellType.Strawberry, "odor4"  },
                { SmellType.Lemon,      "odor5"  },
                { SmellType.Coffee,     "odor6"  }
            };

        public static string NameFor(SmellType t)
        {
            return Names.TryGetValue(t, out var n) ? n : "";
        }
    }

    /// <summary>
    /// Thin wrapper that translates a SmellType + duration into a TCPClientManager call.
    /// Duration is NEVER hardcoded here — callers pass it in.
    /// </summary>
    public class SmellManager : MonoBehaviour
    {
        public static SmellManager Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Diffuse a single smell for durationMs milliseconds.</summary>
        public void DiffuseSmell(SmellType smell, int durationMs)
        {
            if (TCPClientManager.Instance == null)
            {
                Debug.LogWarning("[SmellTaste] no TCPClientManager in scene");
                return;
            }
            string name = SmellTypeNames.NameFor(smell);
            if (string.IsNullOrEmpty(name))
            {
                Debug.LogWarning($"[SmellTaste] no mapping for {smell}");
                return;
            }
            TCPClientManager.Instance.DiffuseSmell(
                new List<string> { name }, durationMs);
        }

        /// <summary>Stop a single smell.</summary>
        public void StopSmell(SmellType smell)
        {
            if (TCPClientManager.Instance == null)
            {
                Debug.LogWarning("[SmellTaste] no TCPClientManager in scene");
                return;
            }
            string name = SmellTypeNames.NameFor(smell);
            if (string.IsNullOrEmpty(name))
            {
                Debug.LogWarning($"[SmellTaste] no mapping for {smell}");
                return;
            }
            TCPClientManager.Instance.StopSmell(new List<string> { name });
        }
    }
}
