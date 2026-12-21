using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class InventoryAndEconomyTests
{
    [Fact]
    public void Bag_EnforcesR3_FillsCompatibleStacksAndFailsAtomicallyOnOverflow()
    {
        var data = TestGameDataFactory.CreateDefault();
        var extract = data.Items["dragonblood_extract"]; // MaxStack = 5
        var bag = new Bag(capacity: 2);

        Assert.True(bag.TryAdd(extract, 3));
        Assert.Equal(3, bag.GetSlot(0)!.Quantity);
        Assert.Null(bag.GetSlot(1));

        // Adds 4 more -> tops off slot 0 to 5, puts 2 in slot 1
        Assert.True(bag.TryAdd(extract, 4));
        Assert.Equal(5, bag.GetSlot(0)!.Quantity);
        Assert.Equal(2, bag.GetSlot(1)!.Quantity);

        // Requesting 4 more exceeds remaining space (3) -> fails atomically without mutating!
        Assert.False(bag.TryAdd(extract, 4));
        Assert.Equal(7, bag.CountOf(extract.Id));

        // Requesting exact remaining space (3) succeeds
        Assert.True(bag.TryAdd(extract, 3));
        Assert.Equal(10, bag.CountOf(extract.Id));
    }

    [Fact]
    public void ConsumableService_EnforcesR4_RestoresHealthGraduallyOverThreeSeconds()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        string? consumedId = null;
        events.Subscribe<ItemConsumed>(e => consumedId = e.ItemId);

        var bag = new Bag();
        bag.TryAdd(data.Items["dragonblood_extract"], 2); // Heals 45 HP over 3s

        var player = new Actor("player", Faction.Player, Vector3.Zero)
        {
            Health = new HealthComponent(100f),
            Sap = new SapPoolComponent(50f),
        };
        // Damage player down to 40 HP
        var actors = new ActorRegistry();
        var pReg = actors.Register(player);
        var enemy = actors.Register(new Actor("e", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(50f) });
        var combat = new Combat.CombatResolver(data, actors, events, new Random(1)); // seeded per §7.5
        combat.Resolve(new Combat.DamageRequest(enemy.Id, pReg.Id, null, 60f, Vector3.Zero, Vector3.Zero),
            0.0, TestGameDataFactory.StandardDifficulty);
        Assert.Equal(40f, player.Health.Current, precision: 2);

        Assert.True(ConsumableService.TryConsumeFromBag(player, bag, 0, data, new ConsumableCooldown(), events));
        Assert.Equal("dragonblood_extract", consumedId);
        Assert.Equal(1, bag.CountOf("dragonblood_extract"));

        // Immediate tick hasn't happened yet -> still 40 HP (not instant!)
        Assert.Equal(40f, player.Health.Current, precision: 2);

        // Hybrid heal: 45 base + 20% of 100 MaxHP = 65 HP over 3s.
        // Halfway (1.5s) -> +32.5 HP => 72.5 HP
        player.StatusEffects.Tick(1.5f, player.Health, player.Sap);
        Assert.Equal(72.5f, player.Health.Current, precision: 2);

        // Complete (another 1.5s) -> +32.5 HP => 100 HP (clamped to MaxHealth)
        player.StatusEffects.Tick(1.5f, player.Health, player.Sap);
        Assert.Equal(100f, player.Health.Current, precision: 2);
        Assert.False(player.StatusEffects.Has(StatusEffectKind.HealHealthOverTime));
    }

    [Fact]
    public void DurabilityAndEquipment_EnforceR5R11R12AndR18()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var bag = new Bag();
        var equipment = new Equipment();

        // Equip weapon (100 max dur, +8 ATK, +2 STR) and keep outfit (100 max dur) in bag
        bag.TryAdd(data.Items["itauba_club"], 1);
        bag.TryAdd(data.Items["fiber_cloak"], 1);
        bag.TryAdd(data.Items["repair_scroll"], 1);

        Assert.True(equipment.TryEquipFromBag(bag, 0, data, "stone_warden"));
        Assert.Equal(8f, equipment.ComputeActiveBonuses(data).AttackPower);

        // R-11: death on Normal (25% loss) degrades BOTH equipped and bagged equipment using ceiling
        // itauba_club: ceil(0.25 * 100) = 25 -> 75
        // fiber_cloak: ceil(0.25 * 100) = 25 -> 75
        int affected = DurabilityRules.DegradeAllOnDeath(equipment, bag, data, TestGameDataFactory.StandardDifficulty, events, 1);
        Assert.Equal(2, affected);
        Assert.Equal(75, equipment.Get(EquipmentSlot.Weapon)!.CurrentDurability);
        Assert.Equal(75, bag.GetSlot(0)!.CurrentDurability); // the Bornal compacts after equipping (V87)

        // Degrade weapon to 0 over repeated deaths -> R-18 broken item remains equipped but grants 0 bonus
        for (int i = 0; i < 3; i++)
            DurabilityRules.DegradeAllOnDeath(equipment, bag, data, TestGameDataFactory.StandardDifficulty);

        Assert.NotNull(equipment.Get(EquipmentSlot.Weapon));
        Assert.Equal(0, equipment.Get(EquipmentSlot.Weapon)!.CurrentDurability);
        Assert.Equal(0f, equipment.ComputeActiveBonuses(data).AttackPower);
        Assert.Equal(0, equipment.ComputeActiveBonuses(data).Strength);

        // R-12: one repair scroll restores every broken item (V87) and the bonuses
        bool repaired = DurabilityRules.TryRepairWithScroll(
            bag, equipment, data, "repair_scroll", events: events);
        Assert.True(repaired);
        Assert.Equal(100, equipment.Get(EquipmentSlot.Weapon)!.CurrentDurability);
        Assert.Equal(100, bag.GetSlot(0)!.CurrentDurability);
        Assert.Equal(0, bag.CountOf("repair_scroll"));
        Assert.Equal(8f, equipment.ComputeActiveBonuses(data).AttackPower);
    }

    [Fact]
    public void ShopService_EnforcesR9_BuyAndSellTransactions()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var wallet = new Wallet(150);
        var bag = new Bag(capacity: 2);
        var shopState = new ShopState();
        var completedMissions = new HashSet<string>(StringComparer.Ordinal);

        // Talisman requires m1_teste
        Assert.False(ShopService.TryBuy("shop_jaguar_village", "samauma_seed", 1, wallet, bag, shopState, completedMissions, "stone_warden", data, events, out var err));
        Assert.Equal("mission_prerequisite_not_met", err);

        // Extract uses price_override (12 instead of 18)
        Assert.True(ShopService.TryBuy("shop_jaguar_village", "dragonblood_extract", 2, wallet, bag, shopState, completedMissions, "stone_warden", data, events, out _));
        Assert.Equal(126, wallet.Amber);
        Assert.Equal(2, bag.CountOf("dragonblood_extract"));

        // Unlock m1_teste and buy unique stock talisman (cost 140, stock 1)
        completedMissions.Add("m1_teste");
        wallet.Add(20);
        Assert.True(ShopService.TryBuy("shop_jaguar_village", "samauma_seed", 1, wallet, bag, shopState, completedMissions, "stone_warden", data, events, out _));
        Assert.Equal(6, wallet.Amber);

        // Second talisman fails due to stock limit
        wallet.Add(500);
        Assert.False(ShopService.TryBuy("shop_jaguar_village", "samauma_seed", 1, wallet, bag, shopState, completedMissions, "stone_warden", data, events, out err));
        Assert.Equal("insufficient_stock", err);

        // Sell 1 extract for SellPriceAmber (6)
        Assert.True(ShopService.TrySell("shop_jaguar_village", 0, 1, wallet, bag, shopState, data, events, out _));
        Assert.Equal(512, wallet.Amber);
        Assert.Equal(1, bag.CountOf("dragonblood_extract"));
    }

    [Fact]
    public void R1_05_ExtractsShareACooldownBetweenUses()
    {
        var data = TestGameDataFactory.CreateDefault();
        var bag = new Bag();
        bag.TryAdd(data.Items["dragonblood_extract"], 3);
        bag.TryAdd(data.Items["guarana_broth"], 1);
        var player = new Actor("player", Faction.Player, Vector3.Zero)
        {
            Health = new HealthComponent(200f),
            Sap = new SapPoolComponent(50f),
        };
        var cooldown = new ConsumableCooldown();
        float cooldownSeconds = TestGameDataFactory.Constant(BalanceKeys.ExtractCooldownSeconds);

        Assert.True(ConsumableService.TryConsumeFromBag(player, bag, 0, data, cooldown));
        Assert.Equal(cooldownSeconds, cooldown.RemainingSeconds, precision: 4);

        // A second drink of either extract is refused and nothing leaves the Bornal.
        Assert.False(ConsumableService.TryConsumeFromBag(player, bag, 0, data, cooldown));
        Assert.False(ConsumableService.TryConsumeFromBag(player, bag, 1, data, cooldown));
        Assert.Equal(2, bag.CountOf("dragonblood_extract"));
        Assert.Equal(1, bag.CountOf("guarana_broth"));
        Assert.Single(player.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.HealHealthOverTime);

        cooldown.Tick(cooldownSeconds * 0.5f);
        Assert.Equal(0.5f, cooldown.Progress, precision: 4);
        cooldown.Tick(cooldownSeconds * 0.5f);
        Assert.True(cooldown.IsReady);
        Assert.True(ConsumableService.TryConsumeFromBag(player, bag, 1, data, cooldown));
    }

    [Fact]
    public void R1_17_PurchasePublishesOnlyTheShopTransaction()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var collected = new List<ItemCollected>();
        var transactions = new List<ShopTransactionCompleted>();
        events.Subscribe<ItemCollected>(e => collected.Add(e));
        events.Subscribe<ShopTransactionCompleted>(e => transactions.Add(e));

        Assert.True(ShopService.TryBuy("shop_jaguar_village", "dragonblood_extract", 1, new Wallet(100), new Bag(), new ShopState(),
            new HashSet<string>(StringComparer.Ordinal), "stone_warden", data, events, out _));

        Assert.Empty(collected);
        var tx = Assert.Single(transactions);
        Assert.True(tx.IsPurchase);
        Assert.Equal(-12, tx.AmberDelta);
    }

    [Fact]
    public void R9_SellingBackToAStockLimitedShopRestocksIt()
    {
        var data = TestGameDataFactory.CreateDefault();
        var wallet = new Wallet(500);
        var bag = new Bag();
        var shopState = new ShopState();
        var completed = new HashSet<string>(StringComparer.Ordinal);
        var entry = data.Shops["shop_jaguar_village"].Inventory.Single(e => e.ItemId == "basalt_maul");

        Assert.True(ShopService.TryBuy("shop_jaguar_village", "basalt_maul", 1, wallet, bag, shopState, completed, "stone_warden", data, null, out _));
        Assert.Equal(0, shopState.GetRemainingStock(entry));

        Assert.True(ShopService.TrySell("shop_jaguar_village", bag.FindFirstSlot("basalt_maul"), 1, wallet, bag, shopState, data, null, out _));
        Assert.Equal(1, shopState.GetRemainingStock(entry));

        // Never above the limit: selling one the shop never sold leaves the stock full.
        bag.TryAdd(data.Items["basalt_maul"], 1);
        Assert.True(ShopService.TrySell("shop_jaguar_village", bag.FindFirstSlot("basalt_maul"), 1, wallet, bag, shopState, data, null, out _));
        Assert.Equal(1, shopState.GetRemainingStock(entry));
    }

    [Fact]
    public void V05_StartingWeaponCanBeSoldAndBoughtBackAtTheHut()
    {
        var data = TestGameDataFactory.CreateDefault();
        var wallet = new Wallet(0);
        var bag = new Bag();
        var shopState = new ShopState();
        string startingWeapon = data.Classes["stone_warden"].StartingWeaponId!;
        bag.TryAdd(data.Items[startingWeapon], 1);

        Assert.True(ShopService.TrySell("shop_jaguar_village", 0, 1, wallet, bag, shopState, data, null, out _));
        Assert.Equal(data.Items[startingWeapon].SellPriceAmber, wallet.Amber);
        Assert.Equal(0, bag.CountOf(startingWeapon));

        wallet.Add(data.Items[startingWeapon].BuyPriceAmber);
        Assert.True(ShopService.TryBuy("shop_jaguar_village", startingWeapon, 1, wallet, bag, shopState,
            new HashSet<string>(StringComparer.Ordinal), "stone_warden", data, null, out _));
        Assert.Equal(1, bag.CountOf(startingWeapon));
    }

    [Fact]
    public void R5_PathBoundWeaponOnlyEquipsOnItsOwnPath()
    {
        var data = TestGameDataFactory.CreateDefault();
        var bag = new Bag();
        var equipment = new Equipment();
        bag.TryAdd(data.Items["itauba_club"], 1);   // bound to "stone_warden"
        bag.TryAdd(data.Items["fiber_cloak"], 1);  // outfit: any path

        // Another path (and no path yet) cannot wield it; the weapon stays in the Bornal
        Assert.False(equipment.TryEquipFromBag(bag, 0, data, "ash_stalker"));
        Assert.False(equipment.TryEquipFromBag(bag, 0, data, null));
        Assert.Null(equipment.Get(EquipmentSlot.Weapon));
        Assert.Equal("itauba_club", bag.GetSlot(0)!.ItemId);

        // Unbound items fit every path
        Assert.True(equipment.TryEquipFromBag(bag, 1, data, "ash_stalker"));
        Assert.Equal("fiber_cloak", equipment.Get(EquipmentSlot.Outfit)!.ItemId);

        // Its own path wields it
        Assert.True(equipment.TryEquipFromBag(bag, 0, data, "stone_warden"));
        Assert.Equal("itauba_club", equipment.Get(EquipmentSlot.Weapon)!.ItemId);
    }

    [Fact]
    public void R9_ShopHidesAndRefusesWeaponsOfOtherPaths()
    {
        var data = TestGameDataFactory.CreateDefault();
        var shop = data.Shops["shop_jaguar_village"];
        var offered = new List<ShopInventoryEntry>();

        ShopService.CollectOffered(shop, data, "stone_warden", offered);
        Assert.Contains(offered, e => e.ItemId == "itauba_club");
        Assert.Equal(shop.Inventory.Count, offered.Count);

        ShopService.CollectOffered(shop, data, "ash_stalker", offered);
        Assert.DoesNotContain(offered, e => e.ItemId == "itauba_club");
        Assert.DoesNotContain(offered, e => e.ItemId == "basalt_maul");
        Assert.Equal(shop.Inventory.Count - 2, offered.Count); // both Stone-path weapons hidden

        var wallet = new Wallet(500);
        var bag = new Bag();
        var completedMissions = new HashSet<string>(StringComparer.Ordinal);
        Assert.False(ShopService.TryBuy("shop_jaguar_village", "itauba_club", 1, wallet, bag, new ShopState(), completedMissions,
            "ash_stalker", data, null, out var err));
        Assert.Equal("wrong_path", err);
        Assert.Equal(500, wallet.Amber);
        Assert.Equal(0, bag.CountOf("itauba_club"));

        Assert.True(ShopService.TryBuy("shop_jaguar_village", "itauba_club", 1, wallet, bag, new ShopState(), completedMissions,
            "stone_warden", data, null, out _));
        Assert.Equal(1, bag.CountOf("itauba_club"));
    }

    [Theory]
    [InlineData("melee", true, WeaponCombatRange.Melee)]
    [InlineData("MELEE", true, WeaponCombatRange.Melee)]
    [InlineData("ranged", true, WeaponCombatRange.Ranged)]
    [InlineData("Ranged", true, WeaponCombatRange.Ranged)]
    [InlineData(null, false, default(WeaponCombatRange))]
    [InlineData("", false, default(WeaponCombatRange))]
    [InlineData("magic", false, default(WeaponCombatRange))]
    public void WeaponCombatRangeParser_ParsesValidModesOnly(string? raw, bool expectedOk, WeaponCombatRange expectedRange)
    {
        bool ok = WeaponCombatRangeParser.TryParse(raw, out var parsed);
        Assert.Equal(expectedOk, ok);
        if (expectedOk)
            Assert.Equal(expectedRange, parsed);
    }

    [Fact]
    public void PlayerProjectile_AdvancesClampedToMaxRangeAndDetectsFastSegmentHitsWithoutTunneling()
    {
        var proj = new Combat.PlayerProjectile(
            id: 1,
            sourceId: new ActorId(1, 1),
            weaponItemId: "storm_bolt_staff",
            vfxProfile: "storm_bolt",
            origin: new Vector3(0f, 1f, 0f),
            direction: Vector3.UnitX,
            speedMetersPerSecond: 20f,
            baseDamage: 14f,
            knockbackMeters: 0.8f,
            hitRadiusMeters: 0.55f,
            maxRangeMeters: 10f);

        // Single large step (0.3s -> 6m) passes right over a target at x=3.2m without tunneling.
        bool expired = proj.Advance(0.30f, hoverHeightMeters: 1.0f, (_, _) => 0f);
        Assert.False(expired);
        Assert.Equal(6f, proj.Position.X, precision: 3);
        Assert.True(Combat.PlayerProjectileMath.SegmentIntersectsCircleXZ(
            proj.PreviousPosition, proj.Position, new Vector3(3.2f, 0f, 0.2f), 0.9f, out float hitT));
        Assert.Equal((3.2f - MathF.Sqrt(0.9f * 0.9f - 0.2f * 0.2f)) / 6f, hitT, precision: 5);

        // Target far off-axis does not register a hit.
        Assert.False(Combat.PlayerProjectileMath.SegmentIntersectsCircleXZ(
            proj.PreviousPosition, proj.Position, new Vector3(3.2f, 0f, 3.0f), 0.9f, out _));

        // Second step reaches maxRangeMeters (10m) and clamps cleanly.
        bool expired2 = proj.Advance(0.30f, hoverHeightMeters: 1.0f, (_, _) => 0f);
        Assert.True(expired2);
        Assert.Equal(10f, proj.Position.X, precision: 3);
    }

    [Fact]
    public void WeaponCombatProfile_ResolvesEffectJsonAndBalanceConstants()
    {
        var data = TestGameDataFactory.CreateDefault();
        var rangedWeapon = new ItemDefinition(
            "test_staff", "Cajado Teste", "Teste", "equipment", "weapon", "common",
            1, 45, 18, 100, 0f, 0f, 0f, 0, 0, 0, 3, 7f, 0f,
            """{"vfx_profile":"storm_bolt","hit_weight":"medium","projectile_speed_key":"ranged_staff_speed_mps","projectile_range_key":"ranged_staff_range_m"}""",
            null, null, null, "ranged");

        var profile = Combat.WeaponCombatProfile.Resolve(rangedWeapon, data, defaultMeleeRangeMeters: 2.6f);
        Assert.Equal(WeaponCombatRange.Ranged, profile.CombatRange);
        Assert.Equal("storm_bolt", profile.VfxProfile);
        Assert.Equal("medium", profile.HitWeight);
        Assert.Equal(TestGameDataFactory.Constant("ranged_staff_speed_mps"), profile.ProjectileSpeedMps);
        Assert.Equal(TestGameDataFactory.Constant("ranged_staff_range_m"), profile.ProjectileRangeMeters);

        // A ranged weapon without projectile keys, or one naming a missing constant, fails fast at load.
        var keyless = rangedWeapon with { EffectJson = "{}" };
        Assert.Throws<ContentValidationException>(() => Combat.WeaponCombatProfile.Resolve(keyless, data, 2.6f));
        var typo = rangedWeapon with { EffectJson = """{"projectile_speed_key":"ranged_staf_speed_mps","projectile_range_key":"ranged_staff_range_m"}""" };
        Assert.Throws<KeyNotFoundException>(() => Combat.WeaponCombatProfile.Resolve(typo, data, 2.6f));

        var unarmed = Combat.WeaponCombatProfile.Resolve(null, data, defaultMeleeRangeMeters: 2.6f);
        Assert.Equal(WeaponCombatRange.Melee, unarmed.CombatRange);
        Assert.Equal(Combat.WeaponCombatProfile.DefaultUnarmedProfile, unarmed.VfxProfile);
    }

    [Fact]
    public void Bag_CanAddBatch_RespectsStackingAndExactRemainingSlots()
    {
        var data = TestGameDataFactory.CreateDefault();
        var extract = data.Items["dragonblood_extract"];
        var weapon = data.Items["itauba_club"];
        var bag = new Bag(capacity: 2);

        // 1 stackable + 1 non-stackable fits into 2 slots.
        Assert.True(bag.CanAddBatch([(extract, 3), (weapon, 1)]));

        // Two non-stackable weapons + one extract need 3 slots, so 2-slot bag rejects.
        Assert.False(bag.CanAddBatch([(extract, 1), (weapon, 1), (weapon, 1)]));

        // Pre-fill 1 slot with 2 extracts (MaxStack = 5): another batch of 2 merges into slot 0 + 1 weapon in slot 1.
        Assert.True(bag.TryAdd(extract, 2));
        Assert.True(bag.CanAddBatch([(extract, 2), (weapon, 1)]));

        // Empty batch is rejected.
        Assert.False(bag.CanAddBatch([]));
    }

    [Fact]
    public void ShopService_TryBuyBatch_IsAtomicAndUpdatesAmberStockAndBag()
    {
        var data = TestGameDataFactory.CreateDefault();
        var wallet = new Wallet(1000);
        var bag = new Bag(capacity: 20);
        var shopState = new ShopState();
        var completed = new HashSet<string>(data.Missions.Keys, StringComparer.Ordinal);
        var events = new EventBus();
        int eventCount = 0;
        events.Subscribe<ShopTransactionCompleted>(_ => eventCount++);

        var batch = new List<(string ItemId, int Quantity)>
        {
            ("dragonblood_extract", 2),
            ("itauba_club", 1),
        };

        var shop = data.Shops["shop_jaguar_village"];
        int expectedCost =
            ShopService.GetUnitBuyPrice(shop.Inventory.Single(e => e.ItemId == "dragonblood_extract"), data.Items["dragonblood_extract"]) * 2 +
            ShopService.GetUnitBuyPrice(shop.Inventory.Single(e => e.ItemId == "itauba_club"), data.Items["itauba_club"]);

        Assert.True(ShopService.TryBuyBatch("shop_jaguar_village", batch, wallet, bag, shopState, completed, "stone_warden", data, events, out var reason));
        Assert.Null(reason);
        Assert.Equal(1000 - expectedCost, wallet.Amber);
        Assert.Equal(2, bag.CountOf("dragonblood_extract"));
        Assert.Equal(1, bag.CountOf("itauba_club"));
        Assert.Equal(2, eventCount);

        // Atomic failure when Amber is insufficient: nothing is mutated.
        var poorWallet = new Wallet(expectedCost - 1);
        var poorBag = new Bag(capacity: 20);
        Assert.False(ShopService.TryBuyBatch("shop_jaguar_village", batch, poorWallet, poorBag, shopState, completed, "stone_warden", data, events, out reason));
        Assert.Equal("insufficient_amber", reason);
        Assert.Equal(expectedCost - 1, poorWallet.Amber);
        Assert.Equal(0, poorBag.CountOf("dragonblood_extract"));
        Assert.Equal(0, poorBag.CountOf("itauba_club"));

        // Atomic failure when Bag has no room for the second item: first item is NOT added and Amber is NOT spent.
        var tightBag = new Bag(capacity: 1);
        var fullWallet = new Wallet(1000);
        Assert.False(ShopService.TryBuyBatch("shop_jaguar_village", batch, fullWallet, tightBag, shopState, completed, "stone_warden", data, events, out reason));
        Assert.Equal("bag_full", reason);
        Assert.Equal(1000, fullWallet.Amber);
        Assert.Equal(0, tightBag.CountOf("dragonblood_extract"));
        Assert.Equal(0, tightBag.CountOf("itauba_club"));
    }
}
