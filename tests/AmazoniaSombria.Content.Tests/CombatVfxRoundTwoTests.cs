using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Content.Tests.PresentationTestDoubles;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Combat presentation without a GPU: the knockback skid (V12), the shield-absorb rule shared with the hurt animations,
/// the Rito das Cinzas arrival flare, the seasons palette split, the shared status overlays and the boss immunity aura
/// (V51), the attack preset table the Totem reads (V24) and the firefly table's failure mode.
/// </summary>
public sealed class CombatVfxRoundTwoTests
{
    private static readonly ActorId Player = new(1, 1);
    private static readonly ActorId Hunter = new(3, 1);

    // ------------------------------------------------------------------ knockback skid (V12) and shield absorb

    [Fact]
    public void KnockbackSkid_FollowsTheRealPush_AndSkipsAPinnedActor()
    {
        var pushed = new KnockbackApplied(Hunter, new Vector3(3f, 0.4f, 0f), new Vector3(1.4f, 0.2f, 0f));
        Assert.True(FeedbackDirector.TryGetSkidPush(pushed, out var push));
        Assert.Equal(new Vector3(1.4f, 0f, 0f), push);

        var pinned = pushed with { Displacement = new Vector3(0.01f, 0f, 0.01f) };
        Assert.False(FeedbackDirector.TryGetSkidPush(pinned, out _));

        // The skid itself is dust in the shared combat pool.
        var particles = new ParticleSystem(AllSprites());
        particles.EmitKnockbackSkid(pushed.Position, push, Color.SandyBrown);
        Assert.True(particles.CountAlive(ParticleCategory.Combat) > 0);
    }

    [Fact]
    public void ShieldAbsorb_IsOneRule_SharedWithTheHurtAnimationsAndTheNumbers()
    {
        var camera = new RecordingCamera();
        var hitStops = new List<float>();
        var feel = new CombatFeel(camera, hitStops.Add, HitStopTuning.FromData(GameData()), () => Player, _ => 1f);
        var soaked = new DamageApplied(Hunter, Player, null, 0f, false, Vector3.Zero, Vector3.UnitX);
        var grazed = soaked with { Amount = 0.3f };

        // Same gate as ActorView / the enemy views (Amount > 0): a graze hurts, a soaked hit does not.
        Assert.False(CombatFeel.HurtsTarget(soaked));
        Assert.True(CombatFeel.HurtsTarget(grazed));

        feel.OnDamage(soaked);
        Assert.Empty(hitStops);
        Assert.Equal(0, camera.Kicks);

        feel.OnDamage(grazed);
        Assert.Single(hitStops);
        Assert.Equal(1, camera.Kicks); // the push kick belongs to the hit, the skid adds none

        // A hit that hurt never shows a "0".
        var text = new FloatingCombatText();
        text.SpawnDamage(Player, Vector3.Zero, grazed.Amount, critical: false, targetIsPlayer: true);
        Assert.Equal("1", text.TextAt(0));
    }

    // ------------------------------------------------------------------ campfire flare at the Rito das Cinzas arrival

    [Fact]
    public void AshRiteArrival_TwoMetresFromTheFire_FlaresThatFire()
    {
        var particles = new ParticleSystem(AllSprites());
        var fires = new CampfireVfx(particles);
        var campfire = new Vector3(10f, 4f, 10f);
        fires.AddFire(campfire);
        fires.AddFire(new Vector3(40f, 4f, 10f));

        // AshRiteService puts the traveller 2 m in front of the fire, on terrain a little higher than the fire's base.
        var arrival = new Vector3(campfire.X, campfire.Y + 0.6f, campfire.Z + 2f);
        Assert.True(CampfireVfx.SurgeMatchRadiusMeters > 2f);
        fires.TriggerSurge(arrival, Color.Gold);
        for (int i = 0; i < 8; i++)
            fires.Update(0.1f, campfire);

        Assert.True(particles.CountOwned(0) > particles.CountOwned(1) * 2,
            $"arrival fire {particles.CountOwned(0)} vs other fire {particles.CountOwned(1)}");
    }

    // ------------------------------------------------------------------ seasons palette

