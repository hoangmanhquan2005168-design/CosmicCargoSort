using System;
using System.Collections.Generic;

[Serializable]
public class SpawnStackData
{
    public List<ItemType> items = new List<ItemType>();

    public int Count => items.Count;
    public bool IsEmpty => items.Count == 0;

    public ItemType GetTop()
    {
        return items.Count > 0 ? items[items.Count - 1] : ItemType.Cake;
    }
}