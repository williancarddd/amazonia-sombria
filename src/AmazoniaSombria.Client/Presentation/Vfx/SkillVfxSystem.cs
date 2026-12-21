using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Elemental skill VFX (§4.4, §8.26), driven by the ability events the simulation publishes and drawn from the
/// <c>vfx_five_elements</c> atlas and the <c>skill_vfx_surface</c> shader. Each effect family lives in its own pool
/// (<see cref="SkillTelegraphs"/>, <see cref="SkillZones"/>, <see cref="SkillBolts"/>, <see cref="SkillStrikeMeshes"/>,
/// <see cref="SkillScorches"/>); bubbles, rain, smoke and sparks go to the skill slice of the shared
/// <see cref="ParticleSystem"/>. Colours come from <see cref="ElementVfxPalette"/>, keyed by element and zone tag only.
/// </summary>
public sealed class SkillVfxSystem : IDisposable
{
    private const float LineStrikeDurationSeconds = 0.36f;

    private readonly SkillVfxContext _ctx;
    private readonly ElementVfxPalette _palette;
    private readonly SkillTelegraphs _telegraphs;
    private readonly SkillZones _zones;
    private readonly SkillBolts _bolts;
    private readonly SkillStrikeMeshes _meshes;
    private readonly SkillScorches _scorches;

