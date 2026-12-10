using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using CosmicCargo.Player;

// Builds the shelf cells and items of the current level from its LevelData.
public class BoardManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform shelf;
    [SerializeField] private LevelData levelData;
    [SerializeField] private GameObject[] itemPrefabs;
    public LevelData CurrentLevel => levelData;
    internal Cell[] ActiveCells() => shelf.GetComponentsInChildren<Cell>();
    private LevelData startedLevel;
    private int startedLevelId;
    internal int ProgressionLevelId => levelData && levelData == startedLevel ? startedLevelId : 0;
    internal bool LevelEntryBlocked { get; private set; }

    public int GetTotalItemCount()
    {
        SpawnPoint[] allSpawns = shelf.GetComponentsInChildren<SpawnPoint>();
        int total = 0;
        foreach (SpawnPoint sp in allSpawns)
            total += sp.Count;
        return total;
    }

    public void SpawnLevel()
    {
        if (shelf && shelf.GetComponentsInChildren<SpawnPoint>(true).Any(point => point.Count > 0)) return;
        if (!ConfigureBoardFromData()) return;
        // A new seed per run: verified layouts keep their step counts under Cell/lane permutation.
        var placed = LevelPlacement.Pick(levelData, Random.Range(int.MinValue, int.MaxValue), out string problem);
        if (problem != null) Debug.LogWarning(problem, levelData);
        int activeCell = 0;
        foreach (var (cell, data) in LevelBoardLayout.AuthoredCells(shelf, levelData))
        {
            if (data.inactive) continue;
            var source = placed != null ? placed[activeCell++] : data;
            cell.BeginLayerInitialization();
            var points = cell.GetSpawnPoints();
            for (int lane = 0; lane < points.Length; lane++)
                SpawnItemsToStack(points[lane], source.GetStack(lane).items);
            cell.CompleteLayerInitialization();
        }
    }

    private void SpawnItemsToStack(SpawnPoint sp, List<ItemType> items)
    {
        foreach (var type in items)
        {
            GameObject prefab = GetPrefabByType(type);
            if (prefab == null) continue;
            GameObject itemObj = Instantiate(prefab, sp.transform.position, sp.transform.rotation, sp.transform);
            itemObj.transform.localPosition = Vector3.zero;
            itemObj.transform.localRotation = Quaternion.identity;
            Item itemScript = itemObj.GetComponent<Item>();
            if (itemScript != null) sp.PushItem(itemScript);
        }
    }

    private GameObject GetPrefabByType(ItemType type)
    {
        foreach (GameObject prefab in itemPrefabs)
        {
            Item item = prefab.GetComponent<Item>();
            if (item != null && item.Type == type)
                return prefab;
        }
        return null;
    }

    public bool ConfigureBoardFromData()
    {
        return LevelBoardLayout.Configure(shelf, levelData);
    }

    private void Start()
    {
        startedLevel = PlayerSession.StartingLevel(out startedLevelId);
#if UNITY_EDITOR
        // Preserve direct Inspector playtests while keeping previews outside progression.
        if (levelData && levelData != startedLevel && !PlayerSession.HasExplicitLevelSelection)
        {
            startedLevel = null;
            startedLevelId = 0;
        }
        else
#endif
            levelData = startedLevel;
        if (ProgressionLevelId > 0 && !PlayerSession.CanEnterLevel())
        {
            LevelEntryBlocked = true;
            CosmicCargo.Motion.UiSceneTransition.Navigate("Home");
            return;
        }
        if (levelData != null)
            SpawnLevel();
        else
            Debug.LogWarning("Chưa gán LevelData!");
    }
}
