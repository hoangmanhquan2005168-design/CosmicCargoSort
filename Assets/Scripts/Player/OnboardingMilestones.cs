using System;

namespace CosmicCargo.Player
{
    [Flags]
    public enum TutorialProgress
    {
        None = 0,
        Introduced = 1,
        Completed = 2,
        Skipped = 4,
        FirstUsed = 8,
        // Records the one-time free tutorial activation separately from inventory use.
        FreeUseConsumed = 16
    }

    public static class OnboardingMilestones
    {
        public const int UndoLevel = 4, ExtraSlotLevel = 6, ShuffleLevel = 8;

        public static int UnlockLevel(BoosterKind kind) => kind switch
        {
            BoosterKind.Undo => UndoLevel,
            BoosterKind.ExtraSlot => ExtraSlotLevel,
            BoosterKind.Shuffle => ShuffleLevel,
            _ => int.MaxValue
        };

        internal static string BoosterUseId(BoosterKind kind) => "BOOSTER_FIRST_USE_" + kind;
        internal static string BoosterTutorialFreeUseId(BoosterKind kind) => "BOOSTER_TUTORIAL_FREE_" + kind;
    }
}
