using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Animated atlas effects for the Copaíba tools, the Crater and the Dead Lights encounter.</summary>
public sealed class ToolsAndDeadLightsVfx : IDisposable
{
    private const int CellSize = 156;
    private readonly Texture2D? _atlas;
    private readonly List<Animation> _active = new(24);
    private float _lanternClock;
    private float _mistClock;
    private float _ambientClock;
    private bool _lanternCarried;
    private bool _inCrater;
    private Vector3 _playerPosition;
    private Vector3? _lastBossPosition;
    private Vector3? _deadLightsCorePosition;
    private bool _deadLightsBeamCharging;

    private sealed class Animation(string kind, Vector3 position, float duration, int first, int frames, float size, bool additive)
    {
        public string Kind { get; } = kind;
        public Vector3 Position { get; } = position;
        public float Duration { get; } = duration;
        public int First { get; } = first;
        public int Frames { get; } = frames;
        public float Size { get; } = size;
        public bool Additive { get; } = additive;
        public float Elapsed { get; set; }
    }

    public ToolsAndDeadLightsVfx(GraphicsDevice device, string? atlasPath)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (!string.IsNullOrWhiteSpace(atlasPath) && File.Exists(atlasPath))
            _atlas = TextureLoader.LoadPremultiplied(device, atlasPath);
    }

    public void SetWorldState(Vector3 playerPosition, bool lanternCarried, bool inCrater)
    {
        _playerPosition = playerPosition;
        _lanternCarried = lanternCarried;
        _inCrater = inCrater;
    }

    public void SetDeadLightsCore(Vector3? position, bool beamCharging)
    {
        _deadLightsCorePosition = position;
        _deadLightsBeamCharging = beamCharging;
    }

    public void Update(float realDt, IReadOnlyList<Actor>? actors)
    {
        float dt = Math.Clamp(realDt, 0f, 0.1f);
        _lanternClock += dt;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            _active[i].Elapsed += dt;
            if (_active[i].Elapsed >= _active[i].Duration)
                _active.RemoveAt(i);
        }

        if (_inCrater)
        {
            _ambientClock += dt;
            _mistClock += dt;
            if (_mistClock >= 1.25f)
            {
                _mistClock = 0f;
                float angle = _ambientClock * 1.71f;
                float radius = 1.6f + 1.2f * MathF.Sin(_ambientClock * 0.63f);
                Play("cold_mist", _playerPosition + new Vector3(MathF.Cos(angle) * radius, 0.32f, MathF.Sin(angle) * radius), 1.8f, 0.95f, additive: false);
            }
        }

        if (actors is null)
            return;
        foreach (var actor in actors)
        {
            if (!string.Equals(actor.DefinitionId, "void_anhanga", StringComparison.Ordinal))
                continue;
            if (_lastBossPosition is { } previous && Vector3.DistanceSquared(previous, actor.Position) >= 1.5f * 1.5f)
                Play("escaping_flash", actor.Position + Vector3.Up * 0.55f, 0.42f, 1.65f, additive: true);
            _lastBossPosition = actor.Position;
        }
    }

    public void Play(string kind, Vector3 position, float duration = 0.7f, float size = 1.5f, bool additive = true)
    {
        if (_atlas is null)
            return;
        (int first, int count) = kind switch
        {
            "smoke_gourd" => (0, 8),
            "cold_mist" => (16, 6),
            "dead_lights_pulse" => (24, 6),
            "dead_lights_beam" => (32, 6),
            "ash_dissipation" => (40, 8),
            "escaping_flash" => (48, 6),
            _ => (-1, 0),
        };
        if (count > 0)
            _active.Add(new Animation(kind, position, duration, first, count, size, additive));
    }

    public void Queue(BillboardBatch batch, TopDownCamera camera)
    {
        if (_atlas is null)
            return;

        if (_lanternCarried)
        {
            int frame = (int)(_lanternClock * 5f) % 4;
            batch.AddBillboard(_atlas, Cell(8 + frame), _playerPosition + Vector3.Up * 0.8f, 1.45f, 1.45f,
                Color.White * 0.72f, camera, additive: true);
        }

        if (_deadLightsCorePosition is { } corePos)
        {
            Vector3 center = corePos + Vector3.Up * 3.8f;
            float tighten = _deadLightsBeamCharging ? 0.35f : 1f;
            float speed = _deadLightsBeamCharging ? 5.2f : 1.9f;
            int coreFrame = 24 + ((int)(_lanternClock * 8f) % 6);
            batch.AddBillboard(_atlas, Cell(coreFrame), center,
                _deadLightsBeamCharging ? 2.8f : 1.7f,
                _deadLightsBeamCharging ? 2.8f : 1.7f,
                new Color(255, 210, 140) * (_deadLightsBeamCharging ? 0.92f : 0.62f),
                camera, additive: true);

            const int orbCount = 5;
            for (int i = 0; i < orbCount; i++)
            {
                float phase = _lanternClock * speed + i * (MathF.Tau / orbCount);
                float radiusX = (1.35f + 0.35f * MathF.Sin(_lanternClock * 1.3f + i)) * tighten;
                float radiusY = (0.95f + 0.25f * MathF.Cos(_lanternClock * 1.7f + i * 1.4f)) * tighten;
                float radiusZ = 0.70f * tighten;
                Vector3 orbPos = center + new Vector3(
                    MathF.Cos(phase) * radiusX,
                    MathF.Sin(phase * 1.35f + i) * radiusY,
                    MathF.Sin(phase) * radiusZ);
                int orbFrame = 48 + ((int)(_lanternClock * 10f + i) % 6);
                float orbSize = _deadLightsBeamCharging ? 1.05f : 0.85f;
                Color orbTint = (i & 1) == 0 ? new Color(255, 188, 105) : new Color(255, 240, 200);
                batch.AddBillboard(_atlas, Cell(orbFrame), orbPos, orbSize, orbSize,
                    orbTint * 0.85f, camera, additive: true);
            }
        }

        foreach (var effect in _active)
        {
            float t = Math.Clamp(effect.Elapsed / effect.Duration, 0f, 0.999f);
            int frame = effect.First + Math.Min(effect.Frames - 1, (int)(t * effect.Frames));
            float fade = Math.Clamp(Math.Min(t * 5f, (1f - t) * 4f), 0.15f, 1f);
            batch.AddBillboard(_atlas, Cell(frame), effect.Position, effect.Size, effect.Size,
                Color.White * fade, camera, additive: effect.Additive);
        }

    }

    public void QueueToxicSap(BillboardBatch batch, TopDownCamera camera, Vector3 position)
    {
        if (_atlas is null)
            return;
        int frame = 60 + ((int)(_lanternClock * 8f) % 3);
        batch.AddBillboard(_atlas, Cell(frame), position, 0.62f, 0.62f, Color.White, camera, additive: true);
    }

    public void QueueFireflies(BillboardBatch batch, TopDownCamera camera, FireflySwarm swarm)
    {
        if (_atlas is null || swarm.NightVisibility <= 0f)
            return;
        var habitats = swarm.Habitats;
        for (int h = 0; h < habitats.Count; h++)
        {
            if (swarm.ColonyFade(h) <= 0f)
                continue;
            var habitat = habitats[h];
            for (int i = habitat.StartIndex; i < habitat.StartIndex + habitat.Count; i++)
            {
                float intensity = swarm.IntensityOf(h, i);
                if (intensity < 0.02f)
                    continue;
                int frame = 56 + ((int)(_lanternClock * 3f + i * 0.25f) % 4);
                float size = 0.20f + intensity * 0.12f;
                batch.AddBillboard(_atlas, Cell(frame), swarm.PositionOf(i), size, size,
                    new Color(204, 255, 152) * intensity, camera, additive: true);
            }
        }
    }

    private static Rectangle Cell(int index) => new((index % 8) * CellSize, (index / 8) * CellSize, CellSize, CellSize);

    public void Dispose() => _atlas?.Dispose();
}
