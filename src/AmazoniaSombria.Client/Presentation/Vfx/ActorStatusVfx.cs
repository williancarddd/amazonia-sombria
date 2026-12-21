using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Status overlays on living actors (Slow, Shocked, Stun, Marked, Weakened, Shield, and a boss's knockback-immunity
/// window, V51), driven purely by <see cref="StatusEffectsComponent"/> without content ids (I-12) or per-frame heap
/// allocations (NFR-3).
/// </summary>
/// <remarks>
/// It owns no pool and no texture (R8-11, R8-12): the drifting bubbles, drips, smoke, sparks and glints live in the
/// combat slice of the shared <see cref="ParticleSystem"/>; the decals and body overlays are drawn from the skill atlas
/// cells looked up by id (<see cref="SkillVfxAtlas.GetSourceRect"/>), or from the shared soft glow when the atlas is
/// missing; the colours are <see cref="ElementVfxPalette.StatusStyles"/>, and additive light and premultiplied colour
/// are built by <see cref="VfxColor"/>.
/// </remarks>
public sealed class ActorStatusVfx
{
    private const float ShockArcStepSeconds = 0.055f;
    private const float WeakenDrainCycleSeconds = 1.15f;
    private const float MinBodyRadiusMeters = 0.35f;

    /// <summary>The rooted aura rises over this long when an immunity window opens, in seconds.</summary>
    public const float ImmuneFadeInSeconds = 0.25f;

    /// <summary>The rooted aura fades over the last seconds of the window, so the player sees it is about to end.</summary>
    public const float ImmuneFadeOutSeconds = 0.8f;

    private readonly ParticleSystem _particles;
    private readonly Texture2D? _atlas;
    private readonly Texture2D _fallback;
    private readonly Rectangle _puddleCell;
    private readonly Rectangle _rippleCell;
    private readonly Rectangle _arcCell;
    private readonly Rectangle _glowCell;
    private readonly Rectangle _rootRingCell;
    private readonly Rectangle[] _bubbleCells = new Rectangle[4];

    private readonly StatusVfxStyle _slow = ElementVfxPalette.ResolveStatus(StatusEffectKind.Slow);
    private readonly StatusVfxStyle _shock = ElementVfxPalette.ResolveStatus(StatusEffectKind.Shocked);
    private readonly StatusVfxStyle _stun = ElementVfxPalette.ResolveStatus(StatusEffectKind.Stun);
    private readonly StatusVfxStyle _marked = ElementVfxPalette.ResolveStatus(StatusEffectKind.Marked);
    private readonly StatusVfxStyle _shield = ElementVfxPalette.ResolveStatus(StatusEffectKind.Shield);
    private readonly StatusVfxStyle _weakened = ElementVfxPalette.ResolveStatus(StatusEffectKind.Weakened);
    private readonly StatusVfxStyle _poisoned = ElementVfxPalette.ResolveStatus(StatusEffectKind.Poisoned);
    private readonly StatusVfxStyle _immune = ElementVfxPalette.ResolveStatus(StatusEffectKind.KnockbackImmune);

    private float _elapsed;

    /// <param name="particles">The shared pool the status particles live in.</param>
    /// <param name="fallbackGlow">Soft glow drawn in place of every atlas cell when the skill atlas is missing.</param>
    /// <param name="atlas">The skill atlas (<c>vfx_five_elements</c>); its cells are looked up by id.</param>
    public ActorStatusVfx(ParticleSystem particles, Texture2D fallbackGlow, SkillVfxAtlas? atlas = null)
    {
        _particles = particles ?? throw new ArgumentNullException(nameof(particles));
        _fallback = fallbackGlow ?? throw new ArgumentNullException(nameof(fallbackGlow));
        _atlas = atlas?.AtlasTexture;
        if (atlas is null || _atlas is null)
            return;

        _puddleCell = atlas.GetSourceRect(ElementVfxPalette.MirePuddleMaskId);
        _rippleCell = atlas.GetSourceRect(ParticleSheets.CellIds[ParticleSprite.WaterRipple]);
        _arcCell = atlas.GetSourceRect(ParticleSheets.CellIds[ParticleSprite.ElectricArc]);
        _glowCell = atlas.GetSourceRect(ParticleSheets.CellIds[ParticleSprite.GlowCore]);
        _rootRingCell = atlas.GetSourceRect(ElementVfxPalette.RootedRingMaskId);
        for (int i = 0; i < _bubbleCells.Length; i++)
            _bubbleCells[i] = atlas.GetSourceRect(ParticleSheets.BubbleFrameIds[i]);
    }

    /// <summary>Advances the overlay animation clock (the particles move with the shared pool).</summary>
    public void Update(float dt)
    {
        if (dt > 0f)
            _elapsed += dt;
    }

    /// <summary>
    /// Advances the clock and emits the status particles of every active living actor, from where the actor is drawn
    /// this frame (<paramref name="interpolationAlpha"/>, §6.1); the emitted particles then live on their own.
    /// </summary>
    public void UpdateForActors(float dt, IReadOnlyList<Actor> actors, float interpolationAlpha)
    {
        Update(dt);
        if (actors is null || dt <= 0f)
            return;

        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (IsShown(actor))
                EmitActorStatusParticles(actor, dt, interpolationAlpha);
        }
    }

    /// <summary>Emits the status-driven particles of one active living actor into the shared pool, at its drawn position.</summary>
    public void EmitActorStatusParticles(Actor actor, float dt, float interpolationAlpha)
    {
        if (dt <= 0f || actor is null || !IsShown(actor))
            return;

        Vector3 at = DrawnAnchor(actor, interpolationAlpha);
        var effects = actor.StatusEffects;
        float radius = BodyRadius(actor);

        if (effects.Has(StatusEffectKind.Slow))
            EmitSlow(at, radius, Math.Clamp(effects.GetMaxMagnitude(StatusEffectKind.Slow), 0.2f, 1f), dt);
        if (effects.Has(StatusEffectKind.Shocked))
            EmitShock(at, radius, dt);
        if (effects.Has(StatusEffectKind.Weakened))
            EmitWeakened(at, radius, dt);
        if (effects.Has(StatusEffectKind.Poisoned))
            EmitPoisoned(at, radius, dt);
        if (effects.Has(StatusEffectKind.Stun))
            EmitStun(at, radius, dt);
        if (ImmuneStrength(effects) is > 0f and var strength)
            EmitRootedDust(at, radius, strength, dt);
    }

    /// <summary>
    /// Alpha-blended status ground decals (mire puddles and ripples, marked rings, poison stains, shield and rooted rings),
    /// under each actor's drawn position (<paramref name="interpolationAlpha"/>, §6.1).
    /// </summary>
    public void QueueGroundDecals(IBillboardSink batch, TopDownCamera cam, IReadOnlyList<Actor> actors, float interpolationAlpha)
    {
        if (batch is null || cam is null || actors is null)
            return;

        Texture2D puddleTex = Sprite(_puddleCell, out var puddleSrc);
        Texture2D rippleTex = Sprite(_rippleCell, out var rippleSrc);
        Texture2D rootTex = Sprite(_rootRingCell, out var rootSrc);

        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (!IsShown(actor))
                continue;

            var effects = actor.StatusEffects;
            float seed = ActorSeed(actor);
            float radius = BodyRadius(actor);
            Vector3 at = DrawnAnchor(actor, interpolationAlpha);

            if (effects.Has(StatusEffectKind.Slow))
            {
                float slowMag = Math.Clamp(effects.GetMaxMagnitude(StatusEffectKind.Slow), 0.2f, 1f);
                float breathe = 0.96f + 0.04f * MathF.Sin(_elapsed * 2.4f + seed);
                float puddleRadius = radius * 1.95f * breathe;
                float puddleAlpha = Math.Clamp(0.54f + slowMag * 0.28f, 0.54f, 0.84f);
                batch.AddGroundDecal(puddleTex, at + Vector3.Up * 0.055f, puddleRadius, puddleRadius,
                    VfxColor.Alpha(_slow.Base, puddleAlpha), cam, rotation: seed + _elapsed * 0.16f, additive: false, src: puddleSrc);

                float ripplePhase = Fraction(_elapsed * 0.85f + seed * 0.37f);
                float rippleRadius = radius * (1.05f + ripplePhase * 1.10f);
                float rippleAlpha = MathF.Sin(ripplePhase * MathF.PI) * 0.72f;
                if (rippleAlpha > 0.02f)
                {
                    batch.AddGroundDecal(rippleTex, at + Vector3.Up * 0.065f, rippleRadius, rippleRadius,
                        VfxColor.Alpha(_slow.Accent, rippleAlpha), cam, rotation: -_elapsed * 0.35f + seed, additive: false, src: rippleSrc);
                }
            }

            if (effects.Has(StatusEffectKind.Marked))
            {
                float pulse = 0.88f + 0.14f * MathF.Sin(_elapsed * 5.2f + seed);
                float markRadius = radius * 1.68f * pulse;
                batch.AddGroundDecal(rippleTex, at + Vector3.Up * 0.075f, markRadius, markRadius,
                    VfxColor.Alpha(_marked.Mid, 0.84f), cam, rotation: _elapsed * 0.95f + seed, additive: false, src: rippleSrc);
            }

            if (effects.Has(StatusEffectKind.Weakened))
            {
                float seep = 0.92f + 0.08f * MathF.Sin(_elapsed * 1.7f + seed);
                float stainRadius = radius * 1.35f * seep;
                batch.AddGroundDecal(puddleTex, at + Vector3.Up * 0.06f, stainRadius, stainRadius,
                    VfxColor.Alpha(_weakened.Base, 0.72f), cam, rotation: -seed - _elapsed * 0.08f, additive: false, src: puddleSrc);
            }

            if (effects.Has(StatusEffectKind.Poisoned))
            {
                float pulse = 0.93f + 0.07f * MathF.Sin(_elapsed * 8f + seed);
                float stainRadius = radius * 1.12f * pulse;
                batch.AddGroundDecal(puddleTex, at + Vector3.Up * 0.062f, stainRadius, stainRadius,
                    VfxColor.Alpha(_poisoned.Base, 0.78f), cam, rotation: seed - _elapsed * 0.22f, additive: false, src: puddleSrc);
                float ripplePhase = Fraction(_elapsed * 1.3f + seed * 0.51f);
                float rippleRadius = radius * (0.72f + ripplePhase * 0.78f);
                float rippleAlpha = MathF.Sin(ripplePhase * MathF.PI) * 0.48f;
                if (rippleAlpha > 0.02f)
                    batch.AddGroundDecal(rippleTex, at + Vector3.Up * 0.07f, rippleRadius, rippleRadius,
                        VfxColor.Alpha(_poisoned.Accent, rippleAlpha), cam, rotation: -seed + _elapsed * 0.3f, additive: false, src: rippleSrc);
            }

            if (effects.Has(StatusEffectKind.Shield))
            {
                float pulse = 0.95f + 0.05f * MathF.Sin(_elapsed * 3.0f + seed);
                float shieldRadius = radius * 2.55f * pulse;
                batch.AddGroundDecal(rippleTex, at + Vector3.Up * 0.09f, shieldRadius, shieldRadius,
                    VfxColor.Alpha(_shield.Mid, 0.56f), cam, rotation: -_elapsed * 0.55f + seed, additive: false, src: rippleSrc);
                batch.AddGroundDecal(rippleTex, at + Vector3.Up * 0.092f, shieldRadius * 0.82f, shieldRadius * 0.82f,
                    VfxColor.Alpha(_shield.Hot, 0.42f), cam, rotation: _elapsed * 0.72f + seed, additive: false, src: rippleSrc);
            }

            if (ImmuneStrength(effects) is > 0f and var strength)
            {
                // Rooted earth: a dark bark-and-stone ring gripping the ground under the boss, barely turning.
                float rootRadius = radius * 2.1f * (0.96f + 0.04f * MathF.Sin(_elapsed * 1.3f + seed));
                batch.AddGroundDecal(rootTex, at + Vector3.Up * 0.07f, rootRadius, rootRadius,
                    VfxColor.Alpha(_immune.Base, 0.88f * strength), cam, rotation: seed + _elapsed * 0.05f, additive: false, src: rootSrc);
                batch.AddGroundDecal(puddleTex, at + Vector3.Up * 0.06f, rootRadius * 0.8f, rootRadius * 0.8f,
                    VfxColor.Alpha(_immune.Mid, 0.45f * strength), cam, rotation: -seed, additive: false, src: puddleSrc);
            }
        }
    }

    /// <summary>
    /// Alpha-blended body overlays for the TransparentSorted pass: the mire bubbles clinging to a slowed actor's shins
    /// (at its drawn position, <paramref name="interpolationAlpha"/>).
    /// </summary>
    public void QueueAlpha(IBillboardSink batch, TopDownCamera cam, IReadOnlyList<Actor> actors, float interpolationAlpha)
    {
        if (batch is null || cam is null || actors is null)
            return;

        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (!IsShown(actor) || !actor.StatusEffects.Has(StatusEffectKind.Slow))
                continue;

            // Shown from the first frame, before any emitted bubble has risen.
            float seed = ActorSeed(actor);
            float radius = BodyRadius(actor);
            Vector3 at = DrawnAnchor(actor, interpolationAlpha);
            for (int b = 0; b < 2; b++)
            {
                float u = Fraction(_elapsed * (1.15f + b * 0.35f) + seed * 0.23f + b * 0.5f);
                float angle = seed * 2.1f + b * 3.14f + _elapsed * 0.7f;
                float dist = radius * (0.62f + 0.25f * b);
                var pos = at + new Vector3(MathF.Cos(angle) * dist, 0.08f + u * 0.48f, MathF.Sin(angle) * dist);
                float alpha = MathF.Sin(u * MathF.PI) * 0.76f;
                float size = (0.14f + 0.09f * u) * (1f + 0.15f * b);
                Texture2D tex = Sprite(_bubbleCells[(i + b) & 3], out var src);
                batch.AddBillboard(tex, src, pos, size, size, VfxColor.Alpha(_slow.Hot, alpha), cam,
                    rotation: angle, flipX: b == 1, additive: false);
            }
        }
    }

    /// <summary>
    /// Additive body overlays (electric arcs, stun stars, marked sigils, poison glow, shield shimmer, rooted aura), on
    /// each actor's drawn position (<paramref name="interpolationAlpha"/>, §6.1).
    /// </summary>
    public void QueueAdditive(IBillboardSink batch, TopDownCamera cam, IReadOnlyList<Actor> actors, float interpolationAlpha)
    {
        if (batch is null || cam is null || actors is null)
            return;

        Texture2D arcTex = Sprite(_arcCell, out var arcSrc);
        Texture2D glowTex = Sprite(_glowCell, out var glowSrc);
        Texture2D rippleTex = Sprite(_rippleCell, out var rippleSrc);
        Texture2D rootTex = Sprite(_rootRingCell, out var rootSrc);

        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (!IsShown(actor))
                continue;

            var effects = actor.StatusEffects;
            float seed = ActorSeed(actor);
            float radius = BodyRadius(actor);
            float bodyScale = Math.Clamp(radius / 0.45f, 0.85f, 1.9f);
            Vector3 at = DrawnAnchor(actor, interpolationAlpha);

            if (effects.Has(StatusEffectKind.Shocked))
                QueueShockArcs(batch, cam, actor, at, seed, radius, bodyScale, arcTex, arcSrc, glowTex, glowSrc);

            if (effects.Has(StatusEffectKind.Stun))
            {
                float orbitRadius = MathF.Max(0.38f, radius * 0.95f);
                float baseAngle = _elapsed * 3.8f + seed;
                for (int s = 0; s < 3; s++)
                {
                    float angle = baseAngle + s * (MathF.Tau / 3f);
                    var starPos = at + new Vector3(
                        MathF.Cos(angle) * orbitRadius, 1.85f + MathF.Sin(angle) * 0.11f, MathF.Sin(angle) * orbitRadius * 0.72f);
                    Color tint = s == 1 ? _stun.Accent : _stun.Mid;
                    float twinkle = 0.78f + 0.22f * MathF.Sin(_elapsed * 11f + s * 2.1f + seed);
                    batch.AddBillboard(glowTex, glowSrc, starPos, 0.28f * twinkle, 0.28f * twinkle,
                        VfxColor.Light(tint, 0.92f * twinkle), cam, rotation: angle, additive: true);
                }
            }

            if (effects.Has(StatusEffectKind.Marked))
            {
                float pulse = 0.82f + 0.18f * MathF.Sin(_elapsed * 6.4f + seed);
                float bob = MathF.Sin(_elapsed * 3.6f + seed) * 0.06f;
                var sigilPos = at + Vector3.Up * (1.95f + bob);
                batch.AddBillboard(glowTex, glowSrc, sigilPos, 0.54f * pulse, 0.54f * pulse,
                    VfxColor.Light(_marked.Mid, 0.78f * pulse), cam, additive: true);
                batch.AddBillboard(glowTex, glowSrc, sigilPos, 0.28f * pulse, 0.28f * pulse,
                    VfxColor.Light(_marked.Hot, 0.95f), cam, additive: true);
            }

            if (effects.Has(StatusEffectKind.Weakened))
            {
                // Poison glowing through the body, pulsing slowly, and rings of strength draining to the ground.
                float seethe = 0.82f + 0.18f * MathF.Sin(_elapsed * 2.6f + seed);
                float coreSize = 0.95f * bodyScale * seethe;
                batch.AddBillboard(glowTex, glowSrc, at + Vector3.Up * 0.95f, coreSize, coreSize * 1.25f,
                    VfxColor.Light(_weakened.Accent, 0.42f * seethe), cam, additive: true);

                for (int r = 0; r < 2; r++)
                {
                    float u = Fraction(_elapsed / WeakenDrainCycleSeconds + seed * 0.19f + r * 0.5f);
                    float fade = MathF.Sin(u * MathF.PI) * 0.90f;
                    if (fade <= 0.02f)
                        continue;
                    float ringRadius = radius * MathHelper.Lerp(1.45f, 0.90f, u) * bodyScale;
                    batch.AddGroundDecal(rippleTex, at + Vector3.Up * MathHelper.Lerp(1.45f, 0.10f, u), ringRadius, ringRadius,
                        VfxColor.Light(r == 0 ? _weakened.Hot : _weakened.Mid, fade), cam, rotation: seed + _elapsed * 0.6f + r,
                        additive: true, src: rippleSrc);
                }
            }

            if (effects.Has(StatusEffectKind.Shield))
            {
                float pulse = 0.94f + 0.06f * MathF.Sin(_elapsed * 3.2f + seed);
                float footRadius = radius * 2.58f * pulse;
                batch.AddGroundDecal(rippleTex, at + Vector3.Up * 0.095f, footRadius, footRadius,
                    VfxColor.Light(_shield.Mid, 0.62f * pulse), cam, rotation: _elapsed * 0.65f + seed, additive: true, src: rippleSrc);

                // Oscillating horizontal energy belt sweeping vertically around the whole body.
                float beltHeight = (0.68f + 0.48f * (0.5f + 0.5f * MathF.Sin(_elapsed * 2.4f + seed))) * bodyScale;
                float beltRadius = radius * 2.38f * pulse;
                batch.AddGroundDecal(rippleTex, at + Vector3.Up * beltHeight, beltRadius, beltRadius,
                    VfxColor.Light(_shield.Hot, 0.48f * pulse), cam, rotation: -_elapsed * 1.15f + seed, additive: true, src: rippleSrc);

                // Full-body protective barrier enveloping the character from feet to head.
                float rimSize = (2.38f + 0.16f * pulse) * bodyScale;
                var bodyCenter = at + Vector3.Up * (0.98f * bodyScale);
                batch.AddBillboard(rippleTex, rippleSrc, bodyCenter, rimSize, rimSize * 1.12f,
                    VfxColor.Light(_shield.Hot, 0.58f * pulse), cam, rotation: -_elapsed * 0.85f + seed, additive: true);
                batch.AddBillboard(rippleTex, rippleSrc, bodyCenter, rimSize * 0.90f, rimSize * 1.02f,
                    VfxColor.Light(_shield.Accent, 0.44f * pulse), cam, rotation: _elapsed * 1.10f + seed * 1.3f, additive: true);
                batch.AddBillboard(glowTex, glowSrc, bodyCenter, rimSize * 0.96f, rimSize * 1.08f,
                    VfxColor.Light(_shield.Mid, 0.30f * pulse), cam, additive: true);
            }

            if (ImmuneStrength(effects) is > 0f and var strength)
                QueueRootedAura(batch, cam, at, seed, radius, bodyScale, strength, rootTex, rootSrc, glowTex, glowSrc);
        }
    }

    /// <summary>Resets the overlay clock (teleport, load). The particles are cleared with the shared pool.</summary>
    public void Clear() => _elapsed = 0f;

    // ------------------------------------------------------------------------------------------- body overlays

    private void QueueShockArcs(IBillboardSink batch, TopDownCamera cam, Actor actor, Vector3 at, float seed, float radius, float bodyScale,
        Texture2D arcTex, Rectangle? arcSrc, Texture2D glowTex, Rectangle? glowSrc)
    {
        int snapTick = (int)MathF.Floor((_elapsed + seed * 0.13f) / ShockArcStepSeconds);
        int actorSalt = actor.Id.Index * 73856093 ^ actor.Id.Generation * 19349663;

        for (int a = 0; a < 3; a++)
        {
            uint h = Hash(snapTick * 17 + a * 31 + actorSalt);
            float angle = Hash01(h) * MathF.Tau;
            float radial = radius * (0.25f + Hash01(h >> 8) * 0.55f);
            float y = 0.55f + Hash01(h >> 16) * 0.80f;
            uint colorPick = (h >> 3) % 3u;
            Color tint = colorPick == 0u ? _shock.Mid : colorPick == 1u ? _shock.Hot : _shock.Accent;
            float intensity = colorPick == 1u ? 0.95f : 0.84f;
            float size = (0.58f + Hash01(h >> 12) * 0.36f) * bodyScale;
            var arcPos = at + new Vector3(MathF.Cos(angle) * radial, y, MathF.Sin(angle) * radial);
            batch.AddBillboard(arcTex, arcSrc, arcPos, size, size, VfxColor.Light(tint, intensity), cam,
                rotation: Hash01(h >> 22) * MathF.Tau, flipX: (h & 1u) != 0u, additive: true);
        }

        // Periodic micro-flashes at the torso sell the sharp electric discharges.
        uint flashHash = Hash(snapTick * 43 + actorSalt);
        if ((flashHash & 1u) != 0u)
            return;
        float flashSize = (0.42f + Hash01(flashHash >> 9) * 0.34f) * bodyScale;
        var flashPos = at + new Vector3(
            (Hash01(flashHash >> 14) - 0.5f) * radius * 0.6f,
            0.72f + Hash01(flashHash >> 20) * 0.52f,
            (Hash01(flashHash >> 25) - 0.5f) * radius * 0.6f);
        batch.AddBillboard(glowTex, glowSrc, flashPos, flashSize, flashSize,
            VfxColor.Light((flashHash & 2u) == 0u ? _shock.Mid : _shock.Hot, 0.78f), cam, additive: true);
    }

    /// <summary>
    /// The knockback-immunity window (V51), readable at a glance: a glowing stone ring locked to the ground, a slow
    /// ember rim pulsing inside it and a dim earthen column around the body, all rising in as the window opens and
    /// fading over its last <see cref="ImmuneFadeOutSeconds"/>.
    /// </summary>
    private void QueueRootedAura(IBillboardSink batch, TopDownCamera cam, Vector3 at, float seed, float radius, float bodyScale,
        float strength, Texture2D rootTex, Rectangle? rootSrc, Texture2D glowTex, Rectangle? glowSrc)
    {
        float pulse = 0.85f + 0.15f * MathF.Sin(_elapsed * 2.2f + seed);
        float rootRadius = radius * 2.1f;
        batch.AddGroundDecal(rootTex, at + Vector3.Up * 0.08f, rootRadius, rootRadius,
            VfxColor.Light(_immune.Hot, 0.38f * pulse * strength), cam, rotation: seed + _elapsed * 0.05f, additive: true, src: rootSrc);
        batch.AddGroundDecal(rootTex, at + Vector3.Up * 0.085f, rootRadius * 0.72f, rootRadius * 0.72f,
            VfxColor.Light(_immune.Accent, 0.55f * pulse * strength), cam, rotation: -seed - _elapsed * 0.12f, additive: true, src: rootSrc);

        float columnWidth = 1.25f * bodyScale;
        batch.AddBillboard(glowTex, glowSrc, at + Vector3.Up * 1.0f, columnWidth, columnWidth * 1.9f,
            VfxColor.Light(_immune.Mid, 0.26f * pulse * strength), cam, additive: true);
    }

    // ------------------------------------------------------------------------------------------- particles

    private void EmitSlow(Vector3 position, float radius, float slowMagnitude, float dt)
    {
        int bubbles = SampleEmissionCount((6.5f + slowMagnitude * 6.0f) * dt);
        for (int n = 0; n < bubbles; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(radius * 0.25f, radius * 1.45f);
            float size = _particles.NextRange(0.14f, 0.25f);
            Color tint = _particles.Rng.Next(2) == 0 ? _slow.Hot : _slow.Mid;
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(0.06f, 0.26f), MathF.Sin(angle) * dist),
                Vel = new Vector3(_particles.NextSigned(0.18f), _particles.NextRange(0.50f, 1.05f), _particles.NextSigned(0.18f)),
                Life = _particles.NextRange(0.42f, 0.80f),
                SizeStart = size * 0.72f,
                SizeEnd = size * 1.14f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(1.4f),
                Gravity = 0.35f,
                Turbulence = 0.25f,
                AlphaScale = 0.85f,
                ColorStart = tint,
                ColorEnd = tint,
                Sprite = ParticleSprite.Bubble,
                Fade = ParticleFade.Bubble,
            });
        }

        int droplets = SampleEmissionCount(5.5f * dt);
        for (int n = 0; n < droplets; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(radius * 0.25f, radius * 0.80f);
            float outSpeed = _particles.NextRange(0.25f, 0.65f);
            float size = _particles.NextRange(0.10f, 0.17f);
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(0.35f, 0.90f), MathF.Sin(angle) * dist),
                Vel = new Vector3(MathF.Cos(angle) * outSpeed, _particles.NextRange(0.15f, 0.55f), MathF.Sin(angle) * outSpeed),
                Life = _particles.NextRange(0.32f, 0.54f),
                SizeStart = size,
                SizeEnd = size * 0.65f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(2.0f),
                Gravity = 3.6f,
                AlphaScale = 0.82f,
                ColorStart = _slow.Mid,
                ColorEnd = _slow.Mid,
                Sprite = ParticleSprite.Bubble,
                Fade = ParticleFade.Quadratic,
            });
        }
    }

    private void EmitShock(Vector3 position, float radius, float dt)
    {
        int smoke = SampleEmissionCount(7.0f * dt);
        for (int n = 0; n < smoke; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(0.05f, radius * 0.65f);
            float size = _particles.NextRange(0.34f, 0.56f);
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(0.85f, 1.38f), MathF.Sin(angle) * dist),
                Vel = new Vector3(_particles.NextSigned(0.24f), _particles.NextRange(0.70f, 1.25f), _particles.NextSigned(0.24f)),
                Life = _particles.NextRange(0.55f, 0.95f),
                SizeStart = size * 0.75f,
                SizeEnd = size * 1.6f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(0.9f),
                Gravity = -0.15f,
                Drag = 1.6f,
                AlphaScale = 0.5f,
                ColorStart = _shock.Base,
                ColorEnd = _shock.Base,
                Sprite = ParticleSprite.OzoneSmoke,
                Fade = ParticleFade.Smoke,
            });
        }

        int sparks = SampleEmissionCount(18.0f * dt);
        for (int n = 0; n < sparks; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(radius * 0.20f, radius * 0.95f);
            int tone = _particles.Rng.Next(3);
            Color tint = tone == 0 ? _shock.Mid : tone == 1 ? _shock.Hot : _shock.Accent;
            float size = _particles.NextRange(0.13f, 0.26f);
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(0.45f, 1.42f), MathF.Sin(angle) * dist),
                Vel = new Vector3(_particles.NextSigned(1.75f), _particles.NextRange(0.25f, 1.65f), _particles.NextSigned(1.75f)),
                Life = _particles.NextRange(0.14f, 0.28f),
                SizeStart = size * 1.15f,
                SizeEnd = size * 0.6f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(6.0f),
                Gravity = 2.4f,
                AlphaScale = 0.95f,
                ColorStart = tint,
                ColorEnd = tint,
                Sprite = _particles.Rng.Next(2) == 0 ? ParticleSprite.ElectricArc : ParticleSprite.GlowCore,
                Additive = true,
                Fade = ParticleFade.Linear,
                ColorMode = ParticleColorMode.Light,
            });
        }
    }

    private void EmitWeakened(Vector3 position, float radius, float dt)
    {
        int drips = SampleEmissionCount(11.0f * dt);
        for (int n = 0; n < drips; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(radius * 0.30f, radius * 0.85f);
            float size = _particles.NextRange(0.14f, 0.21f);
            Color tint = _particles.Rng.Next(3) == 0 ? _weakened.Hot : _weakened.Mid;
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(0.95f, 1.45f), MathF.Sin(angle) * dist),
                Vel = new Vector3(MathF.Cos(angle) * 0.08f, _particles.NextRange(-0.35f, -0.05f), MathF.Sin(angle) * 0.08f),
                Life = _particles.NextRange(0.45f, 0.70f),
                SizeStart = size * 0.85f,
                SizeEnd = size * 1.15f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(1.0f),
                Gravity = 4.2f,
                AlphaScale = 0.86f,
                ColorStart = tint,
                ColorEnd = tint,
                Sprite = ParticleSprite.Bubble,
                Fade = ParticleFade.Linear,
            });
        }
    }

    private void EmitPoisoned(Vector3 position, float radius, float dt)
    {
        int motes = SampleEmissionCount(8.0f * dt);
        for (int n = 0; n < motes; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(radius * 0.25f, radius * 0.8f);
            float size = _particles.NextRange(0.10f, 0.17f);
            Color tint = _particles.Rng.Next(3) == 0 ? _poisoned.Hot : _poisoned.Mid;
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(0.18f, 0.55f), MathF.Sin(angle) * dist),
                Vel = new Vector3(MathF.Cos(angle) * 0.06f, _particles.NextRange(0.12f, 0.3f), MathF.Sin(angle) * 0.06f),
                Life = _particles.NextRange(0.28f, 0.48f),
                SizeStart = size,
                SizeEnd = size * 0.35f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(1.4f),
                AlphaScale = 0.82f,
                ColorStart = tint,
                ColorEnd = tint,
                Sprite = ParticleSprite.GlowCore,
                Fade = ParticleFade.Smoke,
                ColorMode = ParticleColorMode.Light,
            });
        }
    }

    private void EmitStun(Vector3 position, float radius, float dt)
    {
        int glints = SampleEmissionCount(5.0f * dt);
        for (int n = 0; n < glints; n++)
        {
            float angle = _particles.NextAngle();
            float dist = _particles.NextRange(radius * 0.35f, radius * 0.95f);
            float size = _particles.NextRange(0.13f, 0.22f) * 0.9f;
            Color tint = _particles.Rng.Next(2) == 0 ? _stun.Mid : _stun.Accent;
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, _particles.NextRange(1.70f, 2.02f), MathF.Sin(angle) * dist),
                Vel = new Vector3(_particles.NextSigned(0.28f), _particles.NextRange(0.12f, 0.38f), _particles.NextSigned(0.28f)),
                Life = _particles.NextRange(0.38f, 0.72f),
                SizeStart = size,
                SizeEnd = size,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(2.4f),
                AlphaScale = 0.88f,
                ColorStart = tint,
                ColorEnd = tint,
                Sprite = ParticleSprite.GlowCore,
                Additive = true,
                Fade = ParticleFade.Smoke,
                ColorMode = ParticleColorMode.Light,
            });
        }
    }

    /// <summary>Grit and splinters rising slowly off the rooted ring while the immunity window lasts.</summary>
    private void EmitRootedDust(Vector3 position, float radius, float strength, float dt)
    {
        int motes = SampleEmissionCount(9.0f * strength * dt);
        for (int n = 0; n < motes; n++)
        {
            float angle = _particles.NextAngle();
            float dist = radius * _particles.NextRange(1.5f, 2.0f);
            float size = _particles.NextRange(0.10f, 0.18f);
            Color tint = _particles.Rng.Next(3) == 0 ? _immune.Accent : _immune.Mid;
            _particles.Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + new Vector3(MathF.Cos(angle) * dist, 0.08f, MathF.Sin(angle) * dist),
                Vel = new Vector3(-MathF.Cos(angle) * 0.12f, _particles.NextRange(0.55f, 1.1f), -MathF.Sin(angle) * 0.12f),
                Life = _particles.NextRange(0.6f, 1.0f),
                SizeStart = size,
                SizeEnd = size * 0.55f,
                Rotation = _particles.NextAngle(),
                Spin = _particles.NextSigned(3.0f),
                Gravity = -0.2f,
                Drag = 0.8f,
                AlphaScale = 0.9f,
                ColorStart = tint,
                ColorEnd = _immune.Base,
                Sprite = ParticleSprite.Shard,
                Fade = ParticleFade.Standard,
            });
        }
    }

    // ------------------------------------------------------------------------------------------- helpers

    /// <summary>
    /// How strongly the knockback-immunity window shows, in [0, 1]: rising over <see cref="ImmuneFadeInSeconds"/> and
    /// fading over the last <see cref="ImmuneFadeOutSeconds"/>; 0 when the actor is not immune.
    /// </summary>
    internal static float ImmuneStrength(StatusEffectsComponent effects)
    {
        float strength = 0f;
        var active = effects.Active;
        for (int i = 0; i < active.Count; i++)
        {
            var fx = active[i];
            if (fx.Kind != StatusEffectKind.KnockbackImmune || fx.RemainingSeconds <= 0f)
                continue;
            float elapsed = fx.TotalDurationSeconds - fx.RemainingSeconds;
            float rise = Math.Clamp(elapsed / ImmuneFadeInSeconds, 0f, 1f);
            float fall = Math.Clamp(fx.RemainingSeconds / ImmuneFadeOutSeconds, 0f, 1f);
            strength = MathF.Max(strength, MathF.Min(rise, fall));
        }
        return strength;
    }

    /// <summary>
    /// Where an actor's overlays anchor this frame: its drawn position between the last two steps (§6.1), never the raw
    /// step position, so decals, sigils and motes stay on the sprite instead of running one step ahead of it.
    /// </summary>
    internal static Vector3 DrawnAnchor(Actor actor, float interpolationAlpha) => actor.GetInterpolatedPosition(interpolationAlpha);

    private static bool IsShown(Actor actor) =>
        actor.IsActive && actor.Health is { IsAlive: true } && actor.StatusEffects.Active.Count > 0;

    private static float BodyRadius(Actor actor) => MathF.Max(MinBodyRadiusMeters, actor.RadiusMeters);

    private Texture2D Sprite(Rectangle cell, out Rectangle? src)
    {
        if (_atlas is not null)
        {
            src = cell;
            return _atlas;
        }
        src = null;
        return _fallback;
    }

    private int SampleEmissionCount(float expected)
    {
        if (expected <= 0f)
            return 0;
        int whole = (int)expected;
        if (_particles.Rng.NextSingle() < expected - whole)
            whole++;
        return whole;
    }

    private static float ActorSeed(Actor actor) =>
        actor.Id.Index * 1.731f + actor.Id.Generation * 0.617f;

    private static float Fraction(float value) => value - MathF.Floor(value);

    private static uint Hash(int x)
    {
        unchecked
        {
            uint u = (uint)x;
            u ^= u >> 16;
            u *= 0x7feb352du;
            u ^= u >> 15;
            u *= 0x846ca68bu;
            u ^= u >> 16;
            return u;
        }
    }

    private static float Hash01(uint h) => (h & 0xFFFFu) * (1f / 65535f);
}
