using AmazoniaSombria.Core.Balance;
using AmazoniaSombria.Core.Definitions;
using Xunit;
using Xunit.Abstractions;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Automated RPG balance audit: verifies Equipment Power Budgets, symmetric class weapon progression,
/// headless tactical/heavy TTK &amp; TTD bounds across all 5 classes, and campaign Amber economy.
/// </summary>
public sealed class BalanceAuditContentTests
{
    private static readonly Lazy<GameDataSet> SeedData = new(ContentTestSupport.LoadSeededGameData);
    private readonly ITestOutputHelper _output;

    public BalanceAuditContentTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void AllEquipment_HaveTierAndRespectPowerBudget()
    {
        var data = SeedData.Value;
        var failures = new List<string>();

        foreach (var item in data.Items.Values.OrderBy(i => i.Id, StringComparer.Ordinal))
        {
            if (!string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase))
            {
                if (item.Tier is not null)
                    failures.Add($"{item.Id}: non-equipment must have NULL tier.");
                continue;
            }

            if (item.Tier is not (>= 1 and <= 5))
            {
                failures.Add($"{item.Id}: equipment must declare tier 1..5.");
                continue;
            }

            float target = EquipmentBudgetModel.ComputeTargetBudget(item.Tier.Value, item.EquipmentSlot, item.Rarity);
            float actual = EquipmentBudgetModel.ComputeActualBudget(item);
            float ratio = target > 0f ? MathF.Abs(actual - target) / target : 1f;
            if (ratio > 0.12f)
                failures.Add($"{item.Id} (T{item.Tier} {item.EquipmentSlot} {item.Rarity}): actual budget {actual:F1} deviates >12% from target {target:F1}.");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void AllFiveClasses_HaveWeaponProgressionAtTier1Tier3AndTier5()
    {
        var data = SeedData.Value;
        var weapons = data.Items.Values
            .Where(i => string.Equals(i.ItemType, "equipment", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(i.EquipmentSlot, "weapon", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var cls in data.Classes.Values)
        {
            Assert.NotNull(cls.StartingWeaponId);
            var start = data.Items[cls.StartingWeaponId!];
            Assert.Equal(1, start.Tier);

            bool hasT3 = weapons.Any(w => w.Tier == 3 && string.Equals(w.RequiredClassId, cls.Id, StringComparison.OrdinalIgnoreCase));
            Assert.True(hasT3, $"Class '{cls.Id}' is missing a dedicated Tier 3 weapon.");

            bool hasT5SameRange = weapons.Any(w => w.Tier == 5 &&
                (w.RequiredClassId is null || string.Equals(w.RequiredClassId, cls.Id, StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(w.CombatRange, start.CombatRange, StringComparison.OrdinalIgnoreCase));
            Assert.True(hasT5SameRange, $"Class '{cls.Id}' is missing a Tier 5 weapon matching range '{start.CombatRange}'.");
        }
    }

    [Fact]
    public void HeadlessCombatSimulation_AllClassesMeetTacticalTtkAndTtdBounds()
    {
        var data = SeedData.Value;
        var normal = data.DifficultyPresets["normal"];
        var classes = data.Classes.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToList();

        // Standard matchups: (EnemyId, PlayerLevel, PlayerTier, MinTtk, MaxTtk, MinHitsToDie)
        var scenarios = new (string EnemyId, int Level, int Tier, float MinTtk, float MaxTtk, float MinHitsToDie)[]
        {
            ("touched_shade", 1, 1, 3.0f, 12.0f, 4.0f),
            ("timbo_spitter", 3, 2, 3.0f, 12.0f, 4.0f),
            ("deep_bark",     5, 3, 5.0f, 16.0f, 4.0f),
            ("twisted_beast", 7, 4, 3.5f, 13.0f, 4.0f),
            ("hungry_echo",   9, 5, 4.0f, 14.0f, 4.5f),
            ("voice_echo",    5, 3, 25.0f, 95.0f, 3.5f),
            ("master_kaue",  10, 5, 25.0f, 90.0f, 3.8f),
            ("void_anhanga", 10, 5, 40.0f, 135.0f, 3.2f),
        };

        var failures = new List<string>();
        foreach (var (enemyId, level, tier, minTtk, maxTtk, minHits) in scenarios)
        {
            var enemy = data.Enemies[enemyId];
            var reports = classes.Select(c => CombatBalanceSimulator.SimulateMatchup(c, level, tier, enemy, normal, data)).ToList();
            float avgTtk = reports.Average(r => r.TtkSeconds);

            foreach (var r in reports)
            {
                _output.WriteLine($"{r.EnemyId,-14} | {r.ClassId,-14} | TTK={r.TtkSeconds,5:F1}s | HitsToDie={r.HitsToDie,4:F1} | DPS={r.PlayerDps,5:F1} | eHP={r.PlayerEhp,5:F0}");

                if (r.TtkSeconds < minTtk || r.TtkSeconds > maxTtk)
                    failures.Add($"{r.EnemyId}/{r.ClassId}: TTK {r.TtkSeconds:F1}s outside [{minTtk}, {maxTtk}]s.");
                if (r.HitsToDie < minHits)
                    failures.Add($"{r.EnemyId}/{r.ClassId}: HitsToDie {r.HitsToDie:F1} below {minHits} (one-shot risk).");

                float parityDev = MathF.Abs(r.TtkSeconds - avgTtk) / avgTtk;
                if (parityDev > 0.25f)
                    failures.Add($"{r.EnemyId}/{r.ClassId}: TTK {r.TtkSeconds:F1}s deviates {parityDev:P0} from class avg {avgTtk:F1}s (>25%).");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void CampaignEconomy_MissionRewardsCoverProgressionGear()
    {
        var data = SeedData.Value;
        int totalMissionAmber = data.Missions.Values.Sum(m => m.RewardAmber);
        int totalMissionXp = data.Missions.Values.Sum(m => m.RewardXp);

        // Missions provide ~80-95% of Grau 10 XP (3920); mandatory combat kills carry the player to Grau 10-11 by M8.
        Assert.InRange(totalMissionXp, 3200, 3800);

        int t3WeaponPrice = data.Items["basalt_maul"].BuyPriceAmber;
        int t3OutfitPrice = data.Items["caiman_cuirass"].BuyPriceAmber;
        int t5RelicPrice = data.Items["ancients_spear"].BuyPriceAmber;
        Assert.True(totalMissionAmber >= t3WeaponPrice + t3OutfitPrice + t5RelicPrice,
            $"Total mission Amber ({totalMissionAmber}) should cover a full T3+T5 gear upgrade ({t3WeaponPrice + t3OutfitPrice + t5RelicPrice}).");
    }

    [Fact]
    public void AttackSpeed_SeedWeaponsAndPassivesFollowArchetypeRules()
    {
        var data = SeedData.Value;
        float meleeDefault = data.GetConstant(BalanceKeys.BasicAttackRangeMeters);

        // Non-staff ranged weapons have the highest attack speed bonuses; staves I/III and heavy basalt maul stay at 0.
        Assert.Equal(0.15f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["tucum_blowgun"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0.25f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["paxiuba_blowgun"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0.12f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["cold_ash_blade"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0.15f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["harpia_claws"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0.10f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["ancients_spear"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0.12f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["ancients_rod"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["storm_staff"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["igapo_staff"], data, meleeDefault).AttackSpeedBonus, precision: 3);
        Assert.Equal(0f, Core.Combat.WeaponCombatProfile.Resolve(data.Items["basalt_maul"], data, meleeDefault).AttackSpeedBonus, precision: 3);

        // Edited existing passives grant attack speed bonuses (including optional shaman niche).
        var catalog = Core.Abilities.SkillEffectCatalog.Build(data, Core.Abilities.AbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        Assert.True(catalog.TryGetPassive("timbo_tip", out var timboTip) && timboTip.AttackSpeedBonus > 0.10f);
        Assert.True(catalog.TryGetPassive("true_thorn", out var trueThorn) && trueThorn.AttackSpeedBonus > 0.15f);
        Assert.True(catalog.TryGetPassive("jaguar_heart", out var jaguarHeart) && jaguarHeart.AttackSpeedBonus > 0.10f);
        Assert.True(catalog.TryGetPassive("shadow_edge", out var shadowEdge) && shadowEdge.AttackSpeedBonus > 0.08f);
        Assert.True(catalog.TryGetPassive("seasons_wheel", out var seasonsWheel) && seasonsWheel.AttackSpeedBonus > 0.10f);
    }
}