    [Fact]
    public void SeasonsTelegraphsAndDashes_KeepTheElementPalette_MistIsOnlyForUntaggedZones()
    {
        var palette = new ElementVfxPalette(GameData());

        Assert.Equal(ZoneAmbient.Mist, palette.ResolveGroundZone("seasons", zoneTag: null).Ambient);
        Assert.NotEqual(ZoneAmbient.Mist, palette.ResolveElementZone("seasons").Ambient);
        Assert.Equal(ZoneAmbient.RainAndBubbles, palette.ResolveGroundZone("seasons", ElementVfxPalette.WetZoneTag).Ambient);

        // Every other path draws its zones and its telegraphs from one palette.
        foreach (string element in ElementVfxPalette.Styles.Keys.Where(e => e != "seasons"))
            Assert.Equal(palette.ResolveElementZone(element), palette.ResolveGroundZone(element, zoneTag: null));

        // The Totem demo follows the same split: a seasons dash is not drawn in mist colours.
        var dash = TotemVfxStyles.ForSkill(palette, "dash_strike", "seasons", null);
        Assert.Equal(palette.ResolveElementZone("seasons").RingMid, dash.Primary);
    }

    // ------------------------------------------------------------------ status overlays (R8-11/12, V51)

    [Fact]
    public void EveryStatusAnActorCanShow_HasAPaletteEntry()
    {
        foreach (var kind in new[]
                 {
                     StatusEffectKind.Slow, StatusEffectKind.Shocked, StatusEffectKind.Stun, StatusEffectKind.Marked,
                     StatusEffectKind.Shield, StatusEffectKind.Weakened, StatusEffectKind.KnockbackImmune,
                 })
        {
            Assert.True(ElementVfxPalette.StatusStyles.ContainsKey(kind), $"{kind} has no status style");
        }
    }

