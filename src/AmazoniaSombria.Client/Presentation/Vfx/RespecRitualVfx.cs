using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Procedural;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// HD-2D ritual VFX for the Rito da Muda (respec at the clearing campfire, R-7): expanding ground rings, rising
/// double-helix ember wisps around the protagonist, a warm renewal veil and a fire-wisp stream linking the campfire to
/// the protagonist. Started by <see cref="Feedback.FeedbackDirector"/> on <c>RespecPerformed</c>, which owns the event.
/// </summary>
public sealed class RespecRitualVfx : IDisposable
{
    private const float DurationSeconds = 2.4f;
    private const int HelixWispCount = 24;
    private const int BridgeWispCount = 12;

    private struct RitualBurst
    {
        public Vector3 CampfirePosition;
        public Vector3 PlayerPosition;
        public Color ElementColor;
        public Color WarmGold;
        public float Age;
    }

    private readonly Texture2D _ringTex;
    private readonly List<RitualBurst> _bursts = new(4);

    public RespecRitualVfx(GraphicsDevice device)
    {
        _ringTex = ProceduralTextures.SoftRing(device, 96, innerRadius: 0.64f, outerRadius: 0.96f);
    }

    /// <summary>Starts the ritual between <paramref name="campfirePosition"/> and <paramref name="playerPosition"/> in the element's colour.</summary>
    public void Begin(Vector3 campfirePosition, Vector3 playerPosition, Color elementColor)
    {
        // Blend slightly with warm firelight so darker elements (e.g., dead/stone) still read crisply on dark soil.
        var warmAccent = Color.Lerp(elementColor, new Color(248, 198, 112), 0.32f);
        _bursts.Add(new RitualBurst
        {
            CampfirePosition = campfirePosition,
            PlayerPosition = playerPosition,
            ElementColor = warmAccent,
            WarmGold = new Color(255, 196, 98),
            Age = 0f,
        });
    }

    public void Update(float dt)
    {
        for (int i = _bursts.Count - 1; i >= 0; i--)
        {
            var b = _bursts[i];
            b.Age += dt;
            if (b.Age >= DurationSeconds)
                _bursts.RemoveAt(i);
            else
                _bursts[i] = b;
        }
    }

    /// <summary>Queues expanding ash/ember ritual rings in the GroundDecals pass.</summary>
    public void QueueDecals(IBillboardSink batch, TopDownCamera cam)
    {
        for (int i = 0; i < _bursts.Count; i++)
        {
            var b = _bursts[i];
            float t = Math.Clamp(b.Age / DurationSeconds, 0f, 1f);

            // Primary expanding ring around the protagonist (dark ash base + bright elemental ring for crisp daylight contrast)
            float p1 = EaseOutCubic(t);
            float r1 = MathHelper.Lerp(0.50f, 2.65f, p1);
            float a1 = FadeInOut(t, 0.07f, 0.85f);
            batch.AddGroundDecal(_ringTex, b.PlayerPosition + Vector3.Up * 0.09f, r1 * 1.08f, r1 * 1.08f, new Color(24, 14, 8) * (a1 * 0.55f), cam, rotation: t * 1.4f);
            batch.AddGroundDecal(_ringTex, b.PlayerPosition + Vector3.Up * 0.11f, r1, r1, b.ElementColor * (a1 * 0.92f), cam, rotation: t * 1.4f);

            // Secondary delayed ring echoing the second drum pulse
            if (b.Age > 0.30f)
            {
                float t2 = Math.Clamp((b.Age - 0.30f) / (DurationSeconds - 0.30f), 0f, 1f);
                float r2 = MathHelper.Lerp(0.42f, 2.05f, EaseOutCubic(t2));
                float a2 = FadeInOut(t2, 0.08f, 0.80f);
                batch.AddGroundDecal(_ringTex, b.PlayerPosition + Vector3.Up * 0.12f, r2, r2, b.WarmGold * (a2 * 0.85f), cam, rotation: -t2 * 1.1f);
            }

            // Campfire ground shock ring
            float tFire = Math.Clamp(b.Age / 1.50f, 0f, 1f);
            if (tFire < 1f)
            {
                float rf = MathHelper.Lerp(0.80f, 2.85f, EaseOutCubic(tFire));
                float af = (1f - tFire) * (1f - tFire) * 0.88f;
                batch.AddGroundDecal(_ringTex, b.CampfirePosition + Vector3.Up * 0.10f, rf, rf, b.WarmGold * af, cam, rotation: tFire * 0.9f);
            }
        }
    }

