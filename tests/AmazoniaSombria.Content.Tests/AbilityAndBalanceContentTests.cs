using System.Reflection;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abilities.Npc;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Economy;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Validates the seeded content against the typed loaders (§11.4 items 2 and 7): every skill effect against the ability
/// registry, every balance key the code reads, and the shop rules decided for V05.
/// </summary>
public sealed class AbilityAndBalanceContentTests
{
    private static readonly Lazy<GameDataSet> SeedData = new(ContentTestSupport.LoadSeededGameData);

    [Fact]
    public void EverySkillEffectJson_ParsesStrictlyAgainstTheAbilityRegistry()
    {
        var data = SeedData.Value;
        var registry = AbilityRegistry.CreateDefault();

        // Strict mode throws ContentValidationException on any unknown/missing key or out-of-range value.
        var catalog = SkillEffectCatalog.Build(data, registry, ContentValidationMode.Strict);

        Assert.Empty(catalog.DisabledSkillIds);
        foreach (var skill in data.Skills.Values)
        {
            bool parsed = skill.SkillKind == SkillEffectCatalog.ActiveKind
                ? catalog.TryGetActive(skill.Id, out _)
                : catalog.TryGetPassive(skill.Id, out _);
            Assert.True(parsed, $"Skill '{skill.Id}' was not parsed.");
        }
    }

    [Fact]
    public void EveryConductedZoneTag_IsProducedByAGroundZoneSkill()
    {
        var catalog = SkillEffectCatalog.Build(SeedData.Value, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        var producedTags = catalog.Active.Values
            .Select(d => d.Parameters)
            .OfType<GroundZoneParameters>()
            .Select(p => p.ZoneTag)
            .Where(t => t is not null)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var line in catalog.Active.Values.Select(d => d.Parameters).OfType<LineFissureParameters>())
        {
            if (line.ConductsZoneTag is { } tag)
                Assert.Contains(tag, producedTags);
        }
    }

