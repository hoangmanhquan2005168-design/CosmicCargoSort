/// <summary>
/// Giới hạn kích thước shelf của thiết kế màn chơi dọc: nơi duy nhất giữ hai con số này.
/// Validator Editor (LevelAudit) báo lỗi khi vượt; loader runtime (LevelBoardLayout) chỉ cảnh báo.
/// </summary>
public static class ShelfLimits
{
    public const int MaxRows = 4;
    public const int MaxColumns = 3;
    public const int MaxActiveCells = MaxRows * MaxColumns;
    public const int LanesPerCell = 3;
    public const int MaxActiveLayerCapacity = MaxActiveCells * LanesPerCell;
    // Production envelope for the first ten levels. This is intentionally
    // separate from the architectural maximum so future level families can
    // opt into deeper stacks without changing the shelf contract.
    public const int FirstTenMaxDepth = 3;
    // Single source for the base Storage size (6). GameManager.StorageCapacity reads this value.
    public const int BaseStorageCapacity = 6;

    public static bool Exceeds(int rows, int columns) => rows > MaxRows || columns > MaxColumns;

    public static bool Exceeds(int rows, int columns, int activeCells) =>
        Exceeds(rows, columns) || activeCells < 1 || activeCells > MaxActiveCells;
}
