using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Cooling scorch scars left along a line strike, smoking and sparking for a few seconds.</summary>
internal sealed class SkillScorches
{
    public const float DurationSeconds = 4.50f;

    private const int Capacity = 16;

    private struct Entry
    {
        public bool Alive;
        public Vector3 Origin;
        public Vector3 Direction;
        public float LengthMeters;
        public float HalfWidthMeters;
        public float Age;
        public float SmokeEmitAccum;
        public float SparkEmitAccum;
        public SkillVfxPresets.LineStrikeStyle Style;
    }

    private readonly SkillVfxContext _ctx;
    private readonly Entry[] _entries = new Entry[Capacity];
    private int _cursor;

    public SkillScorches(SkillVfxContext ctx) => _ctx = ctx;

    public void Spawn(Vector3 origin, Vector3 direction, float lengthMeters, float halfWidthMeters, in SkillVfxPresets.LineStrikeStyle style)
    {
        ref var scorch = ref SkillVfxContext.AllocSlot(_entries, ref _cursor);
        scorch = new Entry
        {
            Alive = true,
            Origin = origin,
            Direction = direction,
            LengthMeters = lengthMeters,
            HalfWidthMeters = halfWidthMeters,
            Style = style,
        };
    }

    public void Update(float dt, bool emit)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var s = ref _entries[i];
            if (!s.Alive)
                continue;

            s.Age += dt;
            if (s.Age >= DurationSeconds)
            {
                s.Alive = false;
                continue;
            }
            if (!emit)
                continue;

            Vector3 right = new(-s.Direction.Z, 0f, s.Direction.X);
            if (s.Age < DurationSeconds * 0.78f)
            {
                s.SmokeEmitAccum += dt;
                if (s.SmokeEmitAccum >= 0.24f)
                {
                    s.SmokeEmitAccum -= 0.24f;
                    float along = _ctx.NextFloat(0.10f, 0.92f) * s.LengthMeters;
                    float across = _ctx.NextFloat(-0.45f, 0.45f) * s.HalfWidthMeters;
                    _ctx.SpawnOzoneSmoke(s.Origin + s.Direction * along + right * across + Vector3.Up * 0.14f, s.Style.SmokeColor);
                }
            }

            if (s.Age < 1.85f)
            {
                s.SparkEmitAccum += dt;
                if (s.SparkEmitAccum >= 0.18f)
                {
                    s.SparkEmitAccum -= 0.18f;
                    float along = _ctx.NextFloat(0.08f, 0.95f) * s.LengthMeters;
                    float across = _ctx.NextFloat(-0.55f, 0.55f) * s.HalfWidthMeters;
                    Vector3 pt = s.Origin + s.Direction * along + right * across + Vector3.Up * 0.14f;
                    var vel = new Vector3(_ctx.NextFloat(-0.8f, 0.8f), _ctx.NextFloat(1.4f, 3.0f), _ctx.NextFloat(-0.8f, 0.8f));
                    _ctx.SpawnSpark(pt, vel, s.Style.SparkColor, s.Style.InnerHaloColor, _ctx.NextFloat(0.12f, 0.22f), _ctx.NextFloat(0.28f, 0.50f));
                }
            }
        }
    }

    public void DrawGround(TopDownCamera cam, Texture2D mask, Texture2D? noise)
    {
        float clock = _ctx.Clock;
        for (int i = 0; i < _entries.Length; i++)
        {
            ref readonly var s = ref _entries[i];
            if (!s.Alive)
                continue;

            float t = Math.Clamp(s.Age / DurationSeconds, 0f, 1f);
            float heatT = 1f - Math.Clamp(s.Age / 1.45f, 0f, 1f);
            float fadeT = t > 0.68f ? Math.Clamp((t - 0.68f) / 0.32f, 0f, 1f) : 0f;
            float alpha = (1f - fadeT) * 0.92f;

            Color midCol = Color.Lerp(s.Style.ScorchDark, s.Style.ScorchMid, 0.25f + heatT * 0.75f);
            Color hotCol = Color.Lerp(s.Style.ScorchHot, s.Style.CoreColor, heatT * 0.55f);

            var scorchParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
            {
                MaskTexture = mask,
                NoiseTexture = noise,
                MaskUvRect = _ctx.UvScorchTrail,
                Time = clock + i * 2.1f,
                Dissolve = MathHelper.Lerp(0.05f, 0.90f, fadeT * fadeT),
                EdgeSoftness = 0.11f,
                GlowBoost = 0.35f + heatT * 1.45f,
                ScrollParams = new Vector4(0.04f, 0.01f, -0.03f, 0.02f),
                DistortStrength = 0.020f,
                NoiseScale = 2.6f,
                RimWidth = 0.09f + heatT * 0.10f,
                Additive = false,
                ColorDark = SkillVfxPresets.ToShaderVec4(s.Style.ScorchDark, alpha),
                ColorMid = SkillVfxPresets.ToShaderVec4(midCol, 0.30f + heatT * 0.95f),
                ColorHot = SkillVfxPresets.ToShaderVec4(hotCol, 2.5f + heatT * 5.0f),
            };

            _ctx.Surface.DrawGroundStrip(cam, s.Origin + Vector3.Up * SkillVfxContext.ScorchOffsetY, s.Direction,
                s.LengthMeters, s.HalfWidthMeters, in scorchParams);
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
