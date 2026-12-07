using System;
using System.Collections.Generic;
using UnityEngine;

public enum ItemRecognitionGroup { A_Easy, B_Medium, C_Hard }

[Serializable]
public sealed class ItemVisualDefinition
{
    public ItemType itemType;
    public string stableId;
    public string displayName;
    public Sprite sprite;
    public GameObject prefab;
    public ItemRecognitionGroup recognitionGroup = ItemRecognitionGroup.A_Easy;
    [TextArea] public string silhouette;
    public string primaryColor;
    public string secondaryColor;
    public bool runtimeRegistered;
    public bool gameplayReady;

    public float AspectRatio => sprite && sprite.rect.height > 0 ? sprite.rect.width / sprite.rect.height : 0f;
}

[CreateAssetMenu(fileName = "ItemVisualLibrary", menuName = "Game/Item Visual Library")]
public sealed class ItemVisualLibrary : ScriptableObject
{
    [Tooltip("Stable visual registry. Existing ItemType numeric IDs are preserved; append only.")]
    public List<ItemVisualDefinition> items = new List<ItemVisualDefinition>();

    public ItemVisualDefinition Find(ItemType type)
    {
        for (int i = 0; i < items.Count; i++)
            if (items[i] != null && items[i].itemType == type) return items[i];
        return null;
    }
}
