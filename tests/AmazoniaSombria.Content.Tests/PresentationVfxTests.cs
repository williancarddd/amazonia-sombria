using System.Text.Json;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;
using static AmazoniaSombria.Content.Tests.PresentationTestDoubles;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Presentation VFX without a GPU (R8-20): billboard routing and flushing, the shared particle pool and its budgets,
/// zone and telegraph presets per skill, the fallback area markers, the weapon look registry and the D46 fireflies.
/// </summary>
public sealed class PresentationVfxTests
{
    private static readonly string[] ZoneTagKeys = ["zone_tag", "conducts_zone_tag"];

    // ------------------------------------------------------------------ billboards & particle pool (R8-01, R8-08, R8-11)

    [Fact]
    public void FallingLeaves_AreQueuedAsAlphaQuads_SoTheTransparentPassDrawsThem()
    {
        var particles = new ParticleSystem(AllSprites());
        var leaves = new FallingLeavesVfx(particles);
        var canopies = Enumerable.Range(0, 60)
            .Select(i => new WorldBuilder.Canopy(new Vector3(i * 3f, 9f, 0f), 3f, 0f))
            .ToList();

        for (int i = 0; i < 20; i++)
        {
            leaves.Update(0.5f, new WindField(), canopies);
            particles.Update(0.5f, ParticleCategory.Leaves);
        }
        Assert.True(leaves.LiveCount > 0, "no leaf was shed");

        var sink = new RecordingBillboardSink();
        var cam = Camera();
        particles.QueueBillboards(sink, cam);
        particles.QueueAdditiveBillboards(sink, cam);
        Assert.Equal(leaves.LiveCount, sink.Alpha);
        Assert.Equal(0, sink.Additive);

        // The pass that queued them flushes both lists: nothing is left for the next BeginFrame.
        sink.FlushAlpha();
        sink.FlushAdditive();
        Assert.Equal(0, sink.Pending);
    }

    [Fact]
    public void EveryPresentationQueue_LeavesTheBillboardListsEmptyAfterItsPassFlushes()
    {
        var particles = new ParticleSystem(AllSprites());
        particles.EmitHitImpact(Vector3.Zero, Color.Orange, Color.Red, critical: true);
        particles.EmitWaterSplash(Vector3.Zero, hard: true);
        particles.EmitAbilityCast(Vector3.Zero, Vector3.UnitZ, ElementCastRecipe.Seasons);
        var campfires = new CampfireVfx(particles);
        campfires.AddFire(Vector3.Zero);
        campfires.Update(1f, Vector3.Zero);
        var markers = new FallbackAreaMarkers(Color.Orange);
        markers.OnZoneSpawned(new AbilityZoneSpawned(1, default, "s", "seasons", Vector3.Zero, 3f, 5f, ""));

        var sink = new RecordingBillboardSink();
        var cam = Camera();
        var tex = DummyTexture();

        // GroundDecals pass, then flush both lists.
        markers.Queue(sink, tex, cam, null);
        sink.FlushAlpha();
        sink.FlushAdditive();
        // TransparentSorted pass.
        particles.QueueBillboards(sink, cam);
        sink.FlushAlpha();
        sink.FlushAdditive();
        // Additive pass.
        campfires.Queue(sink, tex, cam, nightFactor: 1f);
        particles.QueueAdditiveBillboards(sink, cam);
        Assert.True(sink.Additive > 0);
        sink.FlushAlpha();
        sink.FlushAdditive();

        Assert.Equal(0, sink.Pending); // what BillboardBatch.BeginFrame checks (and reports once)
    }

