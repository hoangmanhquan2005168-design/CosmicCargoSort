using UnityEngine;

namespace CosmicCargo.Motion
{
    // Configuration only; never owns gameplay or duplicates SceneMotionDirector.
    [DefaultExecutionOrder(-1000)]
    public sealed class UiMotionContext : MonoBehaviour
    {
        public MotionSettings settings;
        private static UiMotionContext owner;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwner() { owner = null; }
        private void OnEnable() { owner = this; MotionRuntime.UiSettings = settings; }
        private void OnDisable() { if (owner == this) { owner = null; MotionRuntime.UiSettings = null; } }
    }
}
