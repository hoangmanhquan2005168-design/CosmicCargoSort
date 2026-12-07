using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using UnityEngine;

public partial class GameManager
{
    private struct Placement
    {
        internal Item Item;
        internal SpawnPoint Point;
        internal int Depth;
    }

    private sealed class MoveRecord
    {
        internal GameManager Owner;
        internal (Cell cell, int depth, int promotions)[] Layers;
        internal Placement[] Items;
        internal readonly List<Item> Matched = new List<Item>(3);
        internal CargoRequirement[] Demand;
        internal StoredCargo[] Storage;
        internal int Order, Completed, Delivered, Overflow, Matches;
        internal int ComboMultiplier;
        internal float ComboRemaining, ComboClock;
        internal long Token;
        internal MatchSystem Matcher;

        internal void Discard()
        {
            foreach (var item in Matched)
                if (item && (!Owner || !Owner.recoveryItems.Contains(item))) Destroy(item.gameObject);
        }
    }

    private MoveRecord latestMove, pendingMove;
    // Reuse the pre-drop Undo snapshot for each cargo token. Keep the original
    // product instances alive so layer/position rollback never respawns substitutes.
    private readonly Dictionary<long, MoveRecord> storageRecovery = new Dictionary<long, MoveRecord>();
    private readonly HashSet<Item> recoveryItems = new HashSet<Item>();
    private MoveRecord offeredOverflowRecovery;

    private void RememberStorageRecovery(long token)
    {
        if (pendingMove == null) return;
        storageRecovery[token] = pendingMove;
        foreach (var placement in pendingMove.Items) if (placement.Item) recoveryItems.Add(placement.Item);
    }

    private MoveRecord OverflowRecoveryPoint()
    {
        // Full storage: slot 1 is the deliberate rollback boundary.
        if (storage[0] == null || !storageRecovery.TryGetValue(storage[0].token, out var record)) return null;
        return record.Items.All(p => p.Item && p.Point) && record.Layers.All(p => p.cell) ? record : null;
    }

    private void RestoreOverflowStorage()
    {
        var record = offeredOverflowRecovery;
        if (record == null) return;
        CancelShuffle();
        ReleaseHistory();
        pendingMove?.Discard();
        pendingMove = null;
        if (Motion) Motion.CancelCargoAndReconcile(this);
        // All captured objects still exist, including the overflowing matched trio.
        ApplyPlacements(record.Items, record.Layers, BoosterKind.Undo);
        orderIndex = record.Order;
        RestoreOrderCombo(record.ComboMultiplier, record.ComboRemaining, record.ComboClock);
        remaining = record.Demand.Select(r => new CargoRequirement(r.type, r.quantity)).ToArray();
        Array.Copy(record.Storage, storage, storage.Length);
        CompletedCount = record.Completed;
        DeliveredCount = record.Delivered;
        OverflowCount = record.Overflow;
        nextToken = record.Token;
        if (record.Matcher) record.Matcher.RestoreConfirmedMatches(record.Matches);
        // The extra bay was a paid action after this point; do not refund it.
        // Any restored cargo in that bay must still have its visual target.
        if (storage[StorageCapacity] != null && ActiveStorageCapacity == StorageCapacity)
        {
            ActiveStorageCapacity = StorageCapacity + 1;
            if (Motion) Motion.SetExtraStorage(true);
        }
        extraStorageUsed = storage[StorageCapacity] != null;
        IsPlacementSettling = false;
        offeredOverflowRecovery = null;
        if (Motion) Motion.CancelCargoAndReconcile(this);
    }
    private bool applyingBooster;
    private bool extraStorageUsed;
    private float nextBoosterTap;
    private CancellationTokenSource shuffleCancellation;
    private Task<CargoShuffle.Plan> shuffleTask;
    private Placement[] shuffleItems;
    private int shuffleCompletedCount;
    private bool shufflePreview;
    private CargoShuffle.Plan preparedShuffle;
    private Placement[] preparedShuffleItems;
    private BoosterKind? tutorialBoosterTarget;
    private string attemptId;
    private int shuffleSequence;
    public string BoosterFeedback { get; private set; }

