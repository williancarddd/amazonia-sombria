using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Light drifting mist at steep waterfall cascades and plunge pools (derived from <see cref="RiverLayout"/> drops).
/// Uses a fixed puff pool with zero per-frame allocations and culls emitters beyond <see cref="CullRadiusMeters"/>.
/// </summary>
public sealed class WaterfallMistVfx
{
    public const float CullRadiusMeters = 56f;
    private const float SteepSlopeThreshold = 0.14f;
    private const int MaxPuffs = 96;
    private const float SpawnIntervalSeconds = 0.10f;

    private static readonly Color MistTint = new(216, 232, 238);

    private readonly record struct MistEmitter(Vector3 Position, Vector2 FlowDir, float WidthMeters);

    private struct MistPuff
    {
        public bool Active;
        public Vector3 Position;
        public Vector3 Velocity;
        public float Age;
        public float Lifetime;
        public float StartSize;
        public float EndSize;
        public float PeakAlpha;
    }

    private readonly List<MistEmitter> _emitters = [];
    private readonly MistPuff[] _puffs = new MistPuff[MaxPuffs];
    private readonly Random _rng = new(19);
    private Vector3 _focus;
    private float _spawnAccum;
    private int _nextSlot;

    public void SetRivers(IReadOnlyList<RiverLayout> rivers)
    {
        ArgumentNullException.ThrowIfNull(rivers);
        _emitters.Clear();
        Array.Clear(_puffs);
        _spawnAccum = 0f;

        for (int r = 0; r < rivers.Count; r++)
        {
            var pts = rivers[r].Points;
            for (int s = 0; s + 1 < pts.Count; s++)
            {
                var a = pts[s];
                var b = pts[s + 1];
                Vector2 delta = b.Position - a.Position;
                float dist = delta.Length();
                if (dist < 0.1f)
                    continue;

                float slope = (a.SurfaceY - b.SurfaceY) / dist;
                if (slope < SteepSlopeThreshold)
                    continue;

                Vector2 dir = delta / dist;
                // Emitters along the cascade and at the plunge base.
                int steps = Math.Clamp((int)(dist / 8f), 1, 4);
                for (int k = 1; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    Vector2 p = Vector2.Lerp(a.Position, b.Position, t);
                    float y = MathHelper.Lerp(a.SurfaceY, b.SurfaceY, t);
                    float w = MathHelper.Lerp(a.WidthMeters, b.WidthMeters, t);
                    _emitters.Add(new MistEmitter(new Vector3(p.X, y, p.Y), dir, w));
                }
            }
        }
    }

    public void Update(float dt, Vector3 cameraFocus)
    {
        _focus = cameraFocus;
        if (dt <= 0f)
            return;

        for (int i = 0; i < _puffs.Length; i++)
        {
            if (!_puffs[i].Active)
                continue;

            ref var puff = ref _puffs[i];
            puff.Age += dt;
            if (puff.Age >= puff.Lifetime)
            {
                puff.Active = false;
                continue;
            }
            puff.Position += puff.Velocity * dt;
            puff.Velocity.Y *= MathF.Max(0f, 1f - dt * 0.45f);
        }

        if (_emitters.Count == 0)
            return;

        _spawnAccum += dt;
        float cullSq = CullRadiusMeters * CullRadiusMeters;
        while (_spawnAccum >= SpawnIntervalSeconds)
        {
            _spawnAccum -= SpawnIntervalSeconds;
            for (int i = 0; i < _emitters.Count; i++)
            {
                var em = _emitters[i];
                float dx = em.Position.X - _focus.X;
                float dz = em.Position.Z - _focus.Z;
                if (dx * dx + dz * dz <= cullSq)
                    SpawnPuff(in em);
            }
        }
    }

    public void Queue(BillboardBatch batch, Texture2D glowTex, TopDownCamera cam)
    {
        if (glowTex is null)
            return;

        float cullSq = (CullRadiusMeters + 6f) * (CullRadiusMeters + 6f);
        for (int i = 0; i < _puffs.Length; i++)
        {
            if (!_puffs[i].Active)
                continue;

            ref readonly var puff = ref _puffs[i];
            float dx = puff.Position.X - _focus.X;
            float dz = puff.Position.Z - _focus.Z;
            if (dx * dx + dz * dz > cullSq)
                continue;

            float t = Math.Clamp(puff.Age / puff.Lifetime, 0f, 1f);
            float envelope = MathF.Sin(t * MathF.PI);
            float alpha = puff.PeakAlpha * envelope;
            if (alpha <= 0.005f)
                continue;

            float size = MathHelper.Lerp(puff.StartSize, puff.EndSize, t);
            batch.AddBillboard(glowTex, null, puff.Position, size, size, MistTint * alpha, cam, additive: false);
        }
    }

    private void SpawnPuff(in MistEmitter em)
    {
        Vector2 perp = new(-em.FlowDir.Y, em.FlowDir.X);
        float lateral = ((float)_rng.NextDouble() - 0.5f) * em.WidthMeters * 0.85f;
        float forward = ((float)_rng.NextDouble() - 0.3f) * 1.4f;
        Vector3 pos = em.Position
            + new Vector3(perp.X * lateral + em.FlowDir.X * forward, 0.25f + (float)_rng.NextDouble() * 0.45f,
                perp.Y * lateral + em.FlowDir.Y * forward);

        float speed = 0.4f + (float)_rng.NextDouble() * 0.5f;
        Vector3 vel = new(
            em.FlowDir.X * speed + perp.X * (((float)_rng.NextDouble() - 0.5f) * 0.4f),
            0.55f + (float)_rng.NextDouble() * 0.55f,
            em.FlowDir.Y * speed + perp.Y * (((float)_rng.NextDouble() - 0.5f) * 0.4f));

        float startSize = 1.6f + (float)_rng.NextDouble() * 0.9f;
        _puffs[_nextSlot] = new MistPuff
        {
            Active = true,
            Position = pos,
            Velocity = vel,
            Age = 0f,
            Lifetime = 2.0f + (float)_rng.NextDouble() * 1.3f,
            StartSize = startSize,
            EndSize = startSize + 1.8f + (float)_rng.NextDouble() * 1.1f,
            PeakAlpha = 0.16f + (float)_rng.NextDouble() * 0.08f,
        };
        _nextSlot = (_nextSlot + 1) % _puffs.Length;
    }
}
