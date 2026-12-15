using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class OrderComboTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private GameObject owner;
    private GameManager game;
    private void Set(string name, object value) => typeof(GameManager).GetField(name, Any).SetValue(game, value);
    private void Call(string name, params object[] args) => typeof(GameManager).GetMethod(name, Any).Invoke(game, args);
    private float ComboWindow => (float)typeof(GameManager).GetField("orderComboSeconds", Any).GetValue(game);

    [SetUp] public void SetUp()
    {
        owner = new GameObject("OrderComboTest");
        game = owner.AddComponent<GameManager>();
        Set("currentTime", 100f);
    }
    [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(owner);

    private void Orders(params CargoOrder[] orders)
    {
        var sequence = (List<CargoOrder>)typeof(GameManager).GetField("sequence", Any).GetValue(game);
        sequence.AddRange(orders);
        Call("LoadOrder");
    }
    private static CargoOrder Order(ItemType type, int amount = 1)
    {
        var order = new CargoOrder();
        order.requirements.Add(new CargoRequirement(type, amount));
        return order;
    }

    [Test] public void FullOrderCountsOnceAndPartialCargoDoesNotCount()
    {
        Orders(Order((ItemType)0, 2), Order((ItemType)1));
        var demand = (CargoRequirement[])typeof(GameManager).GetField("remaining", Any).GetValue(game);
        demand[0].quantity = 1;
        Call("AdvanceOrdersAndConsume");
        Assert.AreEqual(0f, game.OrderComboFraction);
        demand[0].quantity = 0;
        Call("AdvanceOrdersAndConsume");
        Assert.AreEqual(1, game.OrderComboMultiplier);
        Assert.AreEqual(1f, game.OrderComboFraction);
        game.AdvanceOrderCombo(3f);
        Call("AdvanceOrdersAndConsume");
        // No refill: the window only drained by the 3 s above (window is editable, currently 12 s).
        Assert.AreEqual(ComboWindow - 3f, game.OrderComboRemaining, .001f, "same Order must not refill twice");
    }

    [Test] public void StorageCanCompleteTheNextOrderAndExtendTheSameChain()
    {
        Orders(Order((ItemType)0), Order((ItemType)1), Order((ItemType)2));
        var storage = (StoredCargo[])typeof(GameManager).GetField("storage", Any).GetValue(game);
        storage[0] = new StoredCargo { type = (ItemType)1 };
        ((CargoRequirement[])typeof(GameManager).GetField("remaining", Any).GetValue(game))[0].quantity = 0;
        Call("AdvanceOrdersAndConsume");
        Assert.AreEqual(2, game.ActiveOrderIndex);
        Assert.AreEqual(2, game.OrderComboMultiplier);
        Assert.AreEqual(1f, game.OrderComboFraction);
        Assert.IsNull(game.GetStored(0));
    }

    [Test] public void SessionWithTwoRequirementsCountsOnlyAfterBothAreComplete()
    {
        var order = Order((ItemType)0, 2);
        order.requirements.Add(new CargoRequirement((ItemType)1, 2));
        Orders(order);
        var demand = (CargoRequirement[])typeof(GameManager).GetField("remaining", Any).GetValue(game);

        demand[0].quantity = 1;
        Call("AdvanceOrdersAndConsume");
        demand[1].quantity = 1;
        Call("AdvanceOrdersAndConsume");
        demand[0].quantity = 0;
        Call("AdvanceOrdersAndConsume");
        Assert.AreEqual(0, game.OrderComboMultiplier);

        demand[1].quantity = 0;
        Call("AdvanceOrdersAndConsume");
        Assert.AreEqual(1, game.OrderComboMultiplier);
    }

    [Test] public void CompletionBeforeExpiryRefillsAndExactExpiryStartsAtOne()
    {
        Call("CompleteOrderCombo");
        game.AdvanceOrderCombo(ComboWindow - .1f);
        Call("CompleteOrderCombo");
        Assert.AreEqual(2, game.OrderComboMultiplier);
        Assert.AreEqual(ComboWindow, game.OrderComboRemaining);
        game.AdvanceOrderCombo(ComboWindow);
        Assert.AreEqual(0f, game.OrderComboFraction);
        Call("CompleteOrderCombo");
        Assert.AreEqual(1, game.OrderComboMultiplier);
        Assert.AreEqual(1f, game.OrderComboFraction);
    }

    [TestCase("isPaused")]
    [TestCase("isGameOver")]
    [TestCase("tutorialModal")]
    [TestCase("reviveHold")]
    public void CountdownRespectsTheRunLock(string flag)
    {
        Call("CompleteOrderCombo");
        Set(flag, true);
        game.AdvanceOrderCombo(20f);
        Assert.AreEqual(ComboWindow, game.OrderComboRemaining);
        Set(flag, false);
        game.AdvanceOrderCombo(1f);
        Assert.AreEqual(ComboWindow - 1f, game.OrderComboRemaining);
    }

    [TestCase("RestoreLastMove", "latestMove")]
    [TestCase("RestoreOverflowStorage", "offeredOverflowRecovery")]
    public void RollbackRestoresTheChainWithoutRefundingTime(string method, string field)
    {
        var recordType = typeof(GameManager).GetNestedType("MoveRecord", BindingFlags.NonPublic);
        object record = Activator.CreateInstance(recordType, true);
        foreach (string array in new[] { "Items", "Layers" })
            recordType.GetField(array, Any).SetValue(record, Array.CreateInstance(recordType.GetField(array, Any).FieldType.GetElementType(), 0));
        recordType.GetField("Demand", Any).SetValue(record, new CargoRequirement[0]);
        recordType.GetField("Storage", Any).SetValue(record, new StoredCargo[7]);
        recordType.GetField("ComboMultiplier", Any).SetValue(record, 3);
        recordType.GetField("ComboRemaining", Any).SetValue(record, 6f);
        recordType.GetField("ComboClock", Any).SetValue(record, 100f);
        Set("orderComboElapsed", 104f);
        Set("currentTime", 160f); // timeout revive can add 60s; it must not extend the captured combo
        Set(field, record);
        Call(method);
        Assert.AreEqual(3, game.OrderComboMultiplier);
        Assert.AreEqual(2f, game.OrderComboRemaining);
        game.AdvanceOrderCombo(2f);
        Assert.AreEqual(0, game.OrderComboMultiplier);
    }

    [Test] public void NewRunResetClearsComboAndConfiguredWindowControlsDrain()
    {
        Set("orderComboSeconds", 5f);
        Call("CompleteOrderCombo"); Call("CompleteOrderCombo");
        game.AdvanceOrderCombo(1f);
        Assert.AreEqual(.8f, game.OrderComboFraction, .001f);
        Call("ResetOrderCombo");
        Assert.AreEqual(0, game.OrderComboMultiplier);
        Assert.AreEqual(0f, game.OrderComboFraction);
    }
}
