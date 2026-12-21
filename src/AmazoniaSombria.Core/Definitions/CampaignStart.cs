namespace AmazoniaSombria.Core.Definitions;

/// <summary>
/// What the content database says about where and how a journey begins (PI-12): the order of the difficulty presets,
/// the preset a journey defaults to and the zone and campfire it starts in. Code asks here instead of naming the ids.
/// </summary>
public static class CampaignStart
{
    /// <summary>Preset ids from the gentlest to the harshest (enemy health times enemy damage), ties by id.</summary>
    public static IReadOnlyList<string> DifficultyOrder(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.DifficultyPresets.Values
            .OrderBy(p => p.EnemyHealthMult * p.EnemyDamageMult)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => p.Id)
            .ToArray();
    }

    /// <summary>The preset that leaves the enemies as authored: the one whose multipliers are nearest to 1.</summary>
    public static DifficultyPresetDefinition NeutralDifficulty(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.DifficultyPresets.Values
            .OrderBy(p => MathF.Abs(p.EnemyHealthMult * p.EnemyDamageMult - 1f))
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .First();
    }

    /// <summary>The first zone the player can be in: the lowest unlock order among the zones that are not a boss arena.</summary>
    public static ZoneDefinition StartingZone(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Zones.Values
            .Where(z => !z.IsBossArena)
            .OrderBy(z => z.UnlockOrder)
            .ThenBy(z => z.Id, StringComparer.Ordinal)
            .First();
    }

    /// <summary>The campfire of the starting zone (the one the player respawns at until they rest at another).</summary>
    public static CampfireDefinition StartingCampfire(GameDataSet data)
    {
        var zone = StartingZone(data);
        return data.Campfires.Values
            .Where(c => string.Equals(c.ZoneId, zone.Id, StringComparison.Ordinal))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .First();
    }

    /// <summary>
    /// The mission that ends the campaign (the epilogue plays when it completes): the main-story mission with the
    /// highest <c>sequence_order</c>, ties by id; null when the data has no main-story mission.
    /// </summary>
    public static MissionDefinition? FinalMission(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Missions.Values
            .Where(m => m.IsMainStory)
            .OrderByDescending(m => m.SequenceOrder)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .FirstOrDefault();
    }
}
