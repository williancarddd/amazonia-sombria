using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Skill windup telegraphs: a Marajoara ring and ripple for areas, a crackling plasma lane for line strikes, and a
/// converging flare at the caster's hand. They age on simulated time, so a hit-stop holds the telegraph exactly as
/// long as it holds the windup it announces (R8-14).
/// </summary>
internal sealed class SkillTelegraphs
{
    private const int Capacity = 16;

    private struct Entry
    {
        public bool Alive;
        public bool IsLine;
        public Vector3 Origin;
        public Vector3 TargetPoint;
        public Vector3 Direction;
        public float RadiusMeters;
        public float RangeMeters;
        public float HalfWidthMeters;
        public float Age;
        public float Duration;
        public SkillVfxPresets.GroundZoneStyle ZoneStyle;
        public SkillVfxPresets.LineStrikeStyle LineStyle;
    }

    private readonly SkillVfxContext _ctx;
    private readonly Entry[] _entries = new Entry[Capacity];
    private int _cursor;

    public SkillTelegraphs(SkillVfxContext ctx) => _ctx = ctx;

    public void Spawn(
        Vector3 origin,
        Vector3 targetPoint,
        Vector3 direction,
        float radiusMeters,
        float rangeMeters,
        float halfWidthMeters,
        float windupSeconds,
        in SkillVfxPresets.GroundZoneStyle zoneStyle,
        in SkillVfxPresets.LineStrikeStyle lineStyle)
    {
        origin.Y = _ctx.GroundY(origin.X, origin.Z, origin.Y);
        targetPoint.Y = _ctx.GroundY(targetPoint.X, targetPoint.Z, targetPoint.Y);

        ref var entry = ref SkillVfxContext.AllocSlot(_entries, ref _cursor);
        entry = new Entry
        {
            Alive = true,
            IsLine = halfWidthMeters > 0.01f && radiusMeters <= 0.01f,
            Origin = origin,
            TargetPoint = targetPoint,
            Direction = SkillVfxContext.SafeHorizontal(direction),
            RadiusMeters = MathF.Max(0.5f, radiusMeters),
            RangeMeters = MathF.Max(1.0f, rangeMeters),
            HalfWidthMeters = MathF.Max(0.35f, halfWidthMeters),
            Duration = MathF.Max(0.08f, windupSeconds),
            ZoneStyle = zoneStyle,
            LineStyle = lineStyle,
        };
    }

