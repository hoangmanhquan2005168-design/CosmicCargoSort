using System;

namespace CosmicCargo.Player
{
    internal enum TutorialSignal
    {
        Started, MoveCommitted, InvalidDrop, DirectDelivery, Stored, StorageConsumed, LayerRevealed,
        BoosterUsed, ShuffleVerified, ShuffleUnavailable, TimerPressure, Paused, Resumed, Won, Failed, Restarted
    }

    // Optional analytics subscriber. No SDK, profile identifiers or network transport.
    public static class LearningEvents
    {
        public static event Action<string, int, string, int> Observed;

        internal static void Report(string name, int level, string step = null, int value = 0)
        {
            if (Observed == null) return;
            foreach (Action<string, int, string, int> observer in Observed.GetInvocationList())
                try { observer(name, level, step, value); }
                catch (Exception exception) { UnityEngine.Debug.LogException(exception); }
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Observed = null;
    }
}