    internal void BeginPlayerMove(MatchSystem matcher)
    {
        if (!boardManager) return;
        var cells = boardManager.ActiveCells();
        pendingMove = new MoveRecord
        {
            Owner = this,
            Layers = cells.Select(cell => (cell, cell.ActiveLayerIndex, cell.LayerAdvanceCount)).ToArray(),
            Items = cells.SelectMany(cell => cell.GetSpawnPoints())
                .SelectMany(point => point.GetAllItems().Select(item => new Placement { Item = item, Point = point, Depth = item.ShelfDepth })).ToArray(),
            Demand = GetOrderSnapshot(), Storage = (StoredCargo[])storage.Clone(), Order = orderIndex,
            Completed = CompletedCount, Delivered = DeliveredCount, Overflow = OverflowCount, Token = nextToken,
            ComboMultiplier = OrderComboMultiplier, ComboRemaining = OrderComboRemaining, ComboClock = orderComboElapsed,
            Matcher = matcher, Matches = matcher ? matcher.ConfirmedMatches : 0
        };
    }

    internal void RetireMatchedItem(Item item)
    {
        item.Hide();
        if (pendingMove != null && (CanInteract || reviveHold) || recoveryItems.Contains(item))
        {
            pendingMove?.Matched.Add(item);
            item.gameObject.SetActive(false);
            // Keep the authored local scale: worldPositionStays would convert it to the GameManager's scale (×1.25),
            // and Undo re-attaches with SetParent(false), so each undone match enlarged the items.
            item.transform.SetParent(transform, false);
        }
        else Destroy(item.gameObject);
    }

    internal void FinishPlayerMove(bool committed)
    {
        if (committed && CanInteract && pendingMove != null)
        {
            ReleaseHistory();
            latestMove = pendingMove;
        }
        else pendingMove?.Discard();
        pendingMove = null;
    }

    private void ReleaseHistory()
    {
        latestMove?.Discard();
        latestMove = null;
    }

    private void ResetBoosters()
    {
        foreach (var item in recoveryItems) if (item && !item.currentSpawn) Destroy(item.gameObject);
        recoveryItems.Clear();
        storageRecovery.Clear();
        offeredOverflowRecovery = null;
        IsPlacementSettling = false;
        CancelShuffle();
        ReleaseHistory();
        pendingMove?.Discard();
        pendingMove = null;
        attemptId = Guid.NewGuid().ToString("N");
        shuffleSequence = 0;
        nextBoosterTap = 0;
        BoosterFeedback = null;
        if (ActiveStorageCapacity != StorageCapacity && Motion) Motion.SetExtraStorage(false);
        ActiveStorageCapacity = StorageCapacity;
        extraStorageUsed = false;
    }

    internal void SetTutorialBoosterTarget(BoosterKind? kind) => tutorialBoosterTarget = kind;
    internal bool IsTutorialBoosterTarget(BoosterKind kind) => tutorialBoosterTarget == kind;
    internal bool CanUseBoosterTutorial(BoosterKind kind) => PlayerSession.Data != null &&
        PlayerSession.Data.CanUseBoosterTutorial(kind, TutorialLevel);

    public string BoosterUnavailableReason(BoosterKind kind)
        => BoosterUnavailableReason(kind, tutorialBoosterTarget == kind);

    private string BoosterUnavailableReason(BoosterKind kind, bool tutorialTap)
    {
        if (!BoosterEconomy.IsValid(kind)) return "Unknown booster";
        bool boardInput = isActiveAndEnabled && !isGameOver && !isPaused && !restarting && !applyingBooster && !reviveHold;
        if ((!tutorialTap && !CanInteract) || (tutorialTap && (!boardInput || UiSceneTransition.Busy)))
            return isPaused ? "Paused" : "Level unavailable";
        if (tutorialTap && !CanUseBoosterTutorial(kind)) return "Tutorial unavailable";
        if (PlayerSession.Data != null && !PlayerSession.Data.CanUseBoosterInRun(kind, TutorialLevel))
            return $"Unlocks at Level {OnboardingMilestones.UnlockLevel(kind)}";
        if (shuffleTask != null) return "Checking shuffle...";
        if (kind == BoosterKind.Undo && latestMove == null) return "No move to undo";
        if (kind == BoosterKind.ExtraSlot && ActiveStorageCapacity > StorageCapacity) return "Extra Slot already active";
        if (activeDrag || IsPlacementSettling || Time.unscaledTime < nextBoosterTap || (Motion && Motion.HasPendingCargo)) return "Wait for the board";
        if (PlayerSession.Data == null || !PlayerSession.Data.CanWrite) return "Save unavailable";
        if (!tutorialTap && PlayerSession.Data.BoosterQuantity(kind) == 0) return "Out of charges. Visit the Shop";
        return null;
    }

