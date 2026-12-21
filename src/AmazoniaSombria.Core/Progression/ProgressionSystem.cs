using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Progression;

public sealed class PlayerProgressionState
{
    public string? ClassId { get; private set; }
    public int Level { get; internal set; } = 1;
    public int Xp { get; internal set; }
    public int UnspentAttributePoints { get; internal set; }
    public int UnspentSkillPoints { get; internal set; }
    public double LastRespecPlayedSeconds { get; internal set; } = -1.0;

    private readonly HashSet<string> _unlockedNodeIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _claimedVillageGiftNpcs = new(StringComparer.Ordinal);

    public IReadOnlySet<string> UnlockedNodeIds => _unlockedNodeIds;
    public IReadOnlySet<string> ClaimedVillageGiftNpcs => _claimedVillageGiftNpcs;

    /// <summary>
    /// Assigns the permanent class (R-1). Fails if a class has already been chosen or the class is disabled.
    /// </summary>
    public bool TryAssignClass(string classId, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (!string.IsNullOrEmpty(ClassId))
            return false;

        if (!data.Classes.TryGetValue(classId, out var cls) || !cls.IsEnabled)
            return false;

        ClassId = classId;
        return true;
    }

    internal bool AddUnlockedNode(string nodeId) => _unlockedNodeIds.Add(nodeId);
    internal void ClearUnlockedNodes() => _unlockedNodeIds.Clear();
    internal bool MarkVillageGiftClaimed(string npcId) => _claimedVillageGiftNpcs.Add(npcId);

    public void RestoreClaimedGiftsFromSkills(IEnumerable<string> unlockedSkillIds, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(unlockedSkillIds);
        ArgumentNullException.ThrowIfNull(data);

        var unlocked = unlockedSkillIds as IReadOnlySet<string>
            ?? new HashSet<string>(unlockedSkillIds, StringComparer.Ordinal);
        foreach (var npc in data.Npcs.Values)
        {
            if ((!string.IsNullOrEmpty(npc.GiftSkillId) && unlocked.Contains(npc.GiftSkillId)) ||
                (!string.IsNullOrEmpty(npc.SameElementMasterySkillId) && unlocked.Contains(npc.SameElementMasterySkillId)))
            {
                _claimedVillageGiftNpcs.Add(npc.Id);
            }
        }
    }

    public void RestoreFromSnapshot(
        string? classId,
        int level,
        int xp,
        int unspentAttrPts,
        int unspentSkillPts,
        double lastRespecPlayedSec,
        IEnumerable<string>? unlockedNodeIds = null)
    {
        ClassId = classId;
        Level = Math.Clamp(level, 1, LevelingService.MaxLevel);
        Xp = Math.Max(0, xp);
        UnspentAttributePoints = Math.Max(0, unspentAttrPts);
        UnspentSkillPoints = Math.Max(0, unspentSkillPts);
        LastRespecPlayedSeconds = lastRespecPlayedSec;
        _unlockedNodeIds.Clear();
        if (unlockedNodeIds is not null)
        {
            foreach (string n in unlockedNodeIds)
                _unlockedNodeIds.Add(n);
        }
    }
}

/// <summary>
/// Leveling (1..15, R-13) and manual attribute allocation.
/// </summary>
public static class LevelingService
{
    public const int MaxLevel = 15;

    public static int AddXp(
        PlayerProgressionState state,
        int rawXp,
        DifficultyPresetDefinition difficulty,
        GameDataSet data,
        IEventBus? events = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(difficulty);
        ArgumentNullException.ThrowIfNull(data);

        if (rawXp <= 0)
            return 0;

        int scaledXp = Math.Max(1, (int)MathF.Round(rawXp * difficulty.XpGainMult));
        state.Xp += scaledXp;

        int levelsGained = 0;
        while (state.Level < MaxLevel &&
               data.LevelProgression.TryGetValue(state.Level + 1, out var nextLevel) &&
               state.Xp >= nextLevel.RequiredTotalXp)
        {
            state.Level++;
            state.UnspentAttributePoints += nextLevel.AttributePointsGained;
            state.UnspentSkillPoints += nextLevel.SkillPointsGained;
            levelsGained++;
            events?.Publish(new LevelUp(state.Level, nextLevel.AttributePointsGained, nextLevel.SkillPointsGained));
        }

        return levelsGained;
    }

