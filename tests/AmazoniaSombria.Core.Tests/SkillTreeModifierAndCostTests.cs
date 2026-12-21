using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Progression;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// V61 on the V53 proposal: node point cost (package C), every node hanging from the root (D3) and modifiers that
/// apply only to their target skills while passives stay global (package A).
/// </summary>
public sealed class SkillTreeModifierAndCostTests
{
    private static DifficultyPresetDefinition Normal => TestGameDataFactory.StandardDifficulty;

    private static PlayerProgressionState StoneState(int level, int skillPoints, params string[] unlockedNodes)
    {
        var state = new PlayerProgressionState();
        state.RestoreFromSnapshot("stone_warden", level, 0, 0, skillPoints, -1.0, unlockedNodes);
        return state;
    }

    [Fact]
    public void V61_ApexCostsTwoPoints_OnePointIsNotEnough()
    {
        var data = TestGameDataFactory.CreateDefault();
        var abilities = new AbilitySetComponent();

        var broke = StoneState(14, 0, "stone_lv1_root");
        Assert.False(SkillTreeService.CanUnlockNode(broke, "stone_lv14_left", data, out string? reason));
        Assert.Equal(SkillTreeService.NoSkillPointsReason, reason);

        var onePoint = StoneState(14, 1, "stone_lv1_root");
        Assert.False(SkillTreeService.TryUnlockNode(onePoint, abilities, "stone_lv14_left", data, null, out reason));
        Assert.Equal(SkillTreeService.InsufficientSkillPointsReason, reason);
        Assert.Equal(1, onePoint.UnspentSkillPoints);

        // A 1-point node of a lower Grau is still affordable with that single point.
        Assert.True(SkillTreeService.TryUnlockNode(onePoint, abilities, "stone_lv12_left", data, null, out _));
        Assert.Equal(0, onePoint.UnspentSkillPoints);

        var twoPoints = StoneState(14, 2, "stone_lv1_root");
        Assert.True(SkillTreeService.TryUnlockNode(twoPoints, abilities, "stone_lv14_left", data, null, out _));
        Assert.Equal(0, twoPoints.UnspentSkillPoints);
        Assert.True(abilities.IsUnlocked("ridge_weight"));

        // The other apex is now the other branch of the same Grau, whatever the points (R-6).
        twoPoints.RestoreFromSnapshot("stone_warden", 14, 0, 0, 2, -1.0, twoPoints.UnlockedNodeIds.ToArray());
        Assert.False(SkillTreeService.CanUnlockNode(twoPoints, "stone_lv14_right", data, out reason));
        Assert.Equal("exclusive_tier_already_chosen", reason);
    }