    [Fact]
    public void ParticleCategories_KeepTheirOwnBudgets()
    {
        var particles = new ParticleSystem(AllSprites());
        var leaf = new Particle { Life = 100f, Sprite = ParticleSprite.Leaf, SizeStart = 0.2f, SizeEnd = 0.2f, AlphaScale = 1f };

        for (int i = 0; i < ParticleSystem.LeavesCapacity + 50; i++)
            particles.Spawn(ParticleCategory.Leaves, leaf);
        for (int i = 0; i < ParticleSystem.CombatCapacity + 50; i++)
            particles.Spawn(ParticleCategory.Combat, leaf);

        // A full leaf slice sheds nothing more; combat overwrites its oldest; neither eats the other.
        Assert.Equal(ParticleSystem.LeavesCapacity, particles.CountAlive(ParticleCategory.Leaves));
        Assert.Equal(ParticleSystem.CombatCapacity, particles.CountAlive(ParticleCategory.Combat));
        Assert.Equal(0, particles.CountAlive(ParticleCategory.Skill));
    }

    [Fact]
    public void Teleport_ClearsEveryParticleExceptAtTheArrival()
    {
        var particles = new ParticleSystem(AllSprites());
        var p = new Particle { Life = 100f, Sprite = ParticleSprite.Puff, AlphaScale = 1f };
        particles.Spawn(ParticleCategory.Combat, p with { Pos = new Vector3(0f, 1f, 0f) });
        particles.Spawn(ParticleCategory.Skill, p with { Pos = new Vector3(80f, 1f, 0f) });
        particles.Spawn(ParticleCategory.Leaves, p with { Pos = new Vector3(0f, 1f, 90f) });
        particles.Spawn(ParticleCategory.Campfire, p with { Pos = new Vector3(2f, 1f, 2f) });

        particles.ClearAwayFrom(Vector3.Zero, keepRadiusMeters: 10f);

        Assert.Equal(1, particles.CountAlive(ParticleCategory.Combat));
        Assert.Equal(0, particles.CountAlive(ParticleCategory.Skill));
        Assert.Equal(0, particles.CountAlive(ParticleCategory.Leaves));
        Assert.Equal(1, particles.CountAlive(ParticleCategory.Campfire));
    }

