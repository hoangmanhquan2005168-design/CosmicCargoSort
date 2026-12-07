using UnityEngine;
using System.Collections.Generic;

public enum LevelStage { Unspecified, Introduction, Expansion, Pressure, Advanced, Mastery }
public enum LevelDifficulty { Unspecified, Guided, Easy, Standard, Hard, Mastery }

[CreateAssetMenu(fileName = "LevelData", menuName = "Game/Level Data")]
public class LevelData : ScriptableObject
{
    [Min(0), Tooltip("Zero retains the legacy asset-name identity.")]
    public int levelNumber;
    public LevelStage stage;
    [TextArea] public string purpose;
    public LevelDifficulty targetDifficulty;
    [Min(0), Tooltip("Zero uses the scene timer. Positive values override it for this level.")]
    public float timerSeconds;

    public ShelfData shelfData = new ShelfData();
    [Tooltip("Optional explicit sequence; empty derives completed-product demand from shelf counts, in product-ID order.")]
    public List<CargoOrder> orders = new List<CargoOrder>();

    public int GetTotalItemCount()
    {
        int total = 0;
        foreach (var row in shelfData.rows)
        {
            foreach (var cell in row.cells)
            {
                if (cell.inactive) continue;
                total += cell.leftStack.Count;
                total += cell.midStack.Count;
                total += cell.rightStack.Count;
            }
        }
        return total;
    }
}
