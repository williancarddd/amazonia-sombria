using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.World;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>PI-12: where a journey begins and how the presets are ordered come from the data, not from ids in code.</summary>
public sealed class CampaignStartTests
{
    private static readonly GameDataSet Data = ContentTestSupport.LoadSeededGameData();

    [Fact]
    public void Difficulty_presets_run_from_the_gentlest_to_the_harshest()
    {
        var order = CampaignStart.DifficultyOrder(Data);
        Assert.Equal(Data.DifficultyPresets.Count, order.Count);
        var products = order.Select(id => Data.DifficultyPresets[id]).Select(p => p.EnemyHealthMult * p.EnemyDamageMult).ToArray();
        Assert.Equal(products.OrderBy(x => x), products);
    }

    [Fact]
    public void The_neutral_preset_leaves_the_enemies_as_authored()
    {
        var preset = CampaignStart.NeutralDifficulty(Data);
        Assert.Equal(1f, preset.EnemyHealthMult * preset.EnemyDamageMult, precision: 4);
    }

    [Fact]
    public void The_journey_starts_in_the_first_open_zone_at_its_own_campfire()
    {
        var zone = CampaignStart.StartingZone(Data);
        Assert.False(zone.IsBossArena);
        Assert.Equal(Data.Zones.Values.Where(z => !z.IsBossArena).Min(z => z.UnlockOrder), zone.UnlockOrder);
        Assert.Equal(zone.Id, CampaignStart.StartingCampfire(Data).ZoneId);
    }

    [Fact]
    public void The_rito_and_the_melee_floor_and_the_pre_class_body_are_in_balance_constants()
    {
        Assert.True(AshRiteService.GetCooldownSeconds(Data) >= 0f);
        Assert.True(AshRiteService.GetChannelSeconds(Data) >= 0f);
        Assert.True(Data.GetConstant(BalanceKeys.MeleeMinReachMeters) > 0f);
        Assert.True(Data.GetConstant(BalanceKeys.PreClassHealth) > 0f);
        Assert.True(Data.GetConstant(BalanceKeys.PreClassSap) > 0f);
        Assert.True(Data.GetConstant(BalanceKeys.PreClassAttributePoints) > 0f);
    }
}
