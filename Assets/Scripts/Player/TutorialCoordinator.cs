using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace CosmicCargo.Player
{
    // Decides which tutorial step to show from game signals and saved progress; TutorialView only draws it.
    internal sealed class TutorialCoordinator : MonoBehaviour, IPointerClickHandler
    {
        internal const string Intro = "L1_FIRST_ORDER", Drag = "L1_GUIDED_DRAG", Reveal = "L2_SHARED_REVEAL",
            Storage = "L3_STORAGE_ROUTE", Undo = "L4_UNDO_FIRST_USE", Capacity = "L5_STORAGE_CAPACITY",
            Extra = "L6_EXTRA_SLOT_NEAR_FULL", Shuffle = "L8_SHUFFLE_VERIFIED", Timer = "L9_TIMER_PRESSURE";
        internal const string MatchDelivery = "L1_MATCH_DELIVERED", NextOrder = "L1_NEXT_ORDER";
        // IDs above are durable save keys; the level that teaches them may differ from the ID prefix
        // (Storage is taught on L2, Reveal on L3 per the Level Design Master). Never rename an ID.
        internal const int StorageLessonLevel = 2, RevealLessonLevel = 3;
        // Stored cargo count that offers the free Extra Slot lesson (6-bay Storage, so two bays remain free).
        internal const int ExtraSlotHintStorage = 4;

        private struct Trigger
        {
            internal string Id;
            internal Component Target;
            internal int Priority;
        }

        private readonly List<Trigger> queue = new List<Trigger>();
        private readonly HashSet<string> seen = new HashSet<string>();
        [SerializeField] private RectTransform card;
        [SerializeField] private Image dim, hand;
        [SerializeField] private TMP_Text title, body;
        [SerializeField] private Button next, skip;
        [SerializeField, Tooltip("Reposition the later-level hint around the live board. Disable to keep the hint's authored RectTransform.")]
        private bool adaptLaterHintToBoard = true;
        [SerializeField] private TutorialView.Panel introPanel, rocketMatchPanel, deliveryPanel, oxygenMatchPanel;
        [Header("Booster tutorial presentation")]
        [SerializeField, Range(.45f, .75f)] private float boosterDimOpacity = .58f;
        private readonly Dictionary<string, TutorialView> levelOneViews = new Dictionary<string, TutorialView>();
        private GameManager game;
        private TutorialView view, contextView;
        private Trigger active;
        private bool directSeen, shuffleOpportunity, refreshDrag;
        private BoosterKind? activeBooster;
        private bool boosterIntroduction;
        private float boosterExecutionEnds;
        private int lastAdvanceFrame = -1;
        internal string ActiveStep => active.Id;
        internal RectTransform ActiveCard => active.Id == null ? null : view?.Card;
        internal Item GuidedItem { get; private set; }
        internal SpawnPoint GuidedDestination { get; private set; }

        internal static TutorialCoordinator Attach(GameManager game, Canvas canvas)
        {
            var coordinator = canvas ? canvas.GetComponentInChildren<TutorialCoordinator>(true) : null;
            if (!coordinator || !coordinator.card || !coordinator.dim || !coordinator.hand ||
                !coordinator.title || !coordinator.body || !coordinator.next || !coordinator.skip) return null;

            coordinator.game = game;
            var pointer = new TutorialHandPointer(coordinator.hand);
            coordinator.contextView = coordinator.CreateView(canvas, pointer, new TutorialView.Panel
            {
                card = coordinator.card, title = coordinator.title, body = coordinator.body,
                next = coordinator.next, skip = coordinator.skip
            }, useSceneLayout: !coordinator.adaptLaterHintToBoard);
            coordinator.view = coordinator.contextView;
            coordinator.AddLevelOneView(Intro, coordinator.introPanel, canvas, pointer);
            coordinator.AddLevelOneView(Drag, coordinator.rocketMatchPanel, canvas, pointer);
            coordinator.AddLevelOneView(MatchDelivery, coordinator.deliveryPanel, canvas, pointer);
            coordinator.AddLevelOneView(NextOrder, coordinator.oxygenMatchPanel, canvas, pointer);
            game.TutorialSignalRaised += coordinator.Receive;
            return coordinator;
        }

        private void AddLevelOneView(string step, TutorialView.Panel panel, Canvas canvas, TutorialHandPointer pointer)
        {
            if (panel != null && panel.IsAssigned)
                levelOneViews.Add(step, CreateView(canvas, pointer, panel, useSceneLayout: true));
        }

        private TutorialView CreateView(Canvas canvas, TutorialHandPointer pointer, TutorialView.Panel panel, bool useSceneLayout)
        {
            panel.next.onClick.AddListener(Acknowledge);
            panel.skip.onClick.AddListener(Skip);
            return new TutorialView((RectTransform)transform, canvas, panel.card, dim, pointer,
                panel.title, panel.body, panel.next, panel.skip, useSceneLayout);
        }

        private void Skip() => Finish(TutorialProgress.Skipped);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left ||
                (!boosterIntroduction && view?.TapToAdvance != true)) return;
            eventData.Use();
            AdvanceFromScreenTap();
        }

        private void AdvanceFromScreenTap()
        {
            if (lastAdvanceFrame == Time.frameCount || active.Id == null || game.TutorialObstructed ||
                (!boosterIntroduction && view?.TapToAdvance != true)) return;
            lastAdvanceFrame = Time.frameCount;
            Acknowledge();
        }

        private static bool ScreenTapReleased()
        {
#if ENABLE_INPUT_SYSTEM
            var touch = UnityEngine.InputSystem.Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasReleasedThisFrame) return true;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            return mouse != null && mouse.leftButton.wasReleasedThisFrame;