    public SkillVfxSystem(
        SkillVfxAtlas atlas,
        SkillVfxSurfaceRenderer surface,
        ParticleSystem particles,
        ElementVfxPalette palette,
        Func<float, float, float>? sampleGroundHeight = null)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(particles);
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));

        _ctx = new SkillVfxContext(atlas, surface, particles, sampleGroundHeight, seed: 4049);
        _telegraphs = new SkillTelegraphs(_ctx);
        _zones = new SkillZones(_ctx);
        _bolts = new SkillBolts(_ctx);
        _meshes = new SkillStrikeMeshes(_ctx);
        _scorches = new SkillScorches(_ctx);
    }

    public SkillVfxAtlas Atlas => _ctx.Atlas;

    /// <summary>The atlas loaded: billboards (bolts, flares, skill particles) can be drawn.</summary>
    public bool IsReady => _ctx.Atlas.AtlasTexture is not null;

    /// <summary>
    /// Ground zones, telegraphs and strike meshes can be drawn: the atlas and the surface shader are both there. When
    /// this is false the <see cref="FallbackAreaMarkers"/> show the areas instead (R8-04, R8-06).
    /// </summary>
    public bool CanDrawSurfaces => _ctx.CanDrawSurfaces;

    public void OnTelegraphStarted(AbilityTelegraphStarted e, SkillVfxProfile? profile = null)
    {
        var zoneStyle = _palette.ResolveElementZone(e.ElementId);
        var lineStyle = _palette.ResolveLineStrike(e.ElementId);
        if (profile is not null)
        {
            zoneStyle = profile.ApplyToZoneStyle(zoneStyle);
            lineStyle = profile.ApplyToLineStyle(lineStyle);
        }

        _telegraphs.Spawn(e.Origin, e.TargetPoint, e.Direction, e.RadiusMeters, e.RangeMeters, e.HalfWidthMeters, e.WindupSeconds,
            zoneStyle, lineStyle);
    }

    public void OnZoneSpawned(AbilityZoneSpawned e, SkillVfxProfile? profile = null)
    {
        var style = _palette.ResolveGroundZone(e.ElementId, e.ZoneTag);
        if (profile is not null)
            style = profile.ApplyToZoneStyle(style);
        Vector3 center = _zones.Spawn(e.ZoneId, e.Center, e.RadiusMeters, e.DurationSeconds, style);

        // Arrival collar and an opening burst in the zone's own look.
        _meshes.SpawnShockRing(center + Vector3.Up * SkillVfxContext.RippleAndShockOffsetY,
            e.RadiusMeters * 0.25f, e.RadiusMeters * 1.04f, 1.45f, 0.42f, 1.4f, style.RingDark, style.RingMid, style.SurfaceHot);

        int burstCount = style.Ambient is ZoneAmbient.RainAndBubbles or ZoneAmbient.Gust ? 10 : 6;
        float spinSign = style.RingSpinSpeed < 0f ? -1f : 1f;
        for (int i = 0; i < burstCount; i++)
        {
            Vector3 pt = _ctx.RandomPointInCircle(center, e.RadiusMeters * 0.82f);
            switch (style.Ambient)
            {
                case ZoneAmbient.RainAndBubbles:
                    _ctx.SpawnBubble(pt + Vector3.Up * SkillVfxContext.BubbleOffsetY, style.BubbleColor, _ctx.NextFloat(0.28f, 0.56f), _ctx.NextFloat(0.36f, 0.56f));
                    break;
                case ZoneAmbient.Mist:
                    _ctx.SpawnMistWisp(pt + Vector3.Up * 0.2f, style.SurfaceMid);
                    break;
                case ZoneAmbient.Gust:
                {
                    // The gust arrives as one swirl: streaks thrown round the circle the way the zone turns.
                    Vector3 offset = pt - center;
                    offset.Y = 0f;
                    Vector3 vel = SkillVfxContext.SpinTangent(offset) * (spinSign * _ctx.NextFloat(6.5f, 9.5f)) + Vector3.Up * _ctx.NextFloat(0.3f, 0.9f);
                    _ctx.SpawnWindStreak(pt + Vector3.Up * _ctx.NextFloat(0.2f, 0.8f), vel, style.SurfaceHot, _ctx.NextFloat(0.22f, 0.34f));
                    break;
                }
                default:
                    _ctx.SpawnSpark(pt + Vector3.Up * 0.20f,
                        new Vector3(_ctx.NextFloat(-0.6f, 0.6f), _ctx.NextFloat(1.2f, 2.4f), _ctx.NextFloat(-0.6f, 0.6f)),
                        style.SurfaceHot, style.SurfaceMid, _ctx.NextFloat(0.18f, 0.34f), _ctx.NextFloat(0.38f, 0.65f));
                    break;
            }
        }
    }

    public void OnZoneExpired(AbilityZoneExpired e) => _zones.Expire(e.ZoneId);

    public void OnLineStruck(AbilityLineStruck e, SkillVfxProfile? profile = null)
    {
        if (!IsReady)
            return;

        Vector3 dir = SkillVfxContext.SafeHorizontal(e.Direction);
        Vector3 right = new(-dir.Z, 0f, dir.X);
        float range = MathF.Max(1.0f, e.RangeMeters);
        float halfWidth = MathF.Max(0.4f, e.HalfWidthMeters);
        var style = _palette.ResolveLineStrike(e.ElementId);
        if (profile is not null)
            style = profile.ApplyToLineStyle(style);
        float boltDuration = profile is not null
            ? Math.Clamp(profile.PeakDurationSeconds, 0.28f, 0.72f)
            : LineStrikeDurationSeconds;

        // 1. Main jagged bolt from the caster's hand across the corridor.
        Vector3 boltStart = e.Origin + dir * 0.65f + Vector3.Up * 1.15f;
        Vector3 boltEnd = e.Origin + dir * range + Vector3.Up * 0.45f;
        _bolts.Spawn(boltStart, boltEnd, boltDuration,
            new SkillBolts.BoltLook(0.24f, 0.62f, 1.25f, 0.42f, 11, style.CoreColor, style.InnerHaloColor, style.OuterGlowColor));
        _ctx.SpawnCoreFlash(boltStart, style.CoreColor, style.InnerHaloColor, 1.15f, 0.35f, 0.22f);
        _ctx.SpawnArcFlash(boltStart, style.ForkAccentColor, style.InnerHaloColor, 0.85f, 1.35f, 0.24f);

        // 2. Three forks grounding into the terrain along the corridor.
        ReadOnlySpan<float> forkTs = [0.30f, 0.58f, 0.82f];
        for (int f = 0; f < forkTs.Length; f++)
        {
            float t = forkTs[f];
            float sideSign = (f % 2 == 0) ? 1f : -1f;
            Vector3 branchOrigin = Vector3.Lerp(boltStart, boltEnd, t);
            Vector3 branchEnd = e.Origin
                + dir * MathF.Min(range + 0.6f, range * t + _ctx.NextFloat(0.45f, 1.05f))
                + right * (sideSign * _ctx.NextFloat(1.05f, 1.85f))
                + Vector3.Up * 0.08f;

            _bolts.Spawn(branchOrigin, branchEnd, boltDuration * 0.86f,
                new SkillBolts.BoltLook(0.13f, 0.34f, 0.68f, 0.30f, 6, style.CoreColor, style.InnerHaloColor, style.ForkAccentColor));
            _ctx.SpawnCoreFlash(branchEnd + Vector3.Up * 0.18f, style.ForkAccentColor, style.InnerHaloColor, 0.65f, 0.18f, 0.20f);
            _ctx.EmitRadialSparks(branchEnd + Vector3.Up * 0.14f, 4, style.SparkColor, style.InnerHaloColor, 2.2f, 4.8f);
        }

        // 3. Pillars and collars on every hit point (or the corridor's end on a miss).
        if (e.HitPoints is { Length: > 0 })
        {
            for (int i = 0; i < e.HitPoints.Length; i++)
                SpawnStrikeImpact(e.HitPoints[i], style, pillarHeight: 6.5f, radiusStart: 0.58f, radiusEnd: 0.24f, shockEnd: 1.85f);
        }
        else
        {
            SpawnStrikeImpact(e.Origin + dir * range, style, pillarHeight: 6.2f, radiusStart: 0.54f, radiusEnd: 0.22f, shockEnd: 1.65f);
        }

        // 4. A scorched scar along the whole corridor.
        _scorches.Spawn(e.Origin, dir, range, MathF.Max(0.85f, halfWidth * 1.15f), style);
    }

    public void OnDashStruck(AbilityDashStruck e, SkillVfxProfile? profile = null)
    {
        var style = _palette.ResolveElementZone(e.ElementId);
        if (profile is not null)
            style = profile.ApplyToZoneStyle(style);
        var hitPoints = e.HitPoints ?? [];
        if (hitPoints.Length == 0)
        {
            SpawnDashImpact(e.LandingPoint, e.RadiusMeters, style, profile);
            return;
        }
        for (int i = 0; i < hitPoints.Length; i++)
            SpawnDashImpact(hitPoints[i], e.RadiusMeters, style, profile);
    }

    /// <summary>Spawns a volumetric shock ring (and optional pillar) on a target hit by a profiled skill.</summary>
    public void SpawnProfileTargetAccent(Vector3 hitPos, SkillVfxProfile profile, bool critical)
    {
        if (!CanDrawSurfaces)
            return;

        Color dark = Color.Lerp(Color.Black, profile.TargetImpactAccent, 0.35f);
        float endRadius = critical ? 1.85f : 1.38f;
        float duration = Math.Clamp(profile.TargetImpactDurationSeconds, 0.28f, 0.72f);
        _meshes.SpawnShockRing(hitPos + Vector3.Up * SkillVfxContext.RippleAndShockOffsetY,
            0.22f, endRadius, critical ? 1.85f : 1.45f, duration, profile.SpinSpeed,
            dark, profile.TargetImpactPrimary, profile.CoreColor);

        if (profile.UsePillarOnStrike || profile.TargetImpactPattern == SkillTargetImpactPattern.UpwardSpire)
        {
            _meshes.SpawnPillar(hitPos, critical ? 5.2f : 4.1f, 0.44f, 0.18f,
                dark, profile.TargetImpactPrimary, profile.CoreColor);
        }
    }

    /// <summary>
    /// A strike conducted through a wet zone. The arcs take the triggering skill's element (<paramref name="triggerElementId"/>,
    /// resolved by the caller from the trigger skill), the zone keeps its own colours.
    /// </summary>
    public void OnZoneConducted(AbilityZoneConducted e, string? triggerElementId)
    {
        if (!IsReady)
            return;

        var lineStyle = _palette.ResolveLineStrike(triggerElementId);
        var zoneStyle = _zones.TryConduct(e.ZoneId, out var shown)
            ? shown
            : _palette.ResolveGroundZone(triggerElementId, ElementVfxPalette.WetZoneTag);
        float radius = MathF.Max(0.8f, e.ZoneRadiusMeters);

        // 1. Collar across the whole electrified zone, and a faster gold rim wave.
        _meshes.SpawnShockRing(e.ZoneCenter + Vector3.Up * SkillVfxContext.RippleAndShockOffsetY,
            radius * 0.35f, radius * 1.18f, 2.65f, 0.58f, 3.4f, lineStyle.PillarDark, zoneStyle.ConductHot, zoneStyle.ConductGold);
        _meshes.SpawnShockRing(e.ZoneCenter + Vector3.Up * (SkillVfxContext.RippleAndShockOffsetY + 0.03f),
            radius * 0.18f, radius * 1.05f, 1.85f, 0.40f, -4.2f, lineStyle.OuterGlowColor, lineStyle.InnerHaloColor, zoneStyle.ConductGold);

        // 2. The arc from the entry point into the zone's centre.
        Vector3 entryArcPos = e.EntryPoint + Vector3.Up * 0.35f;
        Vector3 centerArcPos = e.ZoneCenter + Vector3.Up * 0.55f;
        var mainArc = new SkillBolts.BoltLook(0.20f, 0.52f, 1.05f, 0.38f, 8, zoneStyle.ConductHot, lineStyle.InnerHaloColor, zoneStyle.ConductGold);
        _bolts.Spawn(entryArcPos, centerArcPos, 0.44f, mainArc);
        _ctx.SpawnCoreFlash(centerArcPos, zoneStyle.ConductHot, zoneStyle.ConductGold, 1.55f, 0.35f, 0.34f);

        // 3. Chained arcs and pillars on every conducted target, or four rim arcs when nobody stood inside.
        if (e.ConductedTargets is { Length: > 0 })
        {
            var chain = new SkillBolts.BoltLook(0.18f, 0.46f, 0.92f, 0.34f, 7, zoneStyle.ConductHot, lineStyle.InnerHaloColor, zoneStyle.ConductGold);
            var spoke = new SkillBolts.BoltLook(0.12f, 0.30f, 0.60f, 0.28f, 6, zoneStyle.ConductHot, lineStyle.InnerHaloColor, lineStyle.OuterGlowColor);
            Vector3 prev = centerArcPos;
            for (int i = 0; i < e.ConductedTargets.Length; i++)
            {
                Vector3 targetPos = e.ConductedTargets[i];
                Vector3 targetMid = targetPos + Vector3.Up * 0.85f;
                _bolts.Spawn(prev, targetMid, 0.48f, chain);
                if (i > 0)
                    _bolts.Spawn(centerArcPos, targetMid, 0.38f, spoke);
                SpawnStrikeImpact(targetPos, lineStyle, pillarHeight: 5.0f, radiusStart: 0.50f, radiusEnd: 0.20f, shockEnd: 1.45f);
                prev = targetMid;
            }
        }
        else
        {
            var rimArc = new SkillBolts.BoltLook(0.13f, 0.32f, 0.65f, 0.28f, 6, zoneStyle.ConductHot, lineStyle.InnerHaloColor, zoneStyle.ConductGold);
            for (int k = 0; k < 4; k++)
            {
                float ang = k * (MathF.Tau * 0.25f) + _ctx.NextFloat(-0.35f, 0.35f);
                Vector3 rimPt = e.ZoneCenter + new Vector3(MathF.Cos(ang) * radius * 0.86f, 0.25f, MathF.Sin(ang) * radius * 0.86f);
                _bolts.Spawn(centerArcPos, rimPt, 0.38f, rimArc);
            }
        }

        // 4. Sparks and crackling arcs across the whole surface.
        for (int i = 0; i < 24; i++)
        {
            Vector3 pt = _ctx.RandomPointInCircle(e.ZoneCenter, radius * 0.96f) + Vector3.Up * _ctx.NextFloat(0.14f, 0.45f);
            Color startCol = (i % 3 == 0) ? zoneStyle.ConductGold : zoneStyle.ConductHot;
            Color endCol = (i % 2 == 0) ? lineStyle.InnerHaloColor : zoneStyle.ConductGold;
            if (i % 4 == 0)
            {
                _ctx.SpawnArcFlash(pt, startCol, endCol, _ctx.NextFloat(0.45f, 0.85f), _ctx.NextFloat(0.75f, 1.25f), _ctx.NextFloat(0.24f, 0.46f));
            }
            else
            {
                var vel = new Vector3(_ctx.NextFloat(-2.6f, 2.6f), _ctx.NextFloat(2.2f, 5.4f), _ctx.NextFloat(-2.6f, 2.6f));
                _ctx.SpawnSpark(pt, vel, startCol, endCol, _ctx.NextFloat(0.14f, 0.30f), _ctx.NextFloat(0.32f, 0.68f));
            }
        }
    }

    /// <summary>
    /// Telegraphs and zone lifetimes follow simulated time (a hit-stop or modal freezes them with the gameplay they
    /// show); bolts, meshes, scorches and emitters follow the clamped real time (R8-14).
    /// </summary>
    public void Update(float simulatedDt, float realDt)
    {
        _ctx.Advance(realDt);
        _telegraphs.Update(simulatedDt);
        _zones.Update(simulatedDt, realDt, emit: IsReady);
        _bolts.Update(realDt);
        _meshes.Update(realDt);
        _scorches.Update(realDt, emit: IsReady);
    }

    /// <summary>Ground zones, scorch scars and telegraphs (GroundDecals pass).</summary>
    public void DrawShaderGroundPass(TopDownCamera cam)
    {
        if (!CanDrawSurfaces)
            return;
        var mask = _ctx.Atlas.AtlasTexture!;
        var noise = _ctx.Atlas.NoiseTexture;
        _zones.DrawGround(cam, mask, noise);
        _scorches.DrawGround(cam, mask, noise);
        _telegraphs.DrawGround(cam, mask, noise);
    }

    /// <summary>Lightning pillars and shockwave collars (CustomEffects pass).</summary>
    public void DrawShaderVolumetricPass(TopDownCamera cam)
    {
        if (!CanDrawSurfaces)
            return;
        _meshes.DrawVolumetric(cam, _ctx.Atlas.AtlasTexture!, _ctx.Atlas.NoiseTexture);
    }

    /// <summary>Telegraph flares and lightning ribbons (Additive pass). Skill particles are queued by the shared pool.</summary>
    public void QueueAdditiveBillboards(IBillboardSink batch, TopDownCamera cam)
    {
        if (_ctx.Atlas.AtlasTexture is not { } tex)
            return;
        _telegraphs.QueueAdditive(batch, cam, tex);
        _bolts.QueueAdditive(batch, cam, tex);
    }

    public void Clear()
    {
        _telegraphs.Clear();
        _zones.Clear();
        _bolts.Clear();
        _meshes.Clear();
        _scorches.Clear();
    }

    /// <summary>Drops every effect farther than <paramref name="keepRadiusMeters"/> from <paramref name="center"/> (teleport).</summary>
    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        _telegraphs.ClearAwayFrom(center, keepRadiusMeters);
        _zones.ClearAwayFrom(center, keepRadiusMeters);
        _bolts.ClearAwayFrom(center, keepRadiusMeters);
        _meshes.ClearAwayFrom(center, keepRadiusMeters);
        _scorches.ClearAwayFrom(center, keepRadiusMeters);
    }

    public void Dispose()
    {
        _ctx.Surface.Dispose();
        _ctx.Atlas.Dispose();
    }

    private void SpawnDashImpact(Vector3 position, float radiusMeters, in SkillVfxPresets.GroundZoneStyle style, SkillVfxProfile? profile)
    {
        float scale = profile?.ScaleMultiplier ?? 1.0f;
        float endRadius = MathF.Max(1.45f, radiusMeters * 1.35f * scale);
        float duration = profile is not null ? Math.Clamp(profile.PeakDurationSeconds + 0.14f, 0.36f, 0.85f) : 0.52f;
        float spin = profile?.SpinSpeed ?? 2.8f;
        _meshes.SpawnShockRing(position + Vector3.Up * SkillVfxContext.RippleAndShockOffsetY,
            0.28f, endRadius, 1.55f, duration, spin, style.RingDark, style.RingMid, style.RingHot);
        if (profile is { UsePillarOnStrike: true })
            _meshes.SpawnPillar(position, 4.6f * scale, 0.48f, 0.20f, style.RingDark, style.SurfaceMid, style.RingHot);
        _ctx.SpawnCoreFlash(position + Vector3.Up * 0.55f, style.SurfaceHot, style.RingHot, 1.25f * scale, 0.22f, 0.34f);
        _ctx.EmitRadialSparks(position + Vector3.Up * 0.25f, 7, style.RingHot, style.SurfaceMid, 2.2f, 4.6f);
    }

    private void SpawnStrikeImpact(Vector3 position, in SkillVfxPresets.LineStrikeStyle style, float pillarHeight,
        float radiusStart, float radiusEnd, float shockEnd)
    {
        _meshes.SpawnPillar(position, pillarHeight, radiusStart, radiusEnd, style.PillarDark, style.PillarMid, style.PillarHot);
        _meshes.SpawnShockRing(position + Vector3.Up * SkillVfxContext.RippleAndShockOffsetY,
            0.25f, shockEnd, 2.15f, 0.38f, 3.6f, style.PillarDark, style.ShockRingMid, style.ShockRingHot);
        _ctx.SpawnCoreFlash(position + Vector3.Up * 0.55f, style.CoreColor, style.InnerHaloColor, 1.85f, 0.35f, 0.28f);
        _ctx.SpawnArcFlash(position + Vector3.Up * 0.75f, style.ForkAccentColor, style.InnerHaloColor, 1.05f, 1.75f, 0.30f);
        _ctx.EmitRadialSparks(position + Vector3.Up * 0.30f, 8, style.SparkColor, style.InnerHaloColor, 2.8f, 6.2f);
    }
}
