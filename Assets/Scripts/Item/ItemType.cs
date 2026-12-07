using UnityEngine;

public enum ItemType{
    Cake,
    Cookie,
    Cupcake,
    Donut,
    // Cosmic Cargo Sort item IDs. The first four values are legacy save-data IDs;
    // append only so existing LevelData and player data remain compatible.
    RobotHappy,
    RocketRed,
    Astronaut,
    AlienTank,
    EnergyBattery,
    OxygenCanister,
    CargoCase,
    CrystalCanister,
    Communicator,
    PortalCup,
    Scanner,
    NavigationDevice,
    CargoBackpack,
    SpaceBoot,
    Glove,
    Medkit,
    CircuitBattery,
    Satellite,
    Key,
    CargoCrate,
};

public static class ItemTypeCatalog
{
    public const int LegacyCount = 4;

    public static int Count => System.Enum.GetValues(typeof(ItemType)).Length;

    public static bool IsValid(ItemType type) => (int)type >= 0 && (int)type < Count;

    public static ItemType[] All => (ItemType[])System.Enum.GetValues(typeof(ItemType));

    public static char Encode(ItemType type)
    {
        int value = (int)type;
        if (value < 0 || value >= 36) throw new System.ArgumentOutOfRangeException(nameof(type), type, "ItemType must be representable by the level solver codec.");
        return value < 10 ? (char)('0' + value) : (char)('A' + value - 10);
    }

    public static int Decode(char value)
    {
        if (value >= '0' && value <= '9') return value - '0';
        if (value >= 'A' && value <= 'Z') return value - 'A' + 10;
        return -1;
    }

    public static string StableId(ItemType type) => type switch
    {
        ItemType.Cake => "legacy.cake",
        ItemType.Cookie => "legacy.cookie",
        ItemType.Cupcake => "legacy.cupcake",
        ItemType.Donut => "legacy.donut",
        ItemType.RobotHappy => "cosmic.robot_happy",
        ItemType.RocketRed => "cosmic.rocket_red",
        ItemType.Astronaut => "cosmic.astronaut",
        ItemType.AlienTank => "cosmic.alien_tank",
        ItemType.EnergyBattery => "cosmic.energy_battery",
        ItemType.OxygenCanister => "cosmic.oxygen_canister",
        ItemType.CargoCase => "cosmic.cargo_case",
        ItemType.CrystalCanister => "cosmic.crystal_canister",
        ItemType.Communicator => "cosmic.communicator",
        ItemType.PortalCup => "cosmic.portal_cup",
        ItemType.Scanner => "cosmic.scanner",
        ItemType.NavigationDevice => "cosmic.navigation_device",
        ItemType.CargoBackpack => "cosmic.cargo_backpack",
        ItemType.SpaceBoot => "cosmic.space_boot",
        ItemType.Glove => "cosmic.glove",
        ItemType.Medkit => "cosmic.medkit",
        ItemType.CircuitBattery => "cosmic.circuit_battery",
        ItemType.Satellite => "cosmic.satellite",
        ItemType.Key => "cosmic.key",
        ItemType.CargoCrate => "cosmic.cargo_crate",
        _ => "unknown"
    };

    // Display copy belongs to the same stable catalog boundary as the item IDs.
    // Tutorial text can therefore follow the actual item type instead of assuming
    // the legacy Cake ID represents the first Cosmic Cargo product.
    public static string DisplayName(ItemType type) => type switch
    {
        ItemType.RocketRed => "Rocket",
        ItemType.OxygenCanister => "Oxygen tank",
        ItemType.Cake => "Cake",
        ItemType.Cookie => "Cookie",
        ItemType.Cupcake => "Cupcake",
        ItemType.Donut => "Donut",
        _ => type.ToString()
    };
}
