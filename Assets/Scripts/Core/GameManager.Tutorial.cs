using System;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using UnityEngine;

public partial class GameManager
{
    private bool tutorialModal, tutorialTimerHold, timerCueSent;
    private int committedTutorialMoves, invalidTutorialDrops;
    private TutorialCoordinator tutorial;
    internal event Action<TutorialSignal, Component, int> TutorialSignalRaised;

    internal int TutorialLevel
    {
        get
        {
#if UNITY_EDITOR
            if (fixtureTutorialLevel > 0) return fixtureTutorialLevel;
#endif
            return boardManager ? boardManager.ProgressionLevelId : 0;
        }
    }

#if UNITY_EDITOR
    private int fixtureTutorialLevel;
    internal void StartTutorialFixture(int levelId)
    {
        fixtureTutorialLevel = levelId;
        Signal(TutorialSignal.Started);
    }
#endif

    internal bool TutorialCanPresent => CanInteract && !activeDrag && !UiSceneTransition.Busy &&
        (!Motion || !Motion.HasPendingCargo) && boardManager && BoardSettled(boardManager.ActiveCells());
    internal bool TutorialObstructed => isGameOver || isPaused || restarting || UiSceneTransition.Busy;
    internal bool HasTutorialFriction => invalidTutorialDrops >= 2 || (committedTutorialMoves >= 3 && CompletedCount == 0);
    internal float RemainingTimeFraction => levelTime > 0 ? currentTime / levelTime : 0;
    internal void SetTutorialModal(bool value) { tutorialModal = value; }
    // Bước tutorial chờ người chơi nhưng vẫn cho thao tác: chỉ đứng đồng hồ, không khóa input như tutorialModal.
    internal void SetTutorialTimerHold(bool value) { tutorialTimerHold = value; }
    // Chỉ có hiệu lực khi còn một bước đang hiện, nên đồng hồ không thể kẹt đứng sau khi bước kết thúc.
    internal bool TutorialTimerHeld => tutorialTimerHold && tutorial && tutorial.ActiveStep != null;
    internal static float AdvanceTimer(float current, float deltaTime, bool held) =>
        held ? current : Mathf.Max(0, current - deltaTime);
    internal Cell[] TutorialCells() => boardManager.ActiveCells();

    internal void Signal(TutorialSignal signal, Component target = null, int value = 0)
    {
        if (TutorialLevel <= 0 || !PlayerSession.TutorialsEnabled) return;
        if (signal == TutorialSignal.MoveCommitted) committedTutorialMoves++;
        if (signal == TutorialSignal.InvalidDrop) invalidTutorialDrops++;
        TutorialSignalRaised?.Invoke(signal, target, value);
        string name = signal switch
        {
            TutorialSignal.Started => "LevelStarted",
            TutorialSignal.Won => "LevelCompleted",
            TutorialSignal.Failed => "LevelFailed",
            _ => signal.ToString()
        };
        LearningEvents.Report(name, TutorialLevel, value: value);
    }

    private void ResetTutorialState()
    {
        tutorialModal = tutorialTimerHold = timerCueSent = false;
        committedTutorialMoves = invalidTutorialDrops = 0;
#if UNITY_EDITOR
        fixtureTutorialLevel = 0;
#endif
    }

    private void CheckTimerLesson()
    {
        if (TutorialLevel != 9 || timerCueSent ||
            RemainingTimeFraction > 1f / 3f || !HasTutorialFriction) return;
        timerCueSent = true;
        Signal(TutorialSignal.TimerPressure);
    }
}