    private bool BoardSettled(Cell[] cells) => cells.All(cell => !cell.IsRevealing &&
        cell.GetSpawnPoints().All(point => point.GetAllItems().All(item => item && !item.HasUnsettledMotion)));

    public bool TryUseBooster(BoosterKind kind)
    {
        return TryUseBooster(kind, tutorialBoosterTarget == kind);
    }

    private bool TryUseBooster(BoosterKind kind, bool tutorialFree)
    {
        string reason = BoosterUnavailableReason(kind, tutorialFree);
        if (reason != null || !boardManager)
        {
            BoosterFeedback = reason ?? "Board unavailable";
            return false;
        }
        var cells = boardManager.ActiveCells();
        if (!BoardSettled(cells))
        {
            BoosterFeedback = "Wait for the board";
            return false;
        }
        switch (kind)
        {
            case BoosterKind.Undo:
                if (latestMove.Items.Any(entry => !entry.Item || !entry.Point))
                {
                    ReleaseHistory();
                    BoosterFeedback = "The previous move is unavailable";
                    return false;
                }
                    return ActivateBooster(kind, RestoreLastMove, tutorialFree);
            case BoosterKind.ExtraSlot:
                if (!Motion || !Motion.CanShowExtraStorage)
                {
                    BoosterFeedback = "Storage view unavailable";
                    return false;
                }
                return ActivateBooster(kind, () =>
                {
                    Motion.SetExtraStorage(true);
                    ActiveStorageCapacity++;
                    extraStorageUsed = false;
                    Motion.RefreshCargoState(this);
                }, tutorialFree);
            default:
                if (preparedShuffle != null)
                {
                    var plan = preparedShuffle;
                    var items = preparedShuffleItems;
                    preparedShuffle = null;
                    preparedShuffleItems = null;
                    return ApplyShuffle(plan, items, tutorialFree);
                }
                return BeginShuffle(cells);
        }
    }

    private bool ActivateBooster(BoosterKind kind, Action applyPreparedMove, bool tutorialFree = false)
    {
        applyingBooster = true;
        try
        {
            var profile = PlayerSession.Data;
            bool firstUse = profile.GetTutorialProgress(OnboardingMilestones.BoosterUseId(kind)) == TutorialProgress.None;
            var result = tutorialFree
                ? profile.ConsumeBoosterTutorial(kind, applyPreparedMove, TutorialLevel)
                : profile.ConsumeBooster(kind, applyPreparedMove, TutorialLevel);
            BoosterFeedback = result == PlayerResult.Applied ? BoosterEconomy.Name(kind) + " used" : "Booster unavailable: " + result;
            if (result != PlayerResult.Applied) return false;
            CosmicCargo.Audio.GameAudio.PlayBoosterUsed(kind);
            nextBoosterTap = Time.unscaledTime + .2f;
            Signal(TutorialSignal.BoosterUsed, value: (int)kind);
            if (firstUse && profile.GetTutorialProgress(OnboardingMilestones.BoosterUseId(kind)) == TutorialProgress.FirstUsed)
                LearningEvents.Report("BoosterFirstUsed", TutorialLevel, value: (int)kind);
            if (kind != BoosterKind.Shuffle) InvalidateShuffleLesson();
            return true;
        }
        finally { applyingBooster = false; }
    }