    /// <summary>Ages the telegraphs by <paramref name="simulatedDt"/> (zero during a hit-stop or a modal).</summary>
    public void Update(float simulatedDt)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var t = ref _entries[i];
            if (!t.Alive)
                continue;
            t.Age += simulatedDt;
            if (t.Age >= t.Duration)
                t.Alive = false;
        }
    }

    public void DrawGround(TopDownCamera cam, Texture2D mask, Texture2D? noise)
    {
        float clock = _ctx.Clock;
        for (int i = 0; i < _entries.Length; i++)
        {
            ref readonly var tg = ref _entries[i];
            if (!tg.Alive)
                continue;

            float t = Math.Clamp(tg.Age / tg.Duration, 0f, 1f);
            float pulse = 0.75f + 0.25f * MathF.Sin(clock * 16f);

            if (!tg.IsLine)
            {
                float ringRadius = tg.RadiusMeters * MathHelper.Lerp(0.62f, 1.02f, t);
                var ringParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
                {
                    MaskTexture = mask,
                    NoiseTexture = noise,
                    MaskUvRect = _ctx.UvTribalRing,
                    Time = clock,
                    Dissolve = MathHelper.Lerp(0.35f, 0.04f, t),
                    EdgeSoftness = 0.08f,
                    GlowBoost = 1.05f + t * 0.85f,
                    ScrollParams = new Vector4(0.22f, -0.18f, -0.16f, 0.24f),
                    DistortStrength = 0.025f,
                    NoiseScale = 2.0f,
                    RimWidth = 0.10f,
                    Additive = true,
                    ColorDark = SkillVfxPresets.ToShaderVec4(tg.ZoneStyle.RingDark, (0.55f + 0.40f * t) * pulse),
                    ColorMid = SkillVfxPresets.ToShaderVec4(tg.ZoneStyle.RingMid, 0.85f),
                    ColorHot = SkillVfxPresets.ToShaderVec4(tg.ZoneStyle.RingHot, 6.0f),
                };
                _ctx.Surface.DrawGroundDisc(cam, tg.TargetPoint + Vector3.Up * SkillVfxContext.TelegraphOffsetY,
                    ringRadius, tg.Age * 1.4f, in ringParams);

                float rippleRadius = tg.RadiusMeters * MathHelper.Lerp(0.25f, 1.00f, t);
                var rippleParams = ringParams;
                rippleParams.MaskUvRect = _ctx.UvRippleRing;
                rippleParams.ColorDark = SkillVfxPresets.ToShaderVec4(tg.ZoneStyle.SurfaceMid, 0.45f + 0.45f * t);
                _ctx.Surface.DrawGroundDisc(cam, tg.TargetPoint + Vector3.Up * (SkillVfxContext.TelegraphOffsetY + 0.01f),
                    rippleRadius, -tg.Age * 0.8f, in rippleParams);
            }
            else
            {
                float width = tg.HalfWidthMeters * MathHelper.Lerp(0.42f, 0.92f, t);
                var stripParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
                {
                    MaskTexture = mask,
                    NoiseTexture = noise,
                    MaskUvRect = _ctx.UvPlasmaBeam,
                    Time = clock,
                    Dissolve = MathHelper.Lerp(0.32f, 0.04f, t),
                    EdgeSoftness = 0.10f,
                    GlowBoost = 1.25f + t * 0.95f,
                    ScrollParams = new Vector4(-2.8f, 0.18f, -1.9f, -0.22f),
                    DistortStrength = 0.060f,
                    NoiseScale = 2.4f,
                    RimWidth = 0.12f,
                    Additive = true,
                    ColorDark = SkillVfxPresets.ToShaderVec4(tg.LineStyle.OuterGlowColor, (0.52f + 0.44f * t) * pulse),
                    ColorMid = SkillVfxPresets.ToShaderVec4(tg.LineStyle.TelegraphMid, 1.05f),
                    ColorHot = SkillVfxPresets.ToShaderVec4(tg.LineStyle.TelegraphHot, 8.0f),
                };
                _ctx.Surface.DrawGroundStrip(cam, tg.Origin + Vector3.Up * SkillVfxContext.TelegraphOffsetY,
                    tg.Direction, tg.RangeMeters, width, in stripParams);
            }
        }
    }

    /// <summary>Converging flare at the caster's hand while a line strike winds up.</summary>
    public void QueueAdditive(IBillboardSink batch, TopDownCamera cam, Texture2D tex)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref readonly var tg = ref _entries[i];
            if (!tg.Alive || !tg.IsLine)
                continue;

            float t = Math.Clamp(tg.Age / tg.Duration, 0f, 1f);
            Vector3 staffPos = tg.Origin + tg.Direction * 0.70f + Vector3.Up * 1.15f;
            float flareSize = MathHelper.Lerp(0.95f, 0.34f, t);
            float alpha = 0.45f + 0.55f * t;

            batch.AddBillboard(tex, _ctx.RectGlowCore, staffPos, flareSize * 1.45f, flareSize * 1.45f,
                tg.LineStyle.TelegraphMid * (alpha * 0.70f), cam, rotation: tg.Age * 6.5f, additive: true);
            batch.AddBillboard(tex, _ctx.RectGlowCore, staffPos, flareSize, flareSize,
                tg.LineStyle.TelegraphHot * alpha, cam, rotation: -tg.Age * 9.0f, additive: true);
            batch.AddBillboard(tex, _ctx.RectElectricArc, staffPos, flareSize * 1.15f, flareSize * 1.15f,
                tg.LineStyle.ForkAccentColor * (alpha * 0.75f), cam, rotation: tg.Age * 13.0f, additive: true);
        }
    }

    public void Clear() => Array.Clear(_entries);

    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Alive && Vector3.DistanceSquared(_entries[i].Origin, center) > keepRadiusMeters * keepRadiusMeters)
                _entries[i].Alive = false;
        }
    }
}
