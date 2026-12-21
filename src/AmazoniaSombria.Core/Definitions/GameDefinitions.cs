using System.Collections.Frozen;

namespace AmazoniaSombria.Core.Definitions;

public sealed record ElementDefinition(
    string Id,
    string DisplayName,
    string Description,
    string ColorHex,
    string? EmblemAssetId);

public sealed record ItemDefinition(
    string Id,
    string DisplayName,
    string Description,
    string ItemType,
    string? EquipmentSlot,
    string Rarity,
    int MaxStack,
    int BuyPriceAmber,
    int SellPriceAmber,
    int MaxDurability,
    float HealHealthAmount,
    float HealSapAmount,
    float HealDurationSeconds,
    int BonusStrength,
    int BonusDexterity,
    int BonusVitality,
    int BonusSpirit,
    float BonusAttackPower,
    float BonusDefense,
    string EffectJson,
    string? IconAssetId,
    string? WorldSpriteAssetId = null,
    string? RequiredClassId = null,
    string? CombatRange = null,
    int? Tier = null);

public sealed record ClassDefinition(
    string Id,
    string ElementId,
    string Role,
    string DisplayName,
    string FantasySummary,
    int BaseHealth,
    int BaseSap,
    int BaseStrength,
    int BaseDexterity,
    int BaseVitality,
    int BaseSpirit,
    string? StartingWeaponId,
    string PaletteVariant,
    float PowerWeightStrength,
    float PowerWeightDexterity,
    float PowerWeightVitality,
    float PowerWeightSpirit,
    bool IsEnabled);

public sealed record SkillDefinition(
    string Id,
    string ElementId,
    string DisplayName,
    string Description,
    string SkillKind,
    string GrantSource,
    float SapCost,
    float CooldownSeconds,
    float BaseDamage,
    float RangeMeters,
    float AreaRadiusMeters,
    float DurationSeconds,
    string EffectJson,
    string? IconAssetId,
    string? SfxCue,
    string? VfxAssetId);

/// <param name="PointCost">Skill points spent to unlock the node (<c>skill_tree_nodes.point_cost</c>, 1..2; the Grau 14
/// apex costs 2, V61). The Rito da Muda refunds the sum of the costs of the unlocked nodes.</param>
public sealed record SkillTreeNodeDefinition(
    string Id,
    string ClassId,
    int RequiredLevel,
    string BranchSide,
    string SkillId,
    string? ParentNodeId,
    int PointCost = 1);

public sealed record ZoneDefinition(
    string Id,
    string DisplayName,
    string Description,
    string? ElementId,
    int UnlockOrder,
    int EnemyTier,
    float NightDangerMult,
    bool IsBossArena,
    bool IsUnlockedInitially,
    string? CombatMusicCue = null);

public sealed record CampfireDefinition(
    string Id,
    string ZoneId,
    string DisplayName,
    float? WorldX,
    float? WorldY,
    float? WorldZ,
    bool AllowsRespec);

public sealed record NpcDefinition(
    string Id,
    string DisplayName,
    string Title,
    string Role,
    string? ZoneId,
    string? ElementId,
    string? GiftSkillId,
    string? SameElementMasterySkillId,
    string? PortraitAssetId,
    string? SpriteAssetId,
    string? VoiceCue);

public sealed record MissionObjectiveDefinition(
    string Id,
    string MissionId,
    int StepOrder,
    string ObjectiveType,
    string DisplayText,
    string? TargetId,
    int RequiredCount,
    float? MarkerWorldX = null,
    float? MarkerWorldZ = null,
    string? WorldBehaviorJson = null);

public sealed record MissionDefinition(
    string Id,
    int SequenceOrder,
    bool IsMainStory,
    string DisplayName,
    string Summary,
    string ZoneId,
    string GiverNpcId,
    int RecommendedLevel,
    string? ForcedTimeOfDay,
    int TargetDurationMinutes,
    int RewardXp,
    int RewardAmber,
    string? RewardItemId,
    string? RewardSkillId,
    string? UnlocksZoneId,
    string? PrerequisiteMissionId,
    IReadOnlyList<MissionObjectiveDefinition> Objectives);

public sealed record DialogueLineDefinition(
    int LineOrder,
    string? SpeakerNpcId,
    string PortraitMood,
    string Text,
    string? VoiceCueOverride);

public sealed record DialogueDefinition(
    string Id,
    string? MissionId,
    string TriggerType,
    string? JournalEntryText,
    IReadOnlyList<DialogueLineDefinition> Lines)
{
    /// <summary>
    /// <c>dialogues.trigger_type</c> of a scene played once by a boss encounter: the intro (<c>intro_dialogue_id</c>) or
    /// the defeat (<c>defeat_dialogue_id</c>) named in the boss's <c>behavior_json</c> (§8.13, §8.18).
    /// </summary>
    public const string BossPhaseTrigger = "boss_phase";

    /// <summary>True for a one-shot boss scene (<see cref="BossPhaseTrigger"/>).</summary>
    public bool IsBossPhase => string.Equals(TriggerType, BossPhaseTrigger, StringComparison.Ordinal);
}

public sealed record ShopInventoryEntry(
    string ShopId,
    string ItemId,
    int? PriceOverride,
    string? UnlockMissionId,
    int? StockLimit);