    /// <summary>
    /// Fraction of the current level already earned, in [0, 1]: (Xp − start of this level) / (start of the next − start
    /// of this level), both cumulative (<c>level_progression.required_total_xp</c>). 1 at the last level.
    /// </summary>
    public static float GetLevelProgress(PlayerProgressionState state, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);

        if (state.Level >= MaxLevel || !data.LevelProgression.TryGetValue(state.Level + 1, out var next))
            return 1f;

        int levelStart = data.LevelProgression.TryGetValue(state.Level, out var current) ? current.RequiredTotalXp : 0;
        int span = next.RequiredTotalXp - levelStart;
        if (span <= 0)
            return 1f;

        return Math.Clamp((state.Xp - levelStart) / (float)span, 0f, 1f);
    }

    public static bool TryAllocateAttribute(
        PlayerProgressionState state,
        AttributesComponent attributes,
        string attributeName,
        int points = 1)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(attributes);

        if (points <= 0 || state.UnspentAttributePoints < points)
            return false;

        if (string.Equals(attributeName, "strength", StringComparison.OrdinalIgnoreCase))
            attributes.BaseStrength += points;
        else if (string.Equals(attributeName, "dexterity", StringComparison.OrdinalIgnoreCase))
            attributes.BaseDexterity += points;
        else if (string.Equals(attributeName, "vitality", StringComparison.OrdinalIgnoreCase))
            attributes.BaseVitality += points;
        else if (string.Equals(attributeName, "spirit", StringComparison.OrdinalIgnoreCase))
            attributes.BaseSpirit += points;
        else
            return false;

        state.UnspentAttributePoints -= points;
        return true;
    }
}

/// <summary>
/// Enforces R-6: bifurcated skill tree unlocks with level gate, parent dependency, exclusive tier branch and the
/// node's point cost (<see cref="SkillTreeNodeDefinition.PointCost"/>, V61).
/// </summary>
public static class SkillTreeService
{
    /// <summary>Failure reason when the player has no skill point at all.</summary>
    public const string NoSkillPointsReason = "no_skill_points";

    /// <summary>Failure reason when the player has points, but fewer than the node costs (the Grau 14 apex).</summary>
    public const string InsufficientSkillPointsReason = "insufficient_skill_points";

    public static bool CanUnlockNode(
        PlayerProgressionState state,
        string nodeId,
        GameDataSet data,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);

        if (string.IsNullOrEmpty(state.ClassId))
        {
            failureReason = "class_not_selected";
            return false;
        }

        if (!data.SkillTreeNodes.TryGetValue(nodeId, out var node))
        {
            failureReason = "node_not_found";
            return false;
        }

        if (!string.Equals(node.ClassId, state.ClassId, StringComparison.Ordinal))
        {
            failureReason = "wrong_class";
            return false;
        }

        if (state.UnlockedNodeIds.Contains(nodeId))
        {
            failureReason = "already_unlocked";
            return false;
        }

        if (state.Level < node.RequiredLevel)
        {
            failureReason = "level_too_low";
            return false;
        }

        if (node.ParentNodeId is not null && !state.UnlockedNodeIds.Contains(node.ParentNodeId))
        {
            failureReason = "parent_not_unlocked";
            return false;
        }

        // R-6 exclusive branch per (ClassId, RequiredLevel). Checked before the points so the screen marks the other
        // branch of a chosen Grau as taken even while the player has no point left.
        foreach (string unlockedId in state.UnlockedNodeIds)
        {
            if (data.SkillTreeNodes.TryGetValue(unlockedId, out var sibling) &&
                string.Equals(sibling.ClassId, node.ClassId, StringComparison.Ordinal) &&
                sibling.RequiredLevel == node.RequiredLevel)
            {
                failureReason = "exclusive_tier_already_chosen";
                return false;
            }
        }

        if (state.UnspentSkillPoints < node.PointCost)
        {
            failureReason = state.UnspentSkillPoints <= 0 ? NoSkillPointsReason : InsufficientSkillPointsReason;
            return false;
        }

