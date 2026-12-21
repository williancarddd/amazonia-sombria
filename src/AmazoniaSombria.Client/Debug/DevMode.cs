using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Progression;

namespace AmazoniaSombria.Client.Debug;

/// <summary>
/// Optional developer sandbox (OFF by default so the game starts in final-version player mode).
/// Enabled from the Title Screen UI toggle or by setting <c>AMAZONIA_DEV_MODE=1</c>.
/// Set <c>AMAZONIA_DEBUG_LOCK_ZONES=1</c> to keep Root Seals locked even in Dev Mode, and
/// <c>AMAZONIA_DEV_CLASS=&lt;class_id&gt;</c> to pick the initial class on fresh sessions.
/// </summary>
public static class DevMode
{
    public const int StartingAmber = 5000;
    public const int BonusAttributePoints = 20;
    public const int BonusSkillPoints = 10;
    public const int RepairScrollTargetCount = 5;

    /// <summary>
    /// Initial state at boot: defaults to false (normal player progression) unless explicitly opted in
    /// via <c>AMAZONIA_DEV_MODE=1</c> or <c>AMAZONIA_DEV_MODE=true</c>.
    /// </summary>
    public static bool ResolveInitialEnabled()
    {
        string? raw = Environment.GetEnvironmentVariable("AMAZONIA_DEV_MODE");
        return string.Equals(raw, "1", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase);
    }