    /// <summary>Queues additive renewal aura, spiraling molt motes, and campfire-to-player wisps.</summary>
    public void QueueAdditive(IBillboardSink batch, Texture2D glowTex, TopDownCamera cam)
    {
        for (int i = 0; i < _bursts.Count; i++)
        {
            var b = _bursts[i];
            float t = Math.Clamp(b.Age / DurationSeconds, 0f, 1f);

            // 1. Warm light pool beneath the protagonist + additive ring highlight
            float auraAlpha = FadeInOut(t, 0.10f, 0.90f) * 0.78f;
            float auraRadius = MathHelper.Lerp(1.10f, 2.25f, MathF.Sin(t * MathF.PI));
            batch.AddGroundDecal(glowTex, b.PlayerPosition + Vector3.Up * 0.08f, auraRadius, auraRadius,
                VfxColor.Light(b.ElementColor, auraAlpha), cam, additive: true);
            batch.AddGroundDecal(_ringTex, b.PlayerPosition + Vector3.Up * 0.12f, MathHelper.Lerp(0.50f, 2.65f, EaseOutCubic(t)),
                MathHelper.Lerp(0.50f, 2.65f, EaseOutCubic(t)), VfxColor.Light(b.WarmGold, FadeInOut(t, 0.07f, 0.85f) * 0.85f), cam, rotation: t * 1.4f, additive: true);

            // 2. Vertical renewal veil hugging the protagonist during the first ~1.7 s
            if (t < 0.75f)
            {
                float vt = t / 0.75f;
                float veilIntensity = FadeInOut(vt, 0.14f, 0.85f) * 0.72f;
                float veilHeight = MathHelper.Lerp(1.4f, 3.1f, EaseOutCubic(vt));
                float veilWidth = MathHelper.Lerp(1.25f, 0.60f, vt);
                var veilCenter = b.PlayerPosition + Vector3.Up * (veilHeight * 0.48f);
                batch.AddBillboard(glowTex, null, veilCenter, veilWidth, veilHeight,
                    VfxColor.Light(b.ElementColor, veilIntensity), cam, additive: true);
                batch.AddBillboard(glowTex, null, veilCenter + Vector3.Up * 0.18f, veilWidth * 0.62f, veilHeight * 0.76f,
                    VfxColor.Light(b.WarmGold, veilIntensity * 0.95f), cam, additive: true);
            }

            // 3. Double-helix spiraling embers rising around the protagonist (shedding old roots / "muda")
            for (int k = 0; k < HelixWispCount; k++)
            {
                float delay = (k / (float)HelixWispCount) * 0.45f;
                float localAge = b.Age - delay;
                float life = DurationSeconds - delay;
                if (localAge <= 0f || life <= 0.05f)
                    continue;

                float u = Math.Clamp(localAge / life, 0f, 1f);
                float strandOffset = (k & 1) == 0 ? 0f : MathF.PI;
                float angle = strandOffset + k * 0.42f + u * MathHelper.TwoPi * 2.0f;
                float radius = MathHelper.Lerp(0.55f, 1.30f, EaseOutCubic(u)) + 0.09f * MathF.Sin(u * 10f + k);
                float height = MathHelper.Lerp(0.15f, 2.75f, u);

                var wispPos = b.PlayerPosition + new Vector3(
                    MathF.Cos(angle) * radius,
                    height,
                    MathF.Sin(angle) * radius);

                float fade = FadeInOut(u, 0.12f, 0.92f);
                float twinkle = 0.78f + 0.22f * MathF.Sin(b.Age * 14f + k * 2.1f);
                float size = MathHelper.Lerp(0.32f, 0.13f, u);
                var col = (k % 3 == 0) ? b.WarmGold : b.ElementColor;
                batch.AddBillboard(glowTex, null, wispPos, size, size, VfxColor.Light(col, fade * twinkle), cam, additive: true);
            }

            // 4. Ember stream arcing from the Fogueira de Pedra to the protagonist during the opening 1.2 s
            if (Vector3.DistanceSquared(b.CampfirePosition, b.PlayerPosition) > 0.25f)
            {
                for (int k = 0; k < BridgeWispCount; k++)
                {
                    float delay = k * 0.055f;
                    float travel = 0.80f;
                    float localAge = b.Age - delay;
                    if (localAge <= 0f || localAge >= travel)
                        continue;

                    float u = localAge / travel;
                    var start = b.CampfirePosition + Vector3.Up * 0.45f;
                    var end = b.PlayerPosition + Vector3.Up * (0.80f + (k % 3) * 0.28f);
                    var pos = Vector3.Lerp(start, end, EaseOutCubic(u));
                    pos.Y += MathF.Sin(u * MathF.PI) * (0.65f + (k % 2) * 0.28f);

                    float side = MathF.Sin(u * MathHelper.TwoPi + k) * 0.22f * MathF.Sin(u * MathF.PI);
                    pos += cam.Right * side;

                    float intensity = MathF.Sin(u * MathF.PI);
                    float size = MathHelper.Lerp(0.28f, 0.14f, u);
                    batch.AddBillboard(glowTex, null, pos, size, size, VfxColor.Light(b.WarmGold, intensity), cam, additive: true);
                }
            }
        }
    }

    public void Clear() => _bursts.Clear();

    public void Dispose() => _ringTex.Dispose();

    private static float EaseOutCubic(float t)
    {
        float inv = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - inv * inv * inv;
    }

    private static float FadeInOut(float t, float fadeInEnd, float fadeOutStart)
    {
        if (t <= 0f || t >= 1f) return 0f;
        if (t < fadeInEnd) return t / fadeInEnd;
        if (t > fadeOutStart) return (1f - t) / MathF.Max(0.001f, 1f - fadeOutStart);
        return 1f;
    }
}