    [Fact]
    public void V61_EveryEvenGradeIsAFreeChoiceUnderTheRoot()
    {
        var data = TestGameDataFactory.CreateDefault();
        var abilities = new AbilitySetComponent();
        var state = StoneState(15, 7, "stone_lv1_root");

        // D3: the Grau 4 right branch no longer requires the Grau 2 right branch.
        Assert.True(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv2_left", data, null, out _));
        Assert.True(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv4_right", data, null, out _));
        Assert.True(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv8_left", data, null, out _));
        Assert.Equal(4, state.UnspentSkillPoints);

        foreach (var node in data.SkillTreeNodes.Values.Where(n => n.BranchSide != "root"))
            Assert.Equal("stone_lv1_root", node.ParentNodeId);

        // Without the root nothing below it opens.
        var rootless = StoneState(15, 7);
        Assert.False(SkillTreeService.CanUnlockNode(rootless, "stone_lv6_left", data, out string? reason));
        Assert.Equal("parent_not_unlocked", reason);
    }

    [Fact]
    public void V61_RitoDaMudaRefundsTheSumOfTheNodeCosts()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var refunds = new List<RespecPerformed>();
        using var sub = events.Subscribe<RespecPerformed>(refunds.Add);
        var stone = data.Classes["stone_warden"];
        var attrs = new AttributesComponent(stone.BaseStrength, stone.BaseDexterity, stone.BaseVitality, stone.BaseSpirit);
        var abilities = new AbilitySetComponent();

        // Root (1) + Grau 2 (1) + Grau 4 (1) + apex (2) = 5 points, plus a saved node id no longer in the content (1).
        var state = StoneState(15, 0, "stone_lv1_root", "stone_lv2_left", "stone_lv4_right", "stone_lv14_left", "removed_node");
        Assert.Equal(6, SkillTreeService.SumUnlockedPointCost(state, data));

        Assert.True(RespecService.TryPerformRespec(state, attrs, abilities, stone, data.Campfires["fogueira_vila"], 10.0, data,
            out _, events: events));

        Assert.Equal(6, state.UnspentSkillPoints);
        Assert.Empty(state.UnlockedNodeIds);
        Assert.Equal(6, Assert.Single(refunds).RefundedSkillPoints);
    }

    [Fact]
    public void V61_ModifierAppliesOnlyToItsTargets_PassivesStayGlobal()
    {
        var data = TestGameDataFactory.CreateDefault();
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), new EventBus());
        var actors = new ActorRegistry();
        var player = CreatePlayer(actors, data, 100f, "basalt_stomp", "ridge_fissure");
        player.Abilities!.Unlock("crushing_stomp"); // modifier: basalt_stomp only, +15% damage
        player.Abilities.Unlock("quick_vein");      // modifier: ridge_fissure / rock_shell, -20% cooldown
        player.Abilities.Unlock("living_basalt");   // passive: every skill, +8% damage

        var stomp = caster.GetPassives(player, "basalt_stomp");
        Assert.Equal(1.15f * 1.08f, stomp.DamageMult, precision: 4);
        Assert.Equal(1f, stomp.CooldownMult, precision: 4);

        var fissure = caster.GetPassives(player, "ridge_fissure");
        Assert.Equal(1.08f, fissure.DamageMult, precision: 4);
        Assert.Equal(0.80f, fissure.CooldownMult, precision: 4);

        // A skill no modifier names gets the passives only (the village gift, an active of another source).
        var gift = caster.GetPassives(player, "gift_stone_wave");
        Assert.Equal(1.08f, gift.DamageMult, precision: 4);
        Assert.Equal(1f, gift.CooldownMult, precision: 4);
    }