    public static bool ShouldOpenAllZones(bool devModeEnabled) =>
        devModeEnabled && !string.Equals(Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_LOCK_ZONES"), "1", StringComparison.Ordinal);

    /// <summary>
    /// Applies developer sandbox unlocks to a live gameplay session when <see cref="RpgSessionController.IsDevMode"/>
    /// is active. Existing saves only receive zone unlocking, free class-switching and missing equipment pieces;
    /// fresh sessions receive the full testing kit.
    /// </summary>
    public static void ApplyToSession(RpgSessionController rpg, bool isFreshSession)
    {
        ArgumentNullException.ThrowIfNull(rpg);

        if (ShouldOpenAllZones(rpg.IsDevMode))
            rpg.RootSeals.AllZonesOpenForDevelopment = true;

        if (!rpg.IsDevMode)
            return;

        if (!isFreshSession)
        {
            StockAllEquipment(rpg);
            return;
        }

        // Unlock every tool so exploration/stealth actions (e.g. UseTool / F) work immediately.
        foreach (var item in rpg.Data.Items.Values)
        {
            if (string.Equals(item.ItemType, "tool", StringComparison.OrdinalIgnoreCase))
                rpg.Tools.Add(item.Id);
        }

        // Top up consumables to full stacks and add repair scrolls for durability testing.
        foreach (var item in rpg.Data.Items.Values.OrderBy(i => i.Id, StringComparer.Ordinal))
        {
            if (string.Equals(item.ItemType, "consumable", StringComparison.OrdinalIgnoreCase))
            {
                int target = Math.Max(1, item.MaxStack);
                int missing = target - rpg.Bag.CountOf(item.Id);
                if (missing > 0)
                    rpg.Bag.TryAdd(item, missing);
            }
            else if (string.Equals(item.ItemType, "repair", StringComparison.OrdinalIgnoreCase))
            {
                int target = Math.Min(Math.Max(1, item.MaxStack), RepairScrollTargetCount);
                int missing = target - rpg.Bag.CountOf(item.Id);
                if (missing > 0)
                    rpg.Bag.TryAdd(item, missing);
            }
        }

        if (rpg.Wallet.Amber < StartingAmber)
            rpg.Wallet.SetBalance(StartingAmber);

        // Pre-select a default class so skills 1-4 and elemental VFX are playable on frame 1.
        // Selecting the class also stocks every equipment piece in the bag (ApplyClassKit).
        string? defaultClassId = ResolveInitialClassId(rpg.Data);
        if (!string.IsNullOrEmpty(defaultClassId))
            rpg.TrySelectClass(defaultClassId, suppressToastAndAudio: true);
        else
            StockAllEquipment(rpg);
    }

    /// <summary>
    /// Keeps one copy of every equipment item (weapons of every path, outfits, talismans) between the
    /// bag and the equipped slots, so paper-doll swaps can be tested without shops or loot. Only adds
    /// missing pieces; a piece that no longer fits in the bag is skipped.
    /// </summary>
    public static void StockAllEquipment(RpgSessionController rpg)
    {
        ArgumentNullException.ThrowIfNull(rpg);

        var equippedIds = new HashSet<string>(
            rpg.Equipment.EquippedItems.Select(kv => kv.Value.ItemId),
            StringComparer.Ordinal);

        var equipment = rpg.Data.Items.Values
            .Where(i => string.Equals(i.ItemType, "equipment", StringComparison.OrdinalIgnoreCase) &&
                        EquipmentSlotParser.TryParse(i.EquipmentSlot, out _))
            .OrderBy(i => EquipmentSlotParser.TryParse(i.EquipmentSlot, out var slot) ? (int)slot : int.MaxValue)
            .ThenBy(i => i.RequiredClassId ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(i => i.Id, StringComparer.Ordinal);

        foreach (var item in equipment)
        {
            if (equippedIds.Contains(item.Id) || rpg.Bag.CountOf(item.Id) > 0)
                continue;
            rpg.Bag.TryAdd(item, 1);
        }
    }

    /// <summary>
    /// Grants max level, bonus points, every skill-tree node for <paramref name="classId"/>,
    /// its same-element mastery, all village gifts, equips 4 active skills on the hotbar, and
    /// restocks every equipment piece in the bag.
    /// </summary>
    public static void ApplyClassKit(RpgSessionController rpg, string classId)
    {
        ArgumentNullException.ThrowIfNull(rpg);
        if (!rpg.Data.Classes.TryGetValue(classId, out var cls))
            return;

        var classNodes = rpg.Data.SkillTreeNodes.Values
            .Where(n => string.Equals(n.ClassId, classId, StringComparison.Ordinal))
            .OrderBy(n => n.RequiredLevel)
            .ThenBy(n => n.BranchSide, StringComparer.Ordinal)
            .ToArray();

        int maxLevelXp = rpg.Data.LevelProgression.TryGetValue(LevelingService.MaxLevel, out var maxDef)
            ? maxDef.RequiredTotalXp
            : 0;

        rpg.Progression.RestoreFromSnapshot(
            classId,
            LevelingService.MaxLevel,
            maxLevelXp,
            BonusAttributePoints,
            BonusSkillPoints,
            lastRespecPlayedSec: -1.0,
            unlockedNodeIds: classNodes.Select(n => n.Id));

        var abilities = rpg.PlayerActor.Abilities;
        if (abilities is not null)
        {
            abilities.ClearUnlocked();

            // 1. All skill tree nodes for the chosen class.
            foreach (var node in classNodes)
                abilities.Unlock(node.SkillId);

            // 2. Same-element village mastery + all cross-element village gifts so every skill can be tested.
            foreach (var skill in rpg.Data.Skills.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
            {
                bool isMasteryForClass =
                    string.Equals(skill.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(skill.ElementId, cls.ElementId, StringComparison.OrdinalIgnoreCase);
                bool isVillageGift =
                    string.Equals(skill.GrantSource, "village_gift", StringComparison.OrdinalIgnoreCase);

                if (isMasteryForClass || isVillageGift)
                    abilities.Unlock(skill.Id);
            }

            // 3. Auto-fill the keyboard hotbar slots with the class's active skills in tree order.
            int slot = 0;
            foreach (var node in classNodes)
            {
                if (slot >= AbilitySetComponent.HotbarSize)
                    break;
                if (rpg.Data.Skills.TryGetValue(node.SkillId, out var sk) &&
                    string.Equals(sk.SkillKind, "active", StringComparison.OrdinalIgnoreCase))
                {
                    abilities.EquipToSlot(slot++, node.SkillId);
                }
            }
        }

        // Switching path equips a fresh starting weapon over the previous one: drop the bag copy of the
        // new weapon (it would be a duplicate) and restore whatever piece the swap discarded.
        if (!string.IsNullOrEmpty(cls.StartingWeaponId) &&
            rpg.Equipment.Get(EquipmentSlot.Weapon) is { } weapon &&
            string.Equals(weapon.ItemId, cls.StartingWeaponId, StringComparison.Ordinal) &&
            rpg.Bag.CountOf(cls.StartingWeaponId) > 0)
        {
            rpg.Bag.TryRemove(cls.StartingWeaponId, 1);
        }
        StockAllEquipment(rpg);

        // Refill health and sap after applying the kit.
        rpg.PlayerActor.Health?.ResetFull();
        if (rpg.PlayerActor.Sap is not null)
            rpg.PlayerActor.Sap.Restore(rpg.PlayerActor.Sap.Max);
    }

    private static string? ResolveInitialClassId(GameDataSet data)
    {
        string? envClass = Environment.GetEnvironmentVariable("AMAZONIA_DEV_CLASS");
        if (!string.IsNullOrWhiteSpace(envClass) &&
            data.Classes.TryGetValue(envClass.Trim(), out var requested) &&
            requested.IsEnabled)
        {
            return requested.Id;
        }

        return data.Classes.Values
            .Where(c => c.IsEnabled)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Select(c => c.Id)
            .FirstOrDefault();
    }
}