    [Fact]
    public void RainOnAPuddle_DiesOnTheSurfaceAndLeavesARipple()
    {
        var particles = new ParticleSystem(AllSprites());
        particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = new Vector3(0f, 2f, 0f),
            Vel = new Vector3(0f, -10f, 0f),
            Life = 5f,
            Sprite = ParticleSprite.RainStreak,
            Additive = true,
            AlphaScale = 1f,
            GroundY = 0.1f,
            GroundContact = ParticleGroundContact.Ripple,
            Orientation = ParticleOrientation.VelocityStreak,
        });

        particles.Update(0.3f, ParticleCategory.Skill);

        Assert.Equal(1, particles.CountAlive(ParticleCategory.Skill)); // the drop is gone, its ripple is there
        var sink = new RecordingBillboardSink();
        particles.QueueAdditiveBillboards(sink, Camera());
        Assert.Equal(1, sink.Additive);
    }

    // ------------------------------------------------------------------ campfires (R8-15)

    [Fact]
    public void Campfires_AreCulledByDistanceAndKeepAPerFireSparkBudget()
    {
        var particles = new ParticleSystem(AllSprites());
        var fires = new CampfireVfx(particles);
        fires.AddFire(Vector3.Zero);
        fires.AddFire(new Vector3(6f, 0f, 0f));
        fires.AddFire(new Vector3(500f, 0f, 0f)); // far off screen

        for (int i = 0; i < 120; i++)
        {
            fires.Update(0.1f, Vector3.Zero);
            particles.Update(0.1f, ParticleCategory.Campfire);
        }

        Assert.Equal(2, fires.ActiveFireCount);
        Assert.InRange(particles.CountOwned(0), 1, CampfireVfx.SparkBudgetPerFire);
        Assert.InRange(particles.CountOwned(1), 1, CampfireVfx.SparkBudgetPerFire);
        Assert.Equal(0, particles.CountOwned(2));

        var sink = new RecordingBillboardSink();
        var tex = DummyTexture();
        int perFire = 0;
        var single = new CampfireVfx(new ParticleSystem(AllSprites()));
        single.AddFire(Vector3.Zero);
        single.Update(0.1f, Vector3.Zero);
        single.Queue(sink, tex, Camera(), 1f);
        perFire = sink.Additive;

        sink.FlushAdditive();
        fires.Queue(sink, tex, Camera(), 1f);
        Assert.Equal(perFire * 2, sink.Additive); // the far fire queues no flames either
    }

    [Fact]
    public void RitualSurge_BoostsOnlyTheFireItHappensAt()
    {
        var particles = new ParticleSystem(AllSprites());
        var fires = new CampfireVfx(particles);
        fires.AddFire(Vector3.Zero);
        fires.AddFire(new Vector3(8f, 0f, 0f));

        fires.TriggerSurge(new Vector3(0.5f, 0f, 0f), Color.Gold);
        for (int i = 0; i < 8; i++)
            fires.Update(0.1f, Vector3.Zero);

        Assert.True(particles.CountOwned(0) > particles.CountOwned(1) * 2,
            $"surging fire {particles.CountOwned(0)} vs calm fire {particles.CountOwned(1)}");
        Assert.True(particles.CountOwned(0) <= CampfireVfx.SurgeSparkBudget);
    }

    // ------------------------------------------------------------------ zone / telegraph presets per skill (R8-03)

    [Fact]
    public void EveryGroundZoneSkill_LooksWetOnlyWhenItsZoneTagIsWet()
    {
        var data = GameData();
        var log = new RecordingLog();
        var palette = new ElementVfxPalette(data, log);
        int checkedZones = 0;

        foreach (var skill in data.Skills.Values)
        {
            using var doc = JsonDocument.Parse(skill.EffectJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("behavior", out var behavior) || behavior.GetString() != "ground_zone")
                continue;

            string? tag = root.TryGetProperty("zone_tag", out var t) ? t.GetString() : null;
            var style = palette.ResolveGroundZone(skill.ElementId, tag);
            checkedZones++;

            bool wet = string.Equals(tag, ElementVfxPalette.WetZoneTag, StringComparison.Ordinal);
            bool gust = string.Equals(tag, ElementVfxPalette.GustZoneTag, StringComparison.Ordinal);
            Assert.Equal(wet, style.Ambient == ZoneAmbient.RainAndBubbles);
            Assert.Equal(gust, style.Ambient == ZoneAmbient.Gust);
            if (!wet && !gust && skill.ElementId == "seasons")
                Assert.Equal(ZoneAmbient.Mist, style.Ambient); // Névoa Cega: mist, no puddle
        }

        Assert.True(checkedZones >= 5);
        Assert.Empty(log.Warnings);
    }

    [Fact]
    public void EveryElementAndZoneTagOfTheSeed_HasItsOwnPreset()
    {
        var data = GameData();
        foreach (var elementId in data.Elements.Keys)
            Assert.True(ElementVfxPalette.Styles.ContainsKey(elementId), $"element '{elementId}' has no VFX preset");
        foreach (var elementId in ElementVfxPalette.Styles.Keys)
            Assert.True(data.Elements.ContainsKey(elementId), $"preset for unknown element '{elementId}'");

        var seedTags = data.Skills.Values
            .Select(s => JsonDocument.Parse(s.EffectJson).RootElement)
            .SelectMany(r => ZoneTagKeys.Select(k => r.TryGetProperty(k, out var v) ? v.GetString() : null))
            .Where(t => t is not null)
            .ToHashSet();
        foreach (var tag in seedTags)
            Assert.True(ElementVfxPalette.ZoneTagStyles.ContainsKey(tag!), $"zone_tag '{tag}' has no preset");
    }

    [Fact]
    public void GiftOfTheSeasonsGust_HasItsOwnWhirl_DistinctFromTheMist_AndNoGameplayEffect()
    {
        // V73: the Dádiva das Estações is tagged "gust" and no longer draws as the Névoa Cega.
        var data = GameData();
        var palette = new ElementVfxPalette(data, new RecordingLog());
        string? TagOf(string skillId)
        {
            using var doc = JsonDocument.Parse(data.Skills[skillId].EffectJson);
            return doc.RootElement.TryGetProperty("zone_tag", out var t) ? t.GetString() : null;
        }

        Assert.Equal(ElementVfxPalette.GustZoneTag, TagOf("gift_seasons_gust"));
        Assert.Null(TagOf("blinding_mist"));

        var gust = palette.ResolveGroundZone("seasons", TagOf("gift_seasons_gust"));
        var mist = palette.ResolveGroundZone("seasons", TagOf("blinding_mist"));
        Assert.Equal(ZoneAmbient.Gust, gust.Ambient);
        Assert.Equal(ZoneAmbient.Mist, mist.Ambient);
        Assert.NotEqual(mist.SurfaceMid, gust.SurfaceMid);
        Assert.NotEqual(mist.RingMid, gust.RingMid);
        Assert.True(gust.RingSpinSpeed > mist.RingSpinSpeed && gust.SurfaceSpinSpeed > mist.SurfaceSpinSpeed, "the gust turns faster than the mist");
        Assert.NotEqual(palette.ResolveGroundZone("seasons", ElementVfxPalette.WetZoneTag).SurfaceMaskId, gust.SurfaceMaskId); // no puddle

        // Pale water-green: green and blue above red, and light.
        Assert.True(gust.SurfaceMid.G > gust.SurfaceMid.R && gust.SurfaceMid.G >= gust.SurfaceMid.B);

        // A look only: the one zone rule (conduction) reads "wet", never "gust".
        foreach (var skill in data.Skills.Values)
        {
            using var doc = JsonDocument.Parse(skill.EffectJson);
            if (doc.RootElement.TryGetProperty("conducts_zone_tag", out var conducts))
                Assert.Equal(ElementVfxPalette.WetZoneTag, conducts.GetString());
        }
        var catalog = Core.Abilities.SkillEffectCatalog.Build(data, Core.Abilities.AbilityRegistry.CreateDefault(),
            Core.Definitions.ContentValidationMode.Strict);
        Assert.True(catalog.TryGetActive("gift_seasons_gust", out var cast));
        Assert.Equal(ElementVfxPalette.GustZoneTag, Assert.IsType<Core.Abilities.GroundZoneParameters>(cast.Parameters).ZoneTag);
    }

    [Fact]
    public void GustWhirl_TurnsTheWayTheGroundDiscYawTurns()
    {
        // The gust's streaks, leaves and spray move along SpinTangent; the zone's vortex and rim turn by a growing yaw
        // (Matrix.CreateRotationY in the ground disc), so both must agree on the handedness.
        foreach (var offset in new[] { Vector3.UnitX, Vector3.UnitZ, new Vector3(-2f, 0f, 1f) })
        {
            Vector3 turned = Vector3.Transform(offset, Matrix.CreateRotationY(0.01f));
            Vector3 motion = Vector3.Normalize(turned - offset);
            Vector3 tangent = SkillVfxContext.SpinTangent(offset);
            Assert.True(Vector3.Dot(motion, tangent) > 0.99f, $"offset {offset}: tangent {tangent} vs disc motion {motion}");
        }
    }

    [Fact]
    public void UnknownElement_IsDrawnFromItsColorAndReportedOnce()
    {
        var log = new RecordingLog();
        var palette = new ElementVfxPalette(GameData(), log);

        var first = palette.Resolve("unknown_path");
        var second = palette.Resolve("unknown_path");

        Assert.Equal(first, second);
        Assert.Single(log.Warnings);
        Assert.Equal(ElementCastRecipe.Neutral, first.Cast);
    }

    // ------------------------------------------------------------------ fallback area markers (R8-04)

    [Fact]
    public void FallbackMarkers_UseTheSimulatedRadius_AndNothingWithoutAnArea()
    {
        var markers = new FallbackAreaMarkers(Color.Orange);

        // area_slam telegraph with the passive-boosted radius the simulation published.
        markers.OnTelegraphStarted(new AbilityTelegraphStarted(default, "s", "stone", Vector3.Zero, new Vector3(3f, 0f, 0f),
            Vector3.UnitZ, RadiusMeters: 3.45f, RangeMeters: 6f, HalfWidthMeters: 0f, WindupSeconds: 0.3f));
        Assert.Equal(1, markers.ActiveCount);
        Assert.Equal(3.45f, markers.LargestRadius, 4);

        // A telegraph without radius or width marks nothing.
        markers.OnTelegraphStarted(new AbilityTelegraphStarted(default, "s", "stone", Vector3.Zero, Vector3.Zero,
            Vector3.UnitZ, 0f, 8f, 0f, 0.2f));
        Assert.Equal(1, markers.ActiveCount);

        markers.Update(0.31f);
        Assert.Equal(0, markers.ActiveCount);

        markers.OnZoneSpawned(new AbilityZoneSpawned(7, default, "s", "seasons", Vector3.Zero, 2.5f, 4f, "wet"));
        markers.Update(1f);
        Assert.Equal(1, markers.ActiveCount);
        markers.OnZoneExpired(new AbilityZoneExpired(7, "s", Vector3.Zero, 2.5f));
        markers.Update(0.5f);
        Assert.Equal(0, markers.ActiveCount);
    }

    // ------------------------------------------------------------------ weapon looks (R8-05, R8-13)

    [Fact]
    public void EveryWeaponVfxProfileOfTheSeed_HasALookOfTheRightKind()
    {
        var data = GameData();
        foreach (var item in data.Items.Values)
        {
            if (string.IsNullOrWhiteSpace(item.EffectJson))
                continue;
            using var doc = JsonDocument.Parse(item.EffectJson);
            if (!doc.RootElement.TryGetProperty("vfx_profile", out var vp))
                continue;

            string profileId = vp.GetString()!;
            Assert.True(VfxProfileRegistry.Definitions.TryGetValue(profileId, out var profile), $"vfx_profile '{profileId}' of '{item.Id}' has no look");
            var expected = item.CombatRange == "ranged" ? VfxProfileKind.Ranged : VfxProfileKind.Melee;
            Assert.Equal(expected, profile.Kind);
        }

        foreach (string fallback in new[] { WeaponCombatProfile.DefaultUnarmedProfile, WeaponCombatProfile.DefaultMeleeProfile, WeaponCombatProfile.DefaultRangedProfile })
            Assert.True(VfxProfileRegistry.Definitions.ContainsKey(fallback), $"default profile '{fallback}' has no look");
    }

    [Fact]
    public void UnknownVfxProfile_IsReportedAndDrawnNeutral_NotAsAnotherWeapon()
    {
        var log = new RecordingLog();
        var registry = new VfxProfileRegistry(log);

        var ranged = registry.Resolve("future_sling", VfxProfileKind.Ranged);
        registry.Resolve("future_sling", VfxProfileKind.Ranged);

        Assert.Single(log.Warnings);
        Assert.False(ranged.HeavyProjectile);
        Assert.NotEqual("thorn_dart", ranged.Id);
    }

    [Fact]
    public void MeleeSwings_ReachTheWeaponsRealBasicAttackRange()
    {
        var data = GameData();
        float defaultReach = data.GetConstant("basic_attack_range_m");
        foreach (var item in data.Items.Values.Where(i => i.CombatRange == "melee"))
        {
            var combat = WeaponCombatProfile.Resolve(item, data, defaultReach);
            var look = VfxProfileRegistry.Definitions[combat.VfxProfile];
            float tip = look.DesignReachMeters * VfxProfileRegistry.MeleeScale(look, combat.MeleeRangeMeters);
            Assert.Equal(combat.MeleeRangeMeters, tip, 2);
        }
    }

    // ------------------------------------------------------------------ sheets (R8-06, R8-12)

    [Fact]
    public void ParticleSprites_AreDeclaredByTheShippedSheets()
    {
        string vfx = Path.Combine(FindRepoRoot(), "Content", "Vfx");
        var impact = VfxSpriteSheet.Load(Path.Combine(vfx, "impact_particles_sheet.json"));
        var skill = VfxSpriteSheet.Load(Path.Combine(vfx, "elements_vfx_sheet.json"));

        foreach (string id in ParticleSheets.CellIds.Values)
            Assert.True(impact.TryGetCell(id, out _) || skill.TryGetCell(id, out _), $"no sheet declares '{id}'");
        foreach (string id in ParticleSheets.BubbleFrameIds)
            Assert.True(skill.TryGetCell(id, out _), $"skill sheet lacks '{id}'");
        foreach (string id in new[] { "puddle_mask", "tribal_ring", "vortex_spiral", "ripple_ring", "scorch_trail", "plasma_beam", "lightning_bolt", "lightning_pillar" })
            Assert.True(skill.TryGetCell(id, out _), $"skill sheet lacks '{id}'");
        Assert.Equal(4, skill.Meshes.Count);
    }

    [Fact]
    public void MalformedSheetMetadata_FailsWithAClearError()
    {
        string path = Path.Combine(Path.GetTempPath(), $"w6_sheet_{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ \"cell_width\": 64, \"cell_height\": 64, \"sprites\": [ { \"col\": 1 } ] }");
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() => VfxSpriteSheet.Load(path));
            Assert.Contains("without an id", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ------------------------------------------------------------------ fireflies (R8-16, D46)

    private static FireflySwarm OneColony(out Vector3 center)
    {
        center = new Vector3(0f, 0f, 0f);
        return new FireflySwarm([(Vector2.Zero, 4f, 8)], (_, _) => 0f);
    }

    [Fact]
    public void Fireflies_AreNightOnly()
    {
        Assert.Equal(0f, FireflySwarm.VisibilityAtNight(0f));
        Assert.Equal(0f, FireflySwarm.VisibilityAtNight(FireflySwarm.NightOnsetFactor));
        Assert.Equal(1f, FireflySwarm.VisibilityAtNight(1f));

        var swarm = OneColony(out var center);
        var sink = new RecordingBillboardSink();
        var tex = DummyTexture();

        swarm.Update(0.1f, center, new Vector3(30f, 0f, 30f), Vector3.Zero, 6f, Vector3.Zero, nightFactor: 0f);
        FirefliesVfx.Queue(sink, Camera(), tex, swarm);
        Assert.Equal(0, sink.Pending); // noon: nothing glows

        for (int i = 0; i < 40; i++)
            swarm.Update(0.1f, center, new Vector3(30f, 0f, 30f), Vector3.Zero, 6f, Vector3.Zero, nightFactor: 1f);
        FirefliesVfx.Queue(sink, Camera(), tex, swarm);
        Assert.True(sink.Additive > 0);
        Assert.Equal(0, sink.Alpha);
    }

    [Fact]
    public void Fireflies_StayCalmWhenThePlayerWalks_AndScatterWhenSheRuns()
    {
        const float walk = 6f;
        Assert.False(FireflySwarm.StartlesAtSpeed(walk, walk));
        Assert.False(FireflySwarm.StartlesAtSpeed(0f, walk));
        Assert.True(FireflySwarm.StartlesAtSpeed(walk * 1.45f, walk)); // sprinting ("Correr")

        var walking = OneColony(out var c);
        for (int i = 0; i < 10; i++)
            walking.Update(0.05f, c, c, new Vector3(walk, 0f, 0f), walk, Vector3.Zero, 1f);
        Assert.DoesNotContain(Enumerable.Range(0, walking.FireflyCount), walking.IsStartled);

        var running = OneColony(out c);
        for (int i = 0; i < 10; i++)
            running.Update(0.05f, c, c, new Vector3(walk * 1.45f, 0f, 0f), walk, Vector3.Zero, 1f);
        Assert.Contains(Enumerable.Range(0, running.FireflyCount), running.IsStartled);
    }

    [Fact]
    public void Fireflies_HoverInsideTheD46Band()
    {
        var swarm = OneColony(out var c);
        for (int i = 0; i < 300; i++)
        {
            // Run through the colony for a while, then stand still.
            var vel = i < 100 ? new Vector3(9f, 0f, 0f) : Vector3.Zero;
            var pos = i < 100 ? new Vector3(-3f + i * 0.06f, 0f, 0f) : new Vector3(20f, 0f, 0f);
            swarm.Update(1f / 30f, c, pos, vel, 6f, Vector3.Zero, 1f);
            for (int f = 0; f < swarm.FireflyCount; f++)
            {
                float y = swarm.PositionOf(f).Y;
                Assert.InRange(y, FireflySwarm.MinHoverMeters - 1e-3f, FireflySwarm.MaxFleeHoverMeters + 1e-3f);
            }
        }

        for (int f = 0; f < swarm.FireflyCount; f++)
            Assert.InRange(swarm.PositionOf(f).Y, FireflySwarm.MinHoverMeters - 1e-3f, FireflySwarm.MaxCalmHoverMeters + 0.05f);
    }

    [Fact]
    public void Fireflies_FadeWithDistanceToTheCameraFocus_WithoutPopping()
    {
        Assert.Equal(1f, FireflySwarm.DistanceFade(0f));
        Assert.Equal(1f, FireflySwarm.DistanceFade(FireflySwarm.FadeStartMeters));
        Assert.Equal(0f, FireflySwarm.DistanceFade(FireflySwarm.FadeEndMeters));

        float previous = 1f;
        for (float d = 0f; d <= FireflySwarm.FadeEndMeters + 2f; d += 0.1f)
        {
            float fade = FireflySwarm.DistanceFade(d);
            Assert.True(fade <= previous + 1e-6f, "fade must not grow with distance");
            Assert.True(previous - fade < 0.02f, $"fade jumps at {d:F1} m (popping)");
            previous = fade;
        }

        // Measured from the camera focus: a colony beside the focus is fully visible even with the player far away.
        var swarm = OneColony(out var c);
        swarm.Update(0.1f, focus: c, playerPos: new Vector3(200f, 0f, 0f), Vector3.Zero, 6f, Vector3.Zero, 1f);
        Assert.Equal(1f, swarm.ColonyFade(0));
    }

    [Fact]
    public void FireflySizes_FollowD46()
    {
        Assert.Equal(0.08f, FirefliesVfx.CoreDiameterMeters);
        Assert.Equal(0.26f, FirefliesVfx.HaloDiameterMeters);
        Assert.Equal(3.4f, FireflySwarm.ScareRadiusMeters);
    }

    [Fact]
    public void FireflyHabitatTable_NamesCataloguedProps()
    {
        string root = FindRepoRoot();
        var table = FireflyHabitatTable.Load(Path.Combine(root, "Content", "Rendering", "fireflies.json"));
        var catalog = LoadCatalog(root);

        Assert.NotEmpty(table.PropHabitats);
        foreach (var habitat in table.PropHabitats)
            Assert.True(catalog.ContainsKey(habitat.PropAssetId), $"firefly habitat prop '{habitat.PropAssetId}' is not in GDD_ASSETS.json");
    }
}
