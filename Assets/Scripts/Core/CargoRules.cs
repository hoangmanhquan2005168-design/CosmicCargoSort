/// <summary>Deterministic predicates shared by live play and editor search.</summary>
public static class CargoRules
{
    public static bool FormsMatch(int left, int mid, int right) =>
        left >= 0 && left == mid && mid == right && left < ItemTypeCatalog.Count;

    public static CargoDestination CompletionDestination(bool required, int vacantSlot) =>
        required ? CargoDestination.Order : vacantSlot >= 0 ? CargoDestination.Storage : CargoDestination.Overflow;
}