#else
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).phase == TouchPhase.Ended) return true;
            return Input.GetMouseButtonUp(0);
#endif
        }

        internal void ResetRun()
        {
            Hide();
            queue.Clear();
            seen.Clear();
            directSeen = shuffleOpportunity = refreshDrag = false;
            activeBooster = null;
            boosterIntroduction = false;
        }

        private void Receive(TutorialSignal signal, Component target, int value)
        {
            int level = game.TutorialLevel;
            switch (signal)
            {
                case TutorialSignal.Started:
                    ResetRun();
                    if (level == 1)
                    {
                        Queue(Intro, 100);
                        Queue(Drag, 90);
                    }
                    shuffleOpportunity = level >= OnboardingMilestones.ShuffleLevel;
                    break;
                case TutorialSignal.MoveCommitted:
                    if (level == 1 && (active.Id == Drag || active.Id == NextOrder))
                    { refreshDrag = true; view.SetTargets(null, null); }
                    if (level == OnboardingMilestones.UndoLevel) Queue(Undo, 50);
                    if (level >= OnboardingMilestones.ShuffleLevel) shuffleOpportunity = true;
                    break;
                case TutorialSignal.DirectDelivery:
                    if (level != 1) break;
                    if (active.Id == NextOrder)
                    {
                        Finish(TutorialProgress.Completed);
                        break;
                    }
                    if (directSeen) break;
                    directSeen = true;
                    if (active.Id == Drag)
                    {
                        Finish(TutorialProgress.Completed);
                        Queue(MatchDelivery, 85);
                    }
                    else if (!seen.Contains(Drag)) SaveStep(Drag, TutorialProgress.Completed);
                    queue.RemoveAll(trigger => trigger.Id == Drag);
                    break;
                case TutorialSignal.LayerRevealed:
                    if (level == RevealLessonLevel) Queue(Reveal, 60, target);
                    break;
                case TutorialSignal.Stored:
                    if (level == StorageLessonLevel) Queue(Storage, 60);
                    if (level == 5 && value >= 4) Queue(Capacity, 70);
                    if (level >= OnboardingMilestones.ExtraSlotLevel && value >= ExtraSlotHintStorage) Queue(Extra, 55);
                    break;
                case TutorialSignal.ShuffleVerified:
                    Queue(Shuffle, 50);
                    break;
                case TutorialSignal.ShuffleUnavailable:
                    if (active.Id == Shuffle) { Hide(); seen.Remove(Shuffle); }
                    queue.RemoveAll(trigger => trigger.Id == Shuffle);
                    LearningEvents.Report("TutorialDeferred", level, Shuffle);
                    break;
                case TutorialSignal.TimerPressure:
                    if (level == 9 && game.HasTutorialFriction) Queue(Timer, 30);
                    break;
                case TutorialSignal.BoosterUsed:
                    string id = value == (int)BoosterKind.Undo ? Undo : value == (int)BoosterKind.ExtraSlot ? Extra : Shuffle;
                    if (active.Id == id) CompleteBoosterLesson((BoosterKind)value);
                    break;
                case TutorialSignal.Paused:
                    Suspend();
                    break;
                case TutorialSignal.Resumed:
                    shuffleOpportunity = level >= OnboardingMilestones.ShuffleLevel;
                    break;
                case TutorialSignal.Won:
                case TutorialSignal.Failed:
                case TutorialSignal.Restarted:
                    ResetRun();
                    break;
            }
        }

        private bool Resolved(string id) =>
            game.TutorialLevel != 1 &&
            (PlayerSession.TutorialStatus(id) & (TutorialProgress.Completed | TutorialProgress.Skipped)) != 0;

        private void Queue(string id, int priority, Component target = null)
        {
            var trigger = new Trigger { Id = id, Priority = priority, Target = target };
            if (active.Id == id || seen.Contains(id) || Resolved(id) ||
                queue.Any(pending => pending.Id == id)) return;
            queue.Add(trigger);
        }

        private void Update()
        {
            if (!game) return;
            int level = game.TutorialLevel;
            if (game.TutorialObstructed)
            {
                if (active.Id != null) Suspend();
                return;
            }
            // A transparent spotlight catcher can be culled by uGUI on a device.
            // Tap-to-advance lessons must still accept release anywhere on screen.
            if (ScreenTapReleased()) AdvanceFromScreenTap();
            if (active.Id != null)
            {
                if (boosterExecutionEnds > 0)
                {
                    if (Time.time >= boosterExecutionEnds) Hide();
                    return;
                }
                if (refreshDrag && game.TutorialCanPresent)
                {
                    refreshDrag = false;
                    if (!SetDragGuide()) DeferActive();
                }
                if (active.Id == Extra && game.StorageCount < ExtraSlotHintStorage) DeferActive();
                if (active.Id == Shuffle && !game.HasVerifiedShuffleLesson) DeferActive();
                return;
            }
            if (queue.Count == 0 && !shuffleOpportunity) return;
            if (!game.TutorialCanPresent) return;
            while (queue.Count != 0)
            {
                int index = 0;
                for (int i = 1; i < queue.Count; i++) if (queue[i].Priority > queue[index].Priority) index = i;
                var trigger = queue[index];
                queue.RemoveAt(index);
                if (Resolved(trigger.Id)) continue;
                if (Show(trigger)) return;
                LearningEvents.Report("TutorialDeferred", level, trigger.Id);
            }
            if (!shuffleOpportunity) return;
            shuffleOpportunity = false;
            if (!Resolved(Shuffle) && !seen.Contains(Shuffle) && HasHiddenOrderCargo())
            {
                if (!game.PrepareShuffleLesson())
                    LearningEvents.Report("TutorialDeferred", level, Shuffle);
            }
        }

        private void LateUpdate() => view?.Fit();

        private bool Show(Trigger trigger)
        {
            bool hasPanel = levelOneViews.TryGetValue(trigger.Id, out var stepView);
            view = hasPanel ? stepView : contextView;
            active = trigger;
            bool shown;
            switch (trigger.Id)
            {
                case Intro:
                    game.SetTutorialModal(true);
                    if (hasPanel) view.ShowAuthored(blocking: true, allowTapAdvance: true);
                    else view.Show("Match three for the Order", "The Order needs a Rocket. Drag the lone Rocket beside the matching pair.", true, null, true);
                    shown = true;
                    break;
                case Drag:
                    shown = !directSeen && SetDragGuide();
                    break;
                case MatchDelivery:
                    shown = hasPanel ? view.ShowAuthoredNamed("OrderPanel") : view.ShowNamed("OrderPanel", "Match 3!",
                        "Three Rockets made one delivery. Rocket Order complete! Next: match three Oxygen tanks.", showHand: true);
                    break;
                case NextOrder:
                    shown = SetDragGuide();
                    break;
                case Reveal:
                    shown = trigger.Target && view.ShowTarget("A new layer", "Clear all three front spots to reveal the next layer.", trigger.Target.transform);
                    break;
                case Storage:
                    shown = view.ShowSpotlightNamed("StorageLayoutPreview", "Cargo in Storage", "Matches for later Orders wait here.",
                        boosterDimOpacity);
                    break;
                case Undo:
                    shown = ShowBooster(BoosterKind.Undo, "Undo restores your last move. This trial is free.");
                    break;
                case Capacity:
                    shown = view.ShowNamed("StorageLayoutPreview", "Watch Storage", "Six filled slots are safe. One more stored match overflows.");
                    break;
                case Extra:
                    shown = game.ActiveStorageCapacity == GameManager.StorageCapacity && game.StorageCount >= ExtraSlotHintStorage &&
                        ShowBooster(BoosterKind.ExtraSlot, "Extra Slot adds one bay for this run. This trial is free.");
                    break;
                case Shuffle:
                    shown = game.HasVerifiedShuffleLesson && ShowBooster(BoosterKind.Shuffle,
                        "Shuffle rearranges the shelf while keeping Orders and Storage. This trial is free.");
                    break;
                default:
                    shown = view.ShowNamed("Clock", "Watch the timer", "Check the current Order first and avoid extra moves.");
                    break;
            }
            if (!shown) { Hide(); return false; }
            game.SetTutorialTimerHold(HoldsTimer(trigger.Id));
            seen.Add(trigger.Id);
            SaveStep(trigger.Id, TutorialProgress.Introduced);
            LearningEvents.Report("TutorialShown", game.TutorialLevel, trigger.Id);
            return true;
        }

        private bool ShowBooster(BoosterKind kind, string body)
        {
            if (!game.CanUseBoosterTutorial(kind)) return false;
            activeBooster = kind;
            boosterIntroduction = true;
            game.SetTutorialBoosterTarget(null);
            // The booster lesson is a modal tutorial even though the highlighted
            // button will become the only valid action in the guided phase.
            // Keep the GameManager lock in sync with the visual dimmer so the
            // timer and board input cannot advance behind the introduction.
            game.SetTutorialModal(true);
            bool shown = view.ShowBoosterIntroduction("B" + ((int)kind + 1), BoosterEconomy.Name(kind), body, boosterDimOpacity);
            if (!shown)
            {
                game.SetTutorialModal(false);
                activeBooster = null;
                boosterIntroduction = false;
            }
            return shown;
        }

        private bool SetDragGuide()
        {
            GuidedItem = null;
            GuidedDestination = null;
            var cells = game.TutorialCells();
            foreach (var cell in cells)
            {
                var points = cell.GetSpawnPoints();
                var items = cell.GetTopItems().Where(item => item).ToArray();
                if (items.Length != 2 || items[0].Type != items[1].Type || game.Remaining(items[0].Type) == 0) continue;
                var source = cells.Where(other => other != cell).SelectMany(other => other.GetTopItems())
                    .FirstOrDefault(item => item && item.Type == items[0].Type && item.currentCell.CanSelect(item));
                if (source)
                {
                    string itemName = ItemTypeCatalog.DisplayName(source.Type);
                    return Guide(source, points.First(point => point.IsEmpty()),
                        $"Drag this {itemName} beside the pair to match three.");
                }
            }
            foreach (var cell in cells)
            {
                var items = cell.GetTopItems();
                if (!items[0] || !items[1] || !items[2] || !cell.CanSelect(items[0]) || game.Remaining(items[0].Type) == 0 ||
                    !CargoRules.FormsMatch((int)items[0].Type, (int)items[1].Type, (int)items[2].Type)) continue;
                var target = cells.Where(other => other != cell).SelectMany(other => other.GetSpawnPoints())
                    .FirstOrDefault(point => point.IsEmpty());
                if (target) return Guide(items[0], target, "Drag one Rocket to the empty spot.");
            }
            return false;
        }

        private bool Guide(Item item, SpawnPoint target, string body)
        {
            bool shown = levelOneViews.ContainsKey(active.Id)
                ? view.ShowAuthoredTarget(item.transform, target.transform)
                : view.ShowTarget("Make a match", body, item.transform, target.transform,
                    canAcknowledge: false, showHand: true);
            if (!shown) return false;
            GuidedItem = item;
            GuidedDestination = target;
            return true;
        }

        private bool HasHiddenOrderCargo()
        {
            var cells = game.TutorialCells();
            var front = new int[ItemTypeCatalog.Count];
            foreach (var cell in cells)
                foreach (var item in cell.GetTopItems())
                    if (item) front[(int)item.Type]++;
            return cells.SelectMany(cell => cell.GetSpawnPoints()).SelectMany(point => point.GetAllItems())
                .Any(item => item && item.ShelfDepth > item.currentCell.ActiveLayerIndex &&
                    game.Remaining(item.Type) > 0 && front[(int)item.Type] < 3);
        }

        private void Acknowledge()
        {
            if (activeBooster.HasValue && boosterIntroduction)
            {
                boosterIntroduction = false;
                game.SetTutorialBoosterTarget(activeBooster.Value);
                string body = activeBooster.Value == BoosterKind.Undo ? "Chạm để thử! Khôi phục thao tác vừa thực hiện." :
                    activeBooster.Value == BoosterKind.ExtraSlot ? "Chạm để thử! Mở thêm một ô chứa hàng tạm thời." :
                    "Chạm để thử! Xáo trộn hàng hóa để tạo cơ hội ghép mới.";
                if (!view.ShowBoosterGuided("B" + ((int)activeBooster.Value + 1), BoosterEconomy.Name(activeBooster.Value), body, boosterDimOpacity))
                    DeferActive();
                return;
            }
            if (active.Id == Drag) return;
            Finish(TutorialProgress.Completed);
        }

        private void CompleteBoosterLesson(BoosterKind kind)
        {
            if (CosmicCargo.Motion.MotionRuntime.Reduced)
            {
                Finish(TutorialProgress.Completed);
                return;
            }
            SaveStep(active.Id, TutorialProgress.Completed);
            LearningEvents.Report("TutorialCompleted", game.TutorialLevel, active.Id);
            game.SetTutorialBoosterTarget(null);
            view.Hide();
            boosterExecutionEnds = Time.time + CosmicCargo.Motion.MotionRuntime.Settings.BoosterSeconds(kind);
        }

        internal void Finish(TutorialProgress flag)
        {
            string id = active.Id;
            if (id == null) return;
            SaveStep(id, flag);
            LearningEvents.Report(flag == TutorialProgress.Skipped ? "TutorialSkipped" : "TutorialCompleted",
                game.TutorialLevel, id);
            Hide();
            if (id == MatchDelivery) Queue(NextOrder, 80);
        }

        private void SaveStep(string id, TutorialProgress flag)
        {
            var result = PlayerSession.RecordTutorial(id, flag);
            if (result == PlayerResult.SaveFailed || result == PlayerResult.Unavailable)
                LearningEvents.Report("TutorialSaveDeferred", game.TutorialLevel, id);
        }

        private void Suspend()
        {
            var previous = active;
            if (previous.Id == null) return;
            Hide();
            seen.Remove(previous.Id);
            if (previous.Id != Shuffle) Queue(previous.Id, previous.Priority, previous.Target);
        }

        private void DeferActive()
        {
            string id = active.Id;
            Hide();
            seen.Remove(id);
            LearningEvents.Report("TutorialDeferred", game.TutorialLevel, id);
        }

        private void Hide()
        {
            active = default;
            GuidedItem = null;
            GuidedDestination = null;
            refreshDrag = false;
            activeBooster = null;
            boosterIntroduction = false;
            boosterExecutionEnds = 0f;
            if (game) game.SetTutorialBoosterTarget(null);
            if (game) game.SetTutorialModal(false);
            if (game) game.SetTutorialTimerHold(false);
            view?.Hide();
        }

        /// <summary>Bước không khóa input nhưng chờ người chơi: đứng đồng hồ. Intro và booster đã đứng qua tutorialModal;
        /// Capacity (L5) và Timer (L9) chỉ thông báo nên đồng hồ vẫn chạy.</summary>
        internal static bool HoldsTimer(string id) =>
            id == Drag || id == MatchDelivery || id == NextOrder || id == Storage || id == Reveal;

        private void OnDisable() => Hide();
        private void OnDestroy()
        {
            if (game) game.TutorialSignalRaised -= Receive;
        }
    }
}
