namespace CosmicCargo.Player
{
    public enum BoosterKind { Undo, Shuffle, ExtraSlot }

    public static class BoosterEconomy
    {
        // Release balance defaults, kept in one place.
        public const int StartingCoins = 200;
        public const int FirstClearCoins = 50;
        public const int MaximumHearts = 5;
        public const int HeartPeriodSeconds = 20 * 60;
        public const bool ChargeOnFailure = true;
        public const int UndoPrice = 50, ShufflePrice = 50, ExtraSlotPrice = 50;
        public const int InitialUndo = 3, InitialShuffle = 3, InitialExtraSlot = 3;
        public const int Count = 3;

        public static bool IsValid(BoosterKind kind) => (uint)kind < Count;
        public static string Name(BoosterKind kind) => kind == BoosterKind.ExtraSlot ? "Extra Slot" : kind.ToString();
        public static int Price(BoosterKind kind) => kind switch
        {
            BoosterKind.Undo => UndoPrice,
            BoosterKind.Shuffle => ShufflePrice,
            BoosterKind.ExtraSlot => ExtraSlotPrice,
            _ => 0
        };
        internal static int[] InitialInventory() => new[] { InitialUndo, InitialShuffle, InitialExtraSlot };
    }
}