public sealed record ShopDefinition(
    string Id,
    string ZoneId,
    string NpcId,
    string DisplayName,
    IReadOnlyList<ShopInventoryEntry> Inventory);

public sealed record EnemyLootEntry(
    string EnemyId,
    string ItemId,
    float DropChance,
    int MinQuantity,
    int MaxQuantity);

public sealed record EnemyDefinition(
    string Id,
    string DisplayName,
    string Archetype,
    int DifficultyTier,
    bool IsBoss,
    bool IsNightOnly,
    float MaxHealth,
    float AttackDamage,
    float MoveSpeed,
    float DetectionRadius,
    int XpReward,
    int AmberMin,
    int AmberMax,
    string BehaviorJson,
    string? SpriteAssetId,
    IReadOnlyList<EnemyLootEntry>? LootTable = null,
    string? MusicCue = null);

public sealed record DifficultyPresetDefinition(
    string Id,
    string DisplayName,
    float EnemyHealthMult,
    float EnemyDamageMult,
    float XpGainMult,
    float AmberDropMult,
    float DeathDurabilityLoss);

public sealed record LevelProgressionDefinition(
    int Level,
    int RequiredTotalXp,
    int AttributePointsGained,
    int SkillPointsGained);

public sealed record BalanceConstantDefinition(
    string Id,
    float Value,
    string Unit,
    string Description);

public sealed class GameDataSet
{
    public FrozenDictionary<string, ElementDefinition> Elements { get; }
    public FrozenDictionary<string, ItemDefinition> Items { get; }
    public FrozenDictionary<string, ClassDefinition> Classes { get; }
    public FrozenDictionary<string, SkillDefinition> Skills { get; }
    public FrozenDictionary<string, SkillTreeNodeDefinition> SkillTreeNodes { get; }
    public FrozenDictionary<string, ZoneDefinition> Zones { get; }
    public FrozenDictionary<string, CampfireDefinition> Campfires { get; }
    public FrozenDictionary<string, NpcDefinition> Npcs { get; }
    public FrozenDictionary<string, MissionDefinition> Missions { get; }
    public FrozenDictionary<string, DialogueDefinition> Dialogues { get; }
    public FrozenDictionary<string, ShopDefinition> Shops { get; }
    public FrozenDictionary<string, EnemyDefinition> Enemies { get; }
    public FrozenDictionary<string, DifficultyPresetDefinition> DifficultyPresets { get; }
    public FrozenDictionary<int, LevelProgressionDefinition> LevelProgression { get; }
    public FrozenDictionary<string, BalanceConstantDefinition> BalanceConstants { get; }

    public GameDataSet(
        IEnumerable<ElementDefinition> elements,
        IEnumerable<ClassDefinition> classes,
        IEnumerable<ZoneDefinition> zones,
        IEnumerable<CampfireDefinition> campfires,
        IEnumerable<DifficultyPresetDefinition> difficultyPresets,
        IEnumerable<LevelProgressionDefinition> levelProgression,
        IEnumerable<BalanceConstantDefinition> balanceConstants,
        IEnumerable<ItemDefinition>? items = null,
        IEnumerable<SkillDefinition>? skills = null,
        IEnumerable<SkillTreeNodeDefinition>? skillTreeNodes = null,
        IEnumerable<NpcDefinition>? npcs = null,
        IEnumerable<MissionDefinition>? missions = null,
        IEnumerable<DialogueDefinition>? dialogues = null,
        IEnumerable<ShopDefinition>? shops = null,
        IEnumerable<EnemyDefinition>? enemies = null)
    {
        Elements = elements.ToFrozenDictionary(e => e.Id, StringComparer.Ordinal);
        Items = (items ?? []).ToFrozenDictionary(i => i.Id, StringComparer.Ordinal);
        Classes = classes.ToFrozenDictionary(c => c.Id, StringComparer.Ordinal);
        Skills = (skills ?? []).ToFrozenDictionary(s => s.Id, StringComparer.Ordinal);
        SkillTreeNodes = (skillTreeNodes ?? []).ToFrozenDictionary(n => n.Id, StringComparer.Ordinal);
        Zones = zones.ToFrozenDictionary(z => z.Id, StringComparer.Ordinal);
        Campfires = campfires.ToFrozenDictionary(c => c.Id, StringComparer.Ordinal);
        Npcs = (npcs ?? []).ToFrozenDictionary(n => n.Id, StringComparer.Ordinal);
        Missions = (missions ?? []).ToFrozenDictionary(m => m.Id, StringComparer.Ordinal);
        Dialogues = (dialogues ?? []).ToFrozenDictionary(d => d.Id, StringComparer.Ordinal);
        Shops = (shops ?? []).ToFrozenDictionary(s => s.Id, StringComparer.Ordinal);
        Enemies = (enemies ?? []).ToFrozenDictionary(e => e.Id, StringComparer.Ordinal);
        DifficultyPresets = difficultyPresets.ToFrozenDictionary(d => d.Id, StringComparer.Ordinal);
        LevelProgression = levelProgression.ToFrozenDictionary(l => l.Level);
        BalanceConstants = balanceConstants.ToFrozenDictionary(b => b.Id, StringComparer.Ordinal);
    }

    public float GetConstant(string id) =>
        BalanceConstants.TryGetValue(id, out var entry)
            ? entry.Value
            : throw new KeyNotFoundException($"Missing balance constant '{id}' in game_data.db.");
}
