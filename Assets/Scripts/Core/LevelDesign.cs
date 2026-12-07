#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

public class LevelDesigner : MonoBehaviour
{
    public LevelData levelData;
    public GameObject[] itemPrefabs;

    public GameObject GetPrefabByType(ItemType type)
    {
        foreach (GameObject prefab in itemPrefabs)
        {
            Item item = prefab.GetComponent<Item>();
            if (item != null && item.Type == type)
                return prefab;
        }
        return null;
    }

    public void LoadLevelFromData()
    {
        if (levelData == null)
        {
            Debug.LogWarning("Chưa gán LevelData!");
            return;
        }

        ClearScene();

        if (!LevelBoardLayout.Configure(transform, levelData)) return;

        foreach (var (cell, data) in LevelBoardLayout.AuthoredCells(transform, levelData))
        {
            if (data.inactive) continue;
            cell.BeginLayerInitialization();
            var points = cell.GetSpawnPoints();
            for (int lane = 0; lane < points.Length; lane++)
                SpawnItemsToStack(points[lane], data.GetStack(lane).items);
            cell.CompleteLayerInitialization();
        }
        Debug.Log($"Loaded level: {levelData.name}");
    }

    private void SpawnItemsToStack(SpawnPoint sp, List<ItemType> items)
    {
        foreach (var type in items)
        {
            GameObject prefab = GetPrefabByType(type);
            if (prefab == null) continue;
            GameObject itemObj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, sp.transform);
            itemObj.transform.localPosition = Vector3.zero;
            itemObj.transform.localRotation = Quaternion.identity;
            Item itemScript = itemObj.GetComponent<Item>();
            if (itemScript != null) sp.PushItem(itemScript);
        }
    }

    public void SaveCurrentSceneToData()
    {
        if (levelData == null)
        {
            Debug.LogWarning("Chưa gán LevelData!");
            return;
        }

        levelData.shelfData.rows.Clear();

        foreach (Transform row in transform)
        {
            var rowData = new RowData();
            foreach (var cell in row.GetComponentsInChildren<Cell>(true))
            {
                var data = new CellData { inactive = !cell.gameObject.activeSelf };
                for (int lane = 0; lane < 3; lane++)
                    foreach (var item in cell.GetSpawnPoints()[lane].GetAllItems())
                        data.GetStack(lane).items.Add(item.Type);
                rowData.cells.Add(data);
            }
            if (rowData.cells.Count > 0) levelData.shelfData.rows.Add(rowData);
        }

        EditorUtility.SetDirty(levelData);
        AssetDatabase.SaveAssets();
        Debug.Log($"Saved level: {levelData.name}");
    }

    public void ClearScene()
    {
        SpawnPoint[] allSpawns = GetComponentsInChildren<SpawnPoint>(true);
        foreach (SpawnPoint sp in allSpawns)
        {
            if (sp == null) continue;

            // Xóa tất cả con trực tiếp
            List<GameObject> children = new List<GameObject>();
            for (int i = 0; i < sp.transform.childCount; i++)
            {
                Transform child = sp.transform.GetChild(i);
                if (child != null) children.Add(child.gameObject);
            }

            foreach (GameObject child in children)
            {
                if (child != null)
                {
                    if (Selection.activeGameObject == child)
                        Selection.activeObject = null;
                    DestroyImmediate(child, true);
                }
            }

            sp.ClearStack();
        }

        System.GC.Collect();
        Resources.UnloadUnusedAssets();
        Debug.Log("Cleared scene - All items removed!");
    }
}
#endif
