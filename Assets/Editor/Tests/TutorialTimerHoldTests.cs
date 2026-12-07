using System;
using System.Reflection;
using CosmicCargo.Player;
using NUnit.Framework;
using UnityEngine;

// The level timer stands still while a tutorial step waits for the player, and never stays frozen afterwards.
public sealed class TutorialTimerHoldTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private GameObject gameObject, tutorialObject;
    private GameManager game;
    private TutorialCoordinator tutorial;

    [SetUp]
    public void SetUp()
    {
        gameObject = new GameObject("TimerHoldGame");
        game = gameObject.AddComponent<GameManager>();
        tutorialObject = new GameObject("TimerHoldTutorial");
        tutorial = tutorialObject.AddComponent<TutorialCoordinator>();
        typeof(TutorialCoordinator).GetField("game", Any).SetValue(tutorial, game);
        typeof(GameManager).GetField("tutorial", Any).SetValue(game, tutorial);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(tutorialObject);
        UnityEngine.Object.DestroyImmediate(gameObject);
    }

    // Puts a step on screen the way TutorialCoordinator.Show does after the view reports it is visible.
    private void ShowStep(string id)
    {
        var triggerType = typeof(TutorialCoordinator).GetNestedType("Trigger", BindingFlags.NonPublic);
        object trigger = Activator.CreateInstance(triggerType);
        triggerType.GetField("Id", Any).SetValue(trigger, id);
        typeof(TutorialCoordinator).GetField("active", Any).SetValue(tutorial, trigger);
        game.SetTutorialTimerHold(TutorialCoordinator.HoldsTimer(id));
    }

    private void Receive(TutorialSignal signal) =>
        typeof(TutorialCoordinator).GetMethod("Receive", Any).Invoke(tutorial, new object[] { signal, null, 0 });

    private static float Run(float time, float seconds, bool held)
    {
        for (int frame = 0; frame < Mathf.RoundToInt(seconds * 60); frame++) time = GameManager.AdvanceTimer(time, 1f / 60, held);
        return time;
    }

    [TestCase(TutorialCoordinator.Drag)]
    [TestCase(TutorialCoordinator.MatchDelivery)]
    [TestCase(TutorialCoordinator.NextOrder)]
    [TestCase(TutorialCoordinator.Storage)]
    [TestCase(TutorialCoordinator.Reveal)]
    public void WaitingStepFreezesTheTimerAndResumesFromTheSameValue(string step)
    {
        ShowStep(step);
        Assert.IsTrue(game.TutorialTimerHeld, step + " should hold the timer");
        float before = 47.25f;
        float during = Run(before, 15f, game.TutorialTimerHeld);
        Assert.AreEqual(before, during, 0f, "timer moved while " + step + " waited");
        typeof(TutorialCoordinator).GetMethod("Finish", Any).Invoke(tutorial, new object[] { TutorialProgress.Completed });
        Assert.IsFalse(game.TutorialTimerHeld, "timer still frozen after " + step + " completed");
        Assert.AreEqual(before - 1f, Run(during, 1f, game.TutorialTimerHeld), 1e-3f, "timer must resume from the held value");
    }

    [TestCase(TutorialCoordinator.Capacity)]
    [TestCase(TutorialCoordinator.Timer)]
    public void NoticeOnlyStepsLeaveTheTimerRunning(string step)
    {
        ShowStep(step);
        Assert.IsFalse(game.TutorialTimerHeld);
    }

    [TestCase(TutorialCoordinator.Intro)]
    [TestCase(TutorialCoordinator.Undo)]
    [TestCase(TutorialCoordinator.Extra)]
    [TestCase(TutorialCoordinator.Shuffle)]
    public void ModalStepsKeepTheirExistingLock(string step)
    {
        // These steps already stop the timer through tutorialModal (CanInteract is false); the new hold is not used.
        Assert.IsFalse(TutorialCoordinator.HoldsTimer(step));
    }

    [Test]
    public void SkippingTheStepReleasesTheTimer()
    {
        ShowStep(TutorialCoordinator.Storage);
        typeof(TutorialCoordinator).GetMethod("Finish", Any).Invoke(tutorial, new object[] { TutorialProgress.Skipped });
        Assert.IsFalse(game.TutorialTimerHeld);
    }

    [TestCase("Won")]
    [TestCase("Failed")]
    [TestCase("Restarted")]
    [TestCase("Paused")]
    public void WinFailRestartAndPauseReleaseTheTimer(string signal)
    {
        ShowStep(TutorialCoordinator.Reveal);
        Receive((TutorialSignal)Enum.Parse(typeof(TutorialSignal), signal));
        Assert.IsFalse(game.TutorialTimerHeld, signal + " left the timer frozen");
        Assert.IsFalse((bool)typeof(GameManager).GetField("tutorialTimerHold", Any).GetValue(game));
    }

    [Test]
    public void LevelChangeClearsTheHold()
    {
        ShowStep(TutorialCoordinator.Drag);
        typeof(GameManager).GetMethod("ResetTutorialState", Any).Invoke(game, null);
        Assert.IsFalse(game.TutorialTimerHeld);
    }

    [Test]
    public void LeavingTheSceneReleasesTheTimer()
    {
        ShowStep(TutorialCoordinator.NextOrder);
        typeof(TutorialCoordinator).GetMethod("OnDisable", Any).Invoke(tutorial, null);
        Assert.IsFalse(game.TutorialTimerHeld);
    }

    [Test]
    public void HoldWithoutAVisibleStepNeverFreezesTheTimer()
    {
        // Revive popup, focus loss or any path that ends the step without the coordinator: the hold is ignored.
        game.SetTutorialTimerHold(true);
        Assert.IsFalse(game.TutorialTimerHeld);
        typeof(GameManager).GetField("tutorial", Any).SetValue(game, null);
        game.SetTutorialTimerHold(true);
        Assert.IsFalse(game.TutorialTimerHeld);
    }

    [Test]
    public void StartingANewDragResumesTheTimer()
    {
        // The move that triggered a step settles after the card appears; only a new drag counts as acting again.
        ShowStep(TutorialCoordinator.Storage);
        var dragObject = new GameObject("TimerHoldDrag");
        try
        {
            var drag = dragObject.AddComponent<ItemDrag>();
            Assert.IsTrue(game.TryClaimDrag(drag));
            Assert.IsFalse(game.TutorialTimerHeld);
        }
        finally { UnityEngine.Object.DestroyImmediate(dragObject); }
    }

    [Test]
    public void TimerClampsAtZeroOnlyWhenRunning()
    {
        Assert.AreEqual(0f, GameManager.AdvanceTimer(.01f, .5f, false));
        Assert.AreEqual(.01f, GameManager.AdvanceTimer(.01f, .5f, true));
    }

    [Test]
    public void CountdownExcludesTutorialReadingTime()
    {
        // L1: 60 s. 15 s reading a card, then 30 s of play: 30 s remain. Without the hold only 15 s would remain.
        const float level = 60f;
        float held = Run(Run(level, 15f, true), 30f, false);
        float unheld = Run(Run(level, 15f, false), 30f, false);
        Assert.AreEqual(30f, held, 1e-3f);
        Assert.AreEqual(15f, unheld, 1e-3f);
    }

    [Test]
    public void ProductionLevelTimersAreUnchanged()
    {
        float[] expected = { 60, 80, 80, 100, 170, 85, 160, 175, 205, 290 };
        for (int i = 0; i < expected.Length; i++)
        {
            var data = Resources.Load<LevelData>($"Levels/Level_{i + 1:000}");
            Assert.IsNotNull(data, $"Level_{i + 1:000}");
            Assert.AreEqual(expected[i], data.timerSeconds, $"Level_{i + 1:000} timer");
        }
    }
}