        failureReason = null;
        return true;
    }

    public static bool TryUnlockNode(
        PlayerProgressionState state,
        AbilitySetComponent abilities,
        string nodeId,
        GameDataSet data,
        IEventBus? events,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(abilities);

        if (!CanUnlockNode(state, nodeId, data, out failureReason))
            return false;

        var node = data.SkillTreeNodes[nodeId];
        state.UnspentSkillPoints -= node.PointCost;
        state.AddUnlockedNode(nodeId);
        abilities.Unlock(node.SkillId);
        events?.Publish(new SkillUnlocked(node.SkillId, "skill_tree"));
        return true;
    }

    /// <summary>
    /// Skill points the unlocked nodes cost: what the Rito da Muda refunds (V61). A saved node id that is no longer in
    /// the content counts as the schema default cost (1), so an old save is never short of the point it spent.
    /// </summary>
    public static int SumUnlockedPointCost(PlayerProgressionState state, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);

        int total = 0;
        foreach (string nodeId in state.UnlockedNodeIds)
            total += data.SkillTreeNodes.TryGetValue(nodeId, out var node) ? node.PointCost : 1;
        return total;
    }

    /// <summary>
    /// Grants the class's Lv1 root node when a path is chosen at the Totem, recording it in
    /// <see cref="PlayerProgressionState.UnlockedNodeIds"/> so child tiers (R-6) and Rito da Muda (R-7)
    /// refund its point consistently instead of stranding the player with zero skills.
    /// </summary>
    public static SkillTreeNodeDefinition? GrantStartingRootNode(
        PlayerProgressionState state,
        AbilitySetComponent abilities,
        GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(abilities);
        ArgumentNullException.ThrowIfNull(data);

        if (string.IsNullOrEmpty(state.ClassId))
            return null;

        var rootNode = data.SkillTreeNodes.Values.FirstOrDefault(n =>
            string.Equals(n.ClassId, state.ClassId, StringComparison.Ordinal) && n.RequiredLevel == 1);
        if (rootNode is null)
            return null;

        state.AddUnlockedNode(rootNode.Id);
        abilities.Unlock(rootNode.SkillId);
        if (abilities.Hotbar[0] is null)
            abilities.EquipToSlot(0, rootNode.SkillId);
        return rootNode;
    }
}

/// <summary>
/// Enforces R-7: Rito da Muda (respec) requires an eligible campfire and respects the 30-minute cooldown.
/// </summary>
public static class RespecService
{
    public static bool CanRespec(
        PlayerProgressionState state,
        CampfireDefinition campfire,
        double playedSeconds,
        GameDataSet data,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(campfire);
        ArgumentNullException.ThrowIfNull(data);

        if (!campfire.AllowsRespec)
        {
            failureReason = "campfire_disallows_respec";
            return false;
        }

        if (GetRemainingCooldownSeconds(state, playedSeconds, data) > 0.0)
        {
            failureReason = "respec_on_cooldown";
            return false;
        }

        failureReason = null;
        return true;
    }

    /// <summary>Seconds of played time left before the next Rito da Muda (0 when allowed or never performed).</summary>
    public static double GetRemainingCooldownSeconds(PlayerProgressionState state, double playedSeconds, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);
        if (state.LastRespecPlayedSeconds < 0.0)
            return 0.0;