    [Fact]
    public void StatusParticles_LiveInTheSharedPool()
    {
        var particles = new ParticleSystem(AllSprites());
        var status = new ActorStatusVfx(particles, DummyTexture());
        var slowed = Living(Vector3.Zero);
        slowed.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Slow, 3f, 0.45f, "flood_mire"));
        slowed.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Shocked, 3f, 1f, "storm_crack"));

        for (int i = 0; i < 10; i++)
            status.UpdateForActors(0.1f, [slowed], 1f);

        Assert.True(particles.CountAlive(ParticleCategory.Combat) > 0);
        var sink = new RecordingBillboardSink();
        particles.QueueBillboards(sink, Camera());
        particles.QueueAdditiveBillboards(sink, Camera());
        Assert.True(sink.Alpha > 0 && sink.Additive > 0, "bubbles/smoke (alpha) and sparks (additive) are drawn by the pool");
    }

    [Fact]
    public void KnockbackImmunity_ShowsARootedAura_OnlyDuringTheWindow()
    {
        var particles = new ParticleSystem(AllSprites());
        var status = new ActorStatusVfx(particles, DummyTexture());
        var boss = Living(Vector3.Zero);
        var calm = Living(new Vector3(6f, 0f, 0f));
        var cam = Camera();

        var before = new RecordingBillboardSink();
        status.QueueGroundDecals(before, cam, [boss, calm], 1f);
        status.QueueAdditive(before, cam, [boss, calm], 1f);
        Assert.Equal(0, before.Pending);

        boss.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.KnockbackImmune, 5f, 1f, "knockback_immunity"));
        boss.StatusEffects.Tick(1f, boss.Health, null);
        for (int i = 0; i < 10; i++)
            status.UpdateForActors(0.1f, [boss, calm], 1f);

        var during = new RecordingBillboardSink();
        status.QueueGroundDecals(during, cam, [boss, calm], 1f);
        Assert.True(during.Alpha >= 1, "no rooted ring under the immune boss");
        status.QueueAdditive(during, cam, [boss, calm], 1f);
        Assert.True(during.Additive >= 3, "no glowing aura on the immune boss");
        Assert.True(particles.CountAlive(ParticleCategory.Combat) > 0, "no grit rising off the rooted ring");

        // The aura rises in, holds, and fades over the last moments so the player sees the window closing.
        var effects = new StatusEffectsComponent();
        effects.Add(new ActiveStatusEffect(StatusEffectKind.KnockbackImmune, 5f, 1f));
        Assert.Equal(0f, ActorStatusVfx.ImmuneStrength(effects));
        effects.Tick(1f, null, null);
        Assert.Equal(1f, ActorStatusVfx.ImmuneStrength(effects));
        effects.Tick(3.6f, null, null);
        Assert.InRange(ActorStatusVfx.ImmuneStrength(effects), 0.01f, 0.99f);
        effects.Tick(1f, null, null);
        Assert.Equal(0f, ActorStatusVfx.ImmuneStrength(effects));
    }

    [Fact]
    public void StatusOverlays_AnchorWhereTheActorIsDrawn_NotOneStepAhead()
    {
        // One fixed step moved the actor 0.4 m along X; the frame is drawn a quarter of the way into that step (§6.1).
        var particles = new ParticleSystem(AllSprites());
        var status = new ActorStatusVfx(particles, DummyTexture());
        var cam = Camera();
        var actor = Living(Vector3.Zero);
        actor.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Marked, 5f, 1f, "mark"));
        actor.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Shield, 5f, 1f, "shield"));
        actor.BeginFixedStep();
        actor.Position = new Vector3(0.4f, 0f, 0f);

        Assert.Equal(0.1f, ActorStatusVfx.DrawnAnchor(actor, 0.25f).X, 4);

        var sink = new RecordingBillboardSink();
        status.QueueGroundDecals(sink, cam, [actor], 0.25f);
        status.QueueAdditive(sink, cam, [actor], 0.25f);
        Assert.True(sink.Centers.Count >= 4, "marked ring, shield ring, sigil and shimmer");
        Assert.All(sink.Centers, c => Assert.Equal(0.1f, c.X, 4)); // every overlay is centred over the actor's axis

        // At alpha 1 the overlays sit on the step position, as before.
        var current = new RecordingBillboardSink();
        status.QueueGroundDecals(current, cam, [actor], 1f);
        Assert.All(current.Centers, c => Assert.Equal(0.4f, c.X, 4));
    }

    // ------------------------------------------------------------------ V24: one attack preset table

    [Fact]
    public void TotemWeaponDemo_ReadsTheSamePresetsTheGameDraws()
    {
        foreach (var profile in VfxProfileRegistry.Definitions.Values)
        {
            var preset = AttackVfxPresets.For(profile);
            var totem = TotemVfxStyles.ForWeapon(profile.Id);
            Assert.Equal(preset.Outer, totem.Primary);
            Assert.Equal(preset.Core, totem.Core);
            Assert.Equal(preset.Glow, totem.Glow);
            Assert.Equal(profile.Kind == VfxProfileKind.Ranged, totem.Shape == TotemVfxShape.Projectile);
        }

        // An unknown profile is drawn as bare hands, like the game.
        var unknown = TotemVfxStyles.ForWeapon("no_such_profile");
        Assert.Equal(AttackVfxPresets.Unarmed.Outer, unknown.Primary);
        Assert.Equal(TotemVfxShape.Thrust, unknown.Shape);
        Assert.Equal(unknown, TotemVfxStyles.ForWeapon(null));
    }

    [Fact]
    public void MeleeReach_HasOneFloorInCore()
    {
        var data = ContentTestSupport.LoadSeededGameData();
        var floor = data.GetConstant(Core.Definitions.BalanceKeys.MeleeMinReachMeters);
        var shortProfile = WeaponCombatProfile.Resolve(null, data, 0.2f);
        Assert.Equal(floor, shortProfile.EffectiveMeleeReachMeters);
        Assert.Equal(2.4f, (shortProfile with { MeleeRangeMeters = 2.4f }).EffectiveMeleeReachMeters);
    }

    // ------------------------------------------------------------------ fireflies.json failure mode

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"prop_habitats":[42]}""")]
    [InlineData("""{"prop_habitats":[{"prop_asset_id":7,"radius_m":3,"count":4}]}""")]
    [InlineData("""{"prop_habitats":[{"prop_asset_id":"nature_tree","radius_m":"wide","count":4}]}""")]
    [InlineData("""{"prop_habitats":[{"prop_asset_id":"nature_tree","radius_m":3,"count":"many"}]}""")]
    [InlineData("""{"prop_habitats":""")]
    public void MalformedFireflyTable_FailsOnlyWithInvalidData(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"r2_fireflies_{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        try
        {
            Assert.Throws<InvalidDataException>(() => FireflyHabitatTable.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static Actor Living(Vector3 position)
    {
        var actors = new ActorRegistry();
        return actors.Register(new Actor("boss", Faction.Hostile, position, radiusMeters: 0.8f) { Health = new HealthComponent(400f) });
    }
}
