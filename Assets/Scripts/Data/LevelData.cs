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

    [Header("Order step validation")]
    [Tooltip("Minimum steps to finish each Order, in Order sequence. Empty keeps the legacy fixed layout.")]
    public List<int> orderStepTargets = new List<int>();
    [Min(0), Tooltip("Allowed deviation, in steps, around each target.")]
    public int orderStepTolerance;
    [Tooltip("Pick a verified layout and permute Cells and lanes on every run. Off uses shelfData as authored.")]
    public bool randomizePlacement = true;
    [Tooltip("Layouts verified by the Editor solver (LevelSolver codec, Cells separated by '/'). Regenerate instead of editing.")]
    public List<string> placementVariants = new List<string>();
    [HideInInspector] public string placementFingerprint;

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