        double cooldown = data.GetConstant(BalanceKeys.RespecCooldownSeconds);
        return Math.Max(0.0, cooldown - (playedSeconds - state.LastRespecPlayedSeconds));
    }

    public static bool TryPerformRespec(
        PlayerProgressionState state,
        AttributesComponent attributes,
        AbilitySetComponent abilities,
        ClassDefinition classDef,
        CampfireDefinition campfire,
        double playedSeconds,
        GameDataSet data,
        out string? failureReason,
        IReadOnlyCollection<string>? preservedExternalSkills = null,
        IEventBus? events = null,
        ActorId? actorId = null,
        Vector3? campfirePosition = null,
        Vector3? playerPosition = null)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(abilities);
        ArgumentNullException.ThrowIfNull(classDef);

        if (!CanRespec(state, campfire, playedSeconds, data, out failureReason))
            return false;

        int refundedAttributes =
            Math.Max(0, attributes.BaseStrength - classDef.BaseStrength) +
            Math.Max(0, attributes.BaseDexterity - classDef.BaseDexterity) +
            Math.Max(0, attributes.BaseVitality - classDef.BaseVitality) +
            Math.Max(0, attributes.BaseSpirit - classDef.BaseSpirit);

        attributes.BaseStrength = classDef.BaseStrength;
        attributes.BaseDexterity = classDef.BaseDexterity;
        attributes.BaseVitality = classDef.BaseVitality;
        attributes.BaseSpirit = classDef.BaseSpirit;
        state.UnspentAttributePoints += refundedAttributes;

        // V61: the sum of the node costs (the Grau 14 apex costs 2), not the node count.
        int refundedSkills = SkillTreeService.SumUnlockedPointCost(state, data);
        state.ClearUnlockedNodes();
        state.UnspentSkillPoints += refundedSkills;

        // Preserve non-tree skills (village gifts, mission rewards, etc.)
        var toPreserve = new HashSet<string>(StringComparer.Ordinal);
        if (preservedExternalSkills is not null)
        {
            foreach (string skillId in preservedExternalSkills)
                toPreserve.Add(skillId);
        }
        else
        {
            foreach (string skillId in abilities.UnlockedSkills)
            {
                if (data.Skills.TryGetValue(skillId, out var skillDef) &&
                    !string.Equals(skillDef.GrantSource, "skill_tree", StringComparison.OrdinalIgnoreCase))
                {
                    toPreserve.Add(skillId);
                }
            }
        }

        // Remember hotbar assignments for preserved external skills (e.g., village gifts) before clearing.
        var preservedHotbar = new string?[AbilitySetComponent.HotbarSize];
        for (int slot = 0; slot < AbilitySetComponent.HotbarSize; slot++)
        {
            string? equipped = abilities.Hotbar[slot];
            if (!string.IsNullOrEmpty(equipped) && toPreserve.Contains(equipped))
                preservedHotbar[slot] = equipped;
        }

        abilities.ClearUnlocked();
        foreach (string skillId in toPreserve)
            abilities.Unlock(skillId);
        for (int slot = 0; slot < AbilitySetComponent.HotbarSize; slot++)
        {
            if (preservedHotbar[slot] is { } kept)
                abilities.EquipToSlot(slot, kept);
        }

        state.LastRespecPlayedSeconds = playedSeconds;
        var resolvedCampfirePos = campfirePosition ?? new Vector3(
            campfire.WorldX ?? 0f,
            campfire.WorldY ?? 0f,
            campfire.WorldZ ?? 0f);
        var resolvedPlayerPos = playerPosition ?? resolvedCampfirePos;
        events?.Publish(new RespecPerformed(
            actorId ?? ActorId.Invalid,
            campfire.Id,
            resolvedCampfirePos,
            resolvedPlayerPos,
            classDef.ElementId,
            refundedAttributes,
            refundedSkills));
        return true;
    }
}

/// <summary>
/// Enforces R-8: Village Gift grants the elder's gift skill for different elements,
/// or SameElementMasterySkillId + 1 bonus skill point when the player's class shares the elder's element.
/// </summary>
public static class VillageGiftService
{
    public static bool TryGrantGift(
        PlayerProgressionState state,
        AbilitySetComponent abilities,
        ClassDefinition playerClass,
        NpcDefinition elderNpc,
        IEventBus? events,
        out string? grantedSkillId,
        out bool grantedMasteryBonusPoint)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(abilities);
        ArgumentNullException.ThrowIfNull(playerClass);
        ArgumentNullException.ThrowIfNull(elderNpc);

        grantedSkillId = null;
        grantedMasteryBonusPoint = false;

        if (state.ClaimedVillageGiftNpcs.Contains(elderNpc.Id))
            return false;

        bool sameElement = !string.IsNullOrEmpty(elderNpc.ElementId) &&
            string.Equals(playerClass.ElementId, elderNpc.ElementId, StringComparison.Ordinal);

        if (sameElement)
        {
            if (string.IsNullOrEmpty(elderNpc.SameElementMasterySkillId))
                return false;

            grantedSkillId = elderNpc.SameElementMasterySkillId;
            grantedMasteryBonusPoint = true;
            state.UnspentSkillPoints += 1;
            abilities.Unlock(grantedSkillId);
            state.MarkVillageGiftClaimed(elderNpc.Id);
            events?.Publish(new SkillUnlocked(grantedSkillId, "village_mastery"));
            return true;
        }

        if (string.IsNullOrEmpty(elderNpc.GiftSkillId))
            return false;

        grantedSkillId = elderNpc.GiftSkillId;
        abilities.Unlock(grantedSkillId);
        state.MarkVillageGiftClaimed(elderNpc.Id);
        events?.Publish(new SkillUnlocked(grantedSkillId, "village_gift"));
        return true;
    }
}