    private void RestoreLastMove()
    {
        var record = latestMove;
        latestMove = null;
        ApplyPlacements(record.Items, record.Layers, BoosterKind.Undo);
        orderIndex = record.Order;
        RestoreOrderCombo(record.ComboMultiplier, record.ComboRemaining, record.ComboClock);
        remaining = record.Demand.Select(r => new CargoRequirement(r.type, r.quantity)).ToArray();
        Array.Copy(record.Storage, storage, storage.Length);
        // Undo may restore cargo that was in the temporary bay before it drained.
        if (storage[StorageCapacity] != null && ActiveStorageCapacity == StorageCapacity)
        {
            ActiveStorageCapacity = StorageCapacity + 1;
            if (Motion) Motion.SetExtraStorage(true);
        }
        if (storage[StorageCapacity] != null) extraStorageUsed = true;
        nextToken = record.Token;
        CompletedCount = record.Completed;
        DeliveredCount = record.Delivered;
        OverflowCount = record.Overflow;
        if (record.Matcher) record.Matcher.RestoreConfirmedMatches(record.Matches);
        if (Motion) Motion.CancelCargoAndReconcile(this);
    }

    private static void ApplyPlacements(Placement[] placements, (Cell cell, int depth, int promotions)[] layers, BoosterKind kind)
    {
        // Capture only presentation coordinates. The placement transaction keeps its original order.
        var seconds = MotionRuntime.Reduced ? 0f : MotionRuntime.Settings.BoosterSeconds(kind);
        var visuals = seconds > 0 ? new ProductMotion[placements.Length] : null;
        var origins = seconds > 0 ? new Vector3[placements.Length] : null;
        if (visuals != null)
            for (int i = 0; i < placements.Length; i++)
            {
                var motion = placements[i].Item.GetComponent<ProductMotion>();
                if (!motion || !motion.Visual || !placements[i].Item.IsVisible) continue;
                visuals[i] = motion;
                origins[i] = motion.Visual.position;
            }
        foreach (var layer in layers)
            foreach (var point in layer.cell.GetSpawnPoints()) point.DetachForBoardEdit();
        foreach (var entry in placements) entry.Point.AttachForBoardEdit(entry.Item, entry.Depth);
        foreach (var entry in placements) entry.Item.RestoreToShelf();
        foreach (var layer in layers) layer.cell.RestoreLayer(layer.depth, layer.promotions);
        foreach (var entry in placements) entry.Item.SnapShelfPresentation();
        Physics.SyncTransforms();
        if (visuals != null)
            for (int i = 0; i < placements.Length; i++)
                if (visuals[i] && placements[i].Item.IsVisible)
                    visuals[i].PlayBoosterTravel(origins[i], seconds, kind == BoosterKind.Shuffle);
    }

    internal bool HasVerifiedShuffleLesson => preparedShuffle != null;

    internal bool PrepareShuffleLesson() => TutorialCanPresent && BoosterUnavailableReason(BoosterKind.Shuffle) == null &&
        preparedShuffle == null && BeginShuffle(boardManager.ActiveCells(), preview: true);

    private bool BeginShuffle(Cell[] cells, bool preview = false)
    {
        if (cells.Length > 64 || cells.Any(cell => cell.GetMaxLayerCount() - cell.ActiveLayerIndex > 30) ||
            boardManager.GetTotalItemCount() > 300 || AllOrdersComplete)
        {
            if (!preview) BoosterFeedback = "No shuffle available for this board";
            return false;
        }
        var placement = new List<Placement>();
        var encoded = new string[cells.Length];
        for (int c = 0; c < cells.Length; c++)
        {
            var cell = cells[c];
            var points = cell.GetSpawnPoints();
            int count = Mathf.Max(1, cell.GetMaxLayerCount() - cell.ActiveLayerIndex);
            var slots = new char[count * 3];
            for (int index = 0; index < slots.Length; index++)
            {
                var point = points[index % 3];
                int depth = cell.ActiveLayerIndex + index / 3;
                var item = point.AtDepth(depth);
                // Same codec as LevelSolver/CargoShuffle; '0' + id broke IDs 10+ (':'..'@' never matched, 17+ became 10+).
                slots[index] = item ? ItemTypeCatalog.Encode(item.Type) : '-';
                if (item) placement.Add(new Placement { Item = item, Point = point, Depth = depth });
            }
            encoded[c] = new string(slots);
        }
        var buffered = new string(storage.Take(ActiveStorageCapacity).Select(cargo => cargo != null ? ItemTypeCatalog.Encode(cargo.type) : '-').ToArray());
        var orders = sequence.Skip(orderIndex).Select((order, index) =>
        {
            var demand = new int[ItemTypeCatalog.Count];
            foreach (var req in index == 0 ? remaining : (IEnumerable<CargoRequirement>)order.requirements)
                demand[(int)req.type] = req.quantity;
            return demand;
        }).ToArray();
        shuffleItems = placement.ToArray();
        shuffleCompletedCount = CompletedCount;
        shufflePreview = preview;
        shuffleCancellation = new CancellationTokenSource();
        var token = shuffleCancellation.Token;
        int seed = unchecked(0x45B1 + ++shuffleSequence * 7919);
        shuffleTask = Task.Run(() => CargoShuffle.Find(encoded, buffered, orders, seed, token), token);
        if (!preview) BoosterFeedback = "Checking shuffle...";
        return true;
    }

