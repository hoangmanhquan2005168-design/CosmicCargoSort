using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// Storage has one base size (6) shared by runtime, solver and level design limits.
// Extra Slot adds a 7th slot only at runtime.
public sealed class StorageCapacityTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test] public void BaseStorageIsSixEverywhere()
    {
        Assert.AreEqual(6, GameManager.StorageCapacity);
        Assert.AreEqual(6, ShelfLimits.BaseStorageCapacity);
        Assert.AreEqual(ShelfLimits.BaseStorageCapacity, GameManager.StorageCapacity);
    }

    [Test] public void NewRunHasSixActiveSlotsAndOneReservedExtraSlot()
    {
        var owner = new GameObject("StorageCapacityTest");
        try
        {
            var game = owner.AddComponent<GameManager>();
            Assert.AreEqual(6, game.ActiveStorageCapacity);
            var storage = (StoredCargo[])typeof(GameManager).GetField("storage", Private).GetValue(game);
            Assert.AreEqual(7, storage.Length, "six base slots plus the Extra Slot");
        }
        finally { Object.DestroyImmediate(owner); }
    }

    [Test] public void LevelDesignConfigDefaultsToSixStorageSlots()
    {
        var config = ScriptableObject.CreateInstance<LevelGenerationConfig>();
        try { Assert.AreEqual(6, config.baseStorageCapacity); }
        finally { Object.DestroyImmediate(config); }
    }
}
