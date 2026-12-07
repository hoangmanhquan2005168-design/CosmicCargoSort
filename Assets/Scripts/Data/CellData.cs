using System;

[Serializable]
public class CellData
{
    [UnityEngine.Tooltip("Leaves a gap at this column. Inactive cells must have empty stacks.")]
    public bool inactive;
    public SpawnStackData leftStack = new SpawnStackData();
    public SpawnStackData midStack = new SpawnStackData();
    public SpawnStackData rightStack = new SpawnStackData();

    public SpawnStackData GetStack(int lane) => lane == 0 ? leftStack : lane == 1 ? midStack : rightStack;
}