    private void PollShuffle()
    {
        if (shuffleTask == null) return;
        if (!CanInteract || UiSceneTransition.Busy) { CancelShuffle(); return; }
        if (!shuffleTask.IsCompleted) return;
        var task = shuffleTask;
        var original = shuffleItems;
        bool preview = shufflePreview;
        ClearShuffleSearch();
        if (task.Status != TaskStatus.RanToCompletion || task.Result == null || CompletedCount != shuffleCompletedCount ||
            boardManager.GetTotalItemCount() != original.Length ||
            original.Any(entry => !entry.Item || entry.Item.currentSpawn != entry.Point || entry.Item.ShelfDepth != entry.Depth))
        {
            if (!preview) BoosterFeedback = "No verified shuffle found";
            Signal(TutorialSignal.ShuffleUnavailable);
            return;
        }
        if (preview)
        {
            preparedShuffle = task.Result;
            preparedShuffleItems = original;
            Signal(TutorialSignal.ShuffleVerified);
            return;
        }
        ApplyShuffle(task.Result, original);
    }

    private bool ApplyShuffle(CargoShuffle.Plan plan, Placement[] original, bool tutorialFree = false)
    {
        if (boardManager.GetTotalItemCount() != original.Length ||
            original.Any(entry => !entry.Item || entry.Item.currentSpawn != entry.Point || entry.Item.ShelfDepth != entry.Depth))
            return false;
        var permutation = plan.From;
        var modified = new Placement[original.Length];
        for (int i = 0; i < modified.Length; i++)
        {
            modified[i] = original[i];
            modified[i].Item = original[permutation[i]].Item;
        }
        var layers = boardManager.ActiveCells().Select(cell => (cell, cell.ActiveLayerIndex, cell.LayerAdvanceCount)).ToArray();
        return ActivateBooster(BoosterKind.Shuffle, () =>
        {
            ReleaseHistory();
            ApplyPlacements(modified, layers, BoosterKind.Shuffle);
            if (Motion) Motion.CancelCargoAndReconcile(this);
        }, tutorialFree);
    }

    private void CancelShuffle()
    {
        if (shuffleTask != null && !shufflePreview) BoosterFeedback = "Shuffle cancelled";
        ClearShuffleSearch();
        preparedShuffle = null;
        preparedShuffleItems = null;
    }

    private void InvalidateShuffleLesson()
    {
        bool verified = preparedShuffle != null;
        if (shufflePreview) ClearShuffleSearch();
        preparedShuffle = null;
        preparedShuffleItems = null;
        if (verified) Signal(TutorialSignal.ShuffleUnavailable);
    }

    private void ClearShuffleSearch()
    {
        var previous = shuffleTask;
        shuffleTask = null;
        shuffleItems = null;
        shufflePreview = false;
        if (shuffleCancellation != null)
        {
            shuffleCancellation.Cancel();
            shuffleCancellation.Dispose();
            shuffleCancellation = null;
        }
        if (previous != null)
            _ = previous.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }
}