    [Fact]
    public void V61_CasterUsesTheModifiersOfTheSkillBeingCast()
    {
        var sapModifier = new SkillDefinition("test_light_stomp", "stone", "Teste", "Teste", "modifier", "skill_tree",
            0f, 0f, 0f, 0f, 0f, 0f,
            """{"target_skill_ids":["basalt_stomp"],"sap_cost_mult":0.50,"cooldown_mult":0.80}""", null, null, null);
        var data = TestGameDataFactory.WithExtraSkills(sapModifier);
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        // 10 Sap: Pisada de Basalto costs 14 × 0.5 = 7 (castable), Fenda da Serra keeps its 18 (not castable).
        var player = CreatePlayer(actors, data, 10f, "basalt_stomp", "ridge_fissure");
        player.Abilities!.Unlock("test_light_stomp");
        Assert.True(caster.CanCast(player, "basalt_stomp"));
        Assert.False(caster.CanCast(player, "ridge_fissure"));

        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));
        Assert.Equal(10f - 7f, player.Sap!.Current, precision: 3);
        Assert.Equal(3.5f * 0.80f, player.Abilities.GetCooldownRemaining("basalt_stomp"), precision: 3);
        // The HUD reads the same numbers: the cost after modifiers and the cooldown length this cast started with.
        Assert.Equal(7f, caster.GetEffectiveSapCost(player, "basalt_stomp"), precision: 3);
        Assert.Equal(18f, caster.GetEffectiveSapCost(player, "ridge_fissure"), precision: 3);
        Assert.Equal(3.5f * 0.80f, player.Abilities.GetCooldownDuration("basalt_stomp"), precision: 3);
        player.Abilities.TickCooldowns(1f);
        Assert.Equal(3.5f * 0.80f, player.Abilities.GetCooldownDuration("basalt_stomp"), precision: 3);
        player.Abilities.TickCooldowns(5f);
        Assert.Equal(0f, player.Abilities.GetCooldownDuration("basalt_stomp"));

        var rich = CreatePlayer(actors, data, 100f, "basalt_stomp", "ridge_fissure");
        rich.Abilities!.Unlock("test_light_stomp");
        Assert.True(caster.TryCast(rich, "ridge_fissure", Vector3.UnitX, actors, combat, Normal, 0.0));
        Assert.Equal(100f - 18f, rich.Sap!.Current, precision: 3);
        Assert.Equal(5f, rich.Abilities.GetCooldownRemaining("ridge_fissure"), precision: 3);
    }

    [Fact]
    public void V61_TickedInstancesUseTheModifiersOfTheirOwnSkill()
    {
        // Pisada de Basalto radius 3.2 m; an enemy 3.9 m away is reached only when an area modifier targets the stomp.
        static bool StompHits(string modifierTarget)
        {
            var modifier = new SkillDefinition("test_wide", "stone", "Teste", "Teste", "modifier", "skill_tree",
                0f, 0f, 0f, 0f, 0f, 0f,
                $$"""{"target_skill_ids":["{{modifierTarget}}"],"bonus_area_mult":1.25}""", null, null, null);
            var data = TestGameDataFactory.WithExtraSkills(modifier);
            var actors = new ActorRegistry();
            var events = new EventBus();
            var combat = new CombatResolver(data, actors, events, new Random(1));
            var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
            var player = CreatePlayer(actors, data, 100f, "basalt_stomp");
            player.Abilities!.Unlock("test_wide");
            var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(3.9f, 0f, 0f)) { Health = new HealthComponent(200f) });

            Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));
            caster.Tick(0.25f, actors, combat, Normal, 0.25);
            return enemy.Health!.Current < 200f;
        }

        Assert.True(StompHits("basalt_stomp"));
        Assert.False(StompHits("ridge_fissure"));
    }

    [Fact]
    public void V61_ModifierTargetsAreRequiredValidatedAndForbiddenOnPassives()
    {
        var registry = AbilityRegistry.CreateDefault();
        static SkillDefinition Effect(string kind, string json) => new("test_effect", "stone", "Teste", "Teste", kind, "skill_tree",
            0f, 0f, 0f, 0f, 0f, 0f, json, null, null, null);

        (string Kind, string Json)[] invalid =
        [
            ("modifier", """{"bonus_area_mult":1.15}"""),                                     // no targets
            ("modifier", """{"target_skill_ids":[],"bonus_area_mult":1.15}"""),              // empty
            ("modifier", """{"target_skill_ids":"basalt_stomp","bonus_area_mult":1.15}"""),  // not an array
            ("modifier", """{"target_skill_ids":["no_such_skill"],"bonus_area_mult":1.15}"""),
            ("modifier", """{"target_skill_ids":["living_basalt"],"bonus_area_mult":1.15}"""), // a passive is no target
            ("modifier", """{"target_skill_ids":["basalt_stomp","basalt_stomp"],"bonus_area_mult":1.15}"""),
            ("passive", """{"target_skill_ids":["basalt_stomp"],"bonus_area_mult":1.15}"""),  // passives are global
        ];
        foreach (var (kind, json) in invalid)
        {
            var data = TestGameDataFactory.WithExtraSkills(Effect(kind, json));
            Assert.Throws<ContentValidationException>(() =>
                SkillEffectCatalog.Build(data, registry, ContentValidationMode.Strict));

            // Release: the broken row is disabled, the rest of the tree keeps working.
            var lenient = SkillEffectCatalog.Build(data, registry, ContentValidationMode.Lenient);
            Assert.Equal(["test_effect"], lenient.DisabledSkillIds);
            Assert.True(lenient.TryGetPassive("deep_stomp", out _));
        }

        var valid = SkillEffectCatalog.Build(TestGameDataFactory.CreateDefault(), registry, ContentValidationMode.Strict);
        Assert.True(valid.TryGetPassive("thick_vein", out var vein));
        Assert.True(vein.IsModifier);
        Assert.Equal(["ridge_fissure", "rock_shell"], vein.TargetSkillIds);
        Assert.True(valid.TryGetPassive("living_basalt", out var passive));
        Assert.False(passive.IsModifier);
        Assert.True(passive.AppliesTo("anything"));
    }

    private static Actor CreatePlayer(ActorRegistry actors, GameDataSet data, float sap, params string[] equippedSkills)
    {
        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(140f),
            Sap = new SapPoolComponent(sap),
            Attributes = new AttributesComponent(10, 4, 8, 4),
            Abilities = new AbilitySetComponent(),
        });
        for (int i = 0; i < equippedSkills.Length; i++)
        {
            player.Abilities!.Unlock(equippedSkills[i]);
            player.Abilities.EquipToSlot(i, equippedSkills[i]);
        }
        return player;
    }
}
