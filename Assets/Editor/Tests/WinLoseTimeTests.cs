using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// Đặc tả thắng/thua theo thời gian: hoàn thành khi còn giờ thì thắng, hết giờ thì thua,
// hồi sinh cộng giờ rồi chơi tiếp. Viết trước khi bỏ sao và phải giữ nguyên kết quả sau khi bỏ.
public sealed class WinLoseTimeTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private GameObject gameObject;
    private GameManager game;
    private CosmicCargo.Motion.SceneMotionDirector savedDirector;

    [SetUp]
    public void SetUp()
    {
        // Không để hiệu ứng của scene đang mở chạy theo lời gọi kết thúc ván trong test.
        savedDirector = CosmicCargo.Motion.MotionRuntime.Director;
        CosmicCargo.Motion.MotionRuntime.Director = null;
        gameObject = new GameObject("WinLoseTimeGame");
        game = gameObject.AddComponent<GameManager>();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(gameObject);
        CosmicCargo.Motion.MotionRuntime.Director = savedDirector;
        Time.timeScale = 1;
    }

    private void SetClock(float remaining, float total)
    {
        game.levelTime = total;
        typeof(GameManager).GetField("currentTime", Any).SetValue(game, remaining);
    }

    private float Remaining => (float)typeof(GameManager).GetField("currentTime", Any).GetValue(game);

    // Cùng đường đi với GameManager.WinGame sau khi kệ, Order và Storage đã xong.
    private void FinishAllOrders() => typeof(GameManager).GetMethod("EndRun", Any).Invoke(game, new object[] { true });

    [TestCase(30f, 60f)]
    [TestCase(60f, 60f)]
    [TestCase(.001f, 60f)]
    [TestCase(1f, 290f)]
    public void FinishingWithTimeLeftWins(float remaining, float total)
    {
        SetClock(remaining, total);
        FinishAllOrders();
        Assert.IsTrue(game.IsGameOver);
        Assert.IsTrue(game.HasWon, $"còn {remaining}s / {total}s phải thắng");
        Assert.AreEqual(remaining, game.VictoryRemainingTime, 1e-5f);
    }

    [TestCase(0f, 60f)]
    [TestCase(-.5f, 60f)]
    public void FinishingWithNoTimeLeftLoses(float remaining, float total)
    {
        SetClock(remaining, total);
        FinishAllOrders();
        Assert.IsTrue(game.IsGameOver);
        Assert.IsFalse(game.HasWon, "đúng lúc hết giờ là thua");
    }

    [Test]
    public void LevelWithoutTimerCannotBeWon()
    {
        SetClock(10f, 0f);
        FinishAllOrders();
        Assert.IsFalse(game.HasWon);
    }

    [Test]
    public void RunningOutOfTimeLoses()
    {
        SetClock(0f, 60f);
        game.LoseGame();
        Assert.IsTrue(game.IsGameOver);
        Assert.IsFalse(game.HasWon);
    }

    [Test]
    public void ReviveAddsTimeAndPlayContinues()
    {
        SetClock(0f, 60f);
        typeof(GameManager).GetField("reviveHold", Any).SetValue(game, true);
        game.ResumeFromRevive(15f);
        Assert.IsFalse(game.IsGameOver);
        Assert.AreEqual(15f, Remaining, 1e-5f);
        FinishAllOrders();
        Assert.IsTrue(game.HasWon, "thắng bằng thời gian được cộng sau hồi sinh");
    }

    [Test]
    public void DecliningReviveLoses()
    {
        SetClock(0f, 60f);
        typeof(GameManager).GetField("reviveHold", Any).SetValue(game, true);
        game.DeclineRevive();
        Assert.IsTrue(game.IsGameOver);
        Assert.IsFalse(game.HasWon);
    }
}