    [Fact]
    public void TimboDart_MarksAndWeakensForItsDuration()
    {
        var catalog = SkillEffectCatalog.Build(SeedData.Value, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        Assert.True(catalog.TryGetActive("timbo_dart", out var dart));
        var parameters = Assert.IsType<ProjectileParameters>(dart.Parameters);
        Assert.True(parameters.AppliesMarked);
        Assert.True(parameters.AppliesWeakened);
        Assert.True(dart.Skill.DurationSeconds > 0f);
    }

    [Fact]
    public void EveryBalanceKeyReadByTheCode_ExistsInTheDatabase()
    {
        var data = SeedData.Value;
        var keys = typeof(BalanceKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();

        Assert.NotEmpty(keys);
        foreach (string key in keys)
            Assert.True(data.BalanceConstants.ContainsKey(key), $"BalanceKeys names '{key}', which is missing from balance_constants.");

        // The typed tuning records read their keys at construction and fail fast when one is missing.
        _ = AbilityTuning.FromData(data);
        _ = Core.Actors.DerivedStats.FromData(data);
        _ = Client.Presentation.Feedback.HitStopTuning.FromData(data);
        _ = Client.Scenes.Gameplay.DialogueInputGate.FromData(data);
    }

    [Fact]
    public void EveryWeapon_ResolvesItsCombatProfile()
    {
        var data = SeedData.Value;
        float meleeRange = data.GetConstant(BalanceKeys.BasicAttackRangeMeters);
        foreach (var weapon in data.Items.Values.Where(i => i.EquipmentSlot == "weapon"))
        {
            var profile = WeaponCombatProfile.Resolve(weapon, data, meleeRange);
            if (profile.CombatRange == Core.Inventory.WeaponCombatRange.Ranged)
                Assert.True(profile.ProjectileSpeedMps > 0f && profile.ProjectileRangeMeters > 0f, weapon.Id);
        }
    }

    [Fact]
    public void EveryEnemyBehaviorJson_IsReadable()
    {
        foreach (var enemy in SeedData.Value.Enemies.Values)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(string.IsNullOrWhiteSpace(enemy.BehaviorJson) ? "{}" : enemy.BehaviorJson);
            Assert.Equal(System.Text.Json.JsonValueKind.Object, doc.RootElement.ValueKind);
            _ = EnemyBehaviorProfile.FromDefinition(enemy);
        }
    }

    [Fact]
    public void V05_TheVillageHutSellsEveryPathItsOwnStartingWeapon()
    {
        var data = SeedData.Value;
        var hut = data.Shops["shop_jaguar_village"];
        var offered = new List<ShopInventoryEntry>();

        foreach (var path in data.Classes.Values.Where(c => c.IsEnabled))
        {
            Assert.NotNull(path.StartingWeaponId);
            ShopService.CollectOffered(hut, data, path.Id, offered);
            var own = Assert.Single(offered, e => e.ItemId == path.StartingWeaponId);
            Assert.Null(own.UnlockMissionId);
            Assert.True(data.Items[path.StartingWeaponId!].SellPriceAmber > 0, $"{path.StartingWeaponId} must be sellable (V05).");

            // D30: no other path's weapon leaks into this path's offer.
            foreach (var entry in offered)
                Assert.True(Core.Inventory.EquipmentRules.IsWearableBy(data.Items[entry.ItemId], path.Id), entry.ItemId);
        }
    }

    [Fact]
    public void EveryEnemyAbility_ParsesStrictly_AndEveryBossRootsItselfAgainstKnockback()
    {
        var data = SeedData.Value;
        var catalog = NpcAbilityCatalog.Build(data, NpcAbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        Assert.Empty(catalog.DisabledEnemyIds);

        // V51: bosses resist the push only through this ability, in windows; outside them they are pushed normally.
        foreach (var boss in data.Enemies.Values.Where(e => e.IsBoss))
        {
            var immunity = Assert.Single(catalog.For(boss.Id), a => a.AbilityId == KnockbackImmunityAbility.AbilityId);
            var parameters = Assert.IsType<KnockbackImmunityParameters>(immunity.Parameters);
            Assert.Equal(5f, parameters.DurationSeconds); // owner, 2026-11-29
            Assert.True(parameters.IntervalSeconds > parameters.DurationSeconds, boss.Id);
        }
    }

    [Fact]
    public void W3S7_SellingAtAnyHut_RestocksTheHutThatListsTheItem()
    {
        var data = SeedData.Value;
        var quarryMaul = data.Shops["shop_water_quarry"].Inventory.Single(e => e.ItemId == "basalt_maul");
        Assert.NotNull(quarryMaul.StockLimit);
        Assert.DoesNotContain(data.Shops["shop_jaguar_village"].Inventory, e => e.ItemId == "basalt_maul");

        var wallet = new Wallet(10_000);
        var bag = new Core.Inventory.Bag();
        var shopState = new ShopState();
        var completed = new HashSet<string>(StringComparer.Ordinal) { quarryMaul.UnlockMissionId! };

        Assert.True(ShopService.TryBuy("shop_water_quarry", "basalt_maul", 1, wallet, bag, shopState, completed, "stone_warden", data, null, out _));
        Assert.Equal(0, shopState.GetRemainingStock(quarryMaul));

        // Sold back at the village hut, the maul returns to the quarry's stock instead of vanishing (V05 hut included).
        Assert.True(ShopService.TrySell("shop_jaguar_village", bag.FindFirstSlot("basalt_maul"), 1, wallet, bag, shopState, data, null, out _));
        Assert.Equal(1, shopState.GetRemainingStock(quarryMaul));
        Assert.True(ShopService.TryBuy("shop_water_quarry", "basalt_maul", 1, wallet, bag, shopState, completed, "stone_warden", data, null, out _));

        // A starting weapon sold at the hut has unlimited stock there: nothing is recorded anywhere.
        string startingWeapon = data.Classes["stone_warden"].StartingWeaponId!;
        bag.TryAdd(data.Items[startingWeapon], 1);
        Assert.True(ShopService.TrySell("shop_water_quarry", bag.FindFirstSlot(startingWeapon), 1, wallet, bag, shopState, data, null, out _));
        Assert.DoesNotContain(shopState.AllPurchases, p => p.ItemId == startingWeapon);
    }
}
