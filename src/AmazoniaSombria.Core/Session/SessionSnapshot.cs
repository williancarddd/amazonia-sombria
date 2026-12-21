namespace AmazoniaSombria.Core.Session;

public readonly record struct SaveSlotSummary(
    int SlotIndex,
    string ProfileName,
    string ClassId,
    int Level,
    string CurrentZoneId,
    int PlayedSeconds,
    string GameVersion);

public readonly record struct AttributeBlock(
    int Strength,
    int Dexterity,
    int Vitality,
    int Spirit);

public readonly record struct InventorySlotSnapshot(
    int BagSlot,
    string ItemId,
    int Quantity,
    int? CurrentDurability);

public readonly record struct EquipmentSlotSnapshot(
    string EquipmentSlot,
    string ItemId,
    int CurrentDurability);

/// <param name="HotbarSlot">
/// 1-based keyboard hotbar slot, 1..<see cref="Actors.AbilitySetComponent.HotbarSize"/> (V58); null when the skill is
/// unlocked but not on the hotbar.
/// </param>
public readonly record struct UnlockedSkillSnapshot(
    string SkillId,
    string SourceType,
    string? TreeNodeId,
    int? HotbarSlot);

public readonly record struct ShopPurchaseSnapshot(
    string ShopId,
    string ItemId,
    int PurchasedCount);

public readonly record struct MissionProgressSnapshot(
    string MissionId,
    string Status,
    bool Failed = false);

public readonly record struct ObjectiveProgressSnapshot(
    string ObjectiveId,
    int CurrentCount,
    bool IsCompleted);

/// <summary>
/// Immutable Memento representing a complete player profile snapshot for SQLite persistence (save schema v8).
/// </summary>
/// <param name="DiscoveredCampfires">Every Fogueira de Pedra the player has rested at, in no particular order.</param>
/// <param name="Tools">Ids of the tools the player owns.</param>
/// <param name="SeasonNormalizedYear">
/// Position in the flood-pulse year, in [0, 1) (<c>SeasonCycle.NormalizedYear</c>); null in profiles written before v6,
/// which resume in the season a new journey starts in.
/// </param>
/// <param name="LastAshRitePlayedSec">
/// Played seconds when the Rito das Cinzas was last used, so its cooldown survives a reload; null when never used.
/// </param>
public sealed record SessionSnapshot(
    int SlotIndex,
    string ProfileName,
    string ClassId,
    string DifficultyId,
    int Level,
    int CurrentXp,
    int UnspentAttributePts,
    int UnspentSkillPts,
    float CurrentHealth,
    float CurrentSap,
    int AmberBalance,
    string CurrentZoneId,
    string LastCampfireId,
    float WorldX,
    float WorldY,
    float WorldZ,
    float TimeOfDayHours,
    int PlayedSeconds,
    int LastRespecPlayedSec,
    int DeathCount,
    string GameVersion,
    AttributeBlock Attributes,
    IReadOnlyList<InventorySlotSnapshot> Inventory,
    IReadOnlyList<EquipmentSlotSnapshot> Equipment,
    IReadOnlyList<string> UnlockedZones,
    IReadOnlyList<string> DiscoveredCampfires,
    IReadOnlyList<UnlockedSkillSnapshot>? UnlockedSkills = null,
    IReadOnlyList<string>? Tools = null,
    IReadOnlyList<ShopPurchaseSnapshot>? ShopPurchases = null,
    IReadOnlyList<MissionProgressSnapshot>? Missions = null,
    IReadOnlyList<ObjectiveProgressSnapshot>? Objectives = null,
    IReadOnlyList<string>? DiscoveredClues = null,
    IReadOnlyList<string>? CollectedPickups = null,
    IReadOnlyList<string>? AlignedSealStones = null,
    IReadOnlyList<string>? PendingMissionRewards = null,
    float? SeasonNormalizedYear = null,
    int? LastAshRitePlayedSec = null);
