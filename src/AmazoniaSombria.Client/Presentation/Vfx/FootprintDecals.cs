using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Ring buffer of ground footprints left by actors, alternating left and right of the walked line and
/// fading out over time. Prints are the visible half of the dirty-feet model: the mud itself goes into
/// <c>SurfaceState</c>, while these show where each boot actually came down.
/// </summary>
/// <remarks>
/// Sizes, lifetime and tints are C# presets rather than database rows, matching the <c>ParticleSystem</c>
/// precedent set by §8.26 (VFX presets live in code; gameplay numbers live in <c>balance_constants</c>).
/// </remarks>
public sealed class FootprintDecals : IDisposable
{
    /// <summary>Enough for roughly a minute of running before the oldest print is recycled.</summary>
    private const int Capacity = 96;

    private const float LifeSeconds = 42f;
    private const float HalfWidthMetres = 0.085f;
    private const float HalfLengthMetres = 0.135f;

    /// <summary>Sideways offset from the walked line, so the trail reads as two rows of prints.</summary>
    private const float StrideOffsetMetres = 0.12f;

    /// <summary>Lift off the terrain, kept under the actor's contact shadow at 0.04 m.</summary>
    private const float GroundLiftMetres = 0.025f;

    private static readonly Color MuddyTint = new(54, 42, 30);
    private static readonly Color DampTint = new(72, 64, 48);
    private static readonly Color DustTint = new(104, 92, 70);

    private struct Print
    {
        public Vector3 Position;
        public float Yaw;
        public float Age;
        public float Strength;
        public Color Tint;
        public bool Alive;
    }

    private readonly Print[] _pool = new Print[Capacity];
    private readonly Texture2D _bootTex;
    private int _cursor;
    private bool _rightFoot;

    public FootprintDecals(GraphicsDevice device)
    {
        _bootTex = ProceduralTextures.BootPrint(device, 48);
    }

    /// <summary>Prints currently on the ground. Diagnostic for the debug overlay.</summary>
    public int ActivePrintCount { get; private set; }

    /// <summary>
    /// Stamps one print at an actor's feet. <paramref name="mudLoad"/> is how dirty the boot is, which
    /// drives both the tint and how strongly the print reads; <paramref name="surface"/> decides whether
    /// the ground takes a print at all.
    /// </summary>
    public void Stamp(Vector3 feetPosition, float yaw, float mudLoad, SurfaceMaterial surface)
    {
        // Open water swallows a print, and a splash already covers that moment.
        if (surface == SurfaceMaterial.Water)
            return;

        float strength = surface switch
        {
            // Soft ground takes a clear print regardless of how clean the boot is.
            SurfaceMaterial.Mud => 1f,
            SurfaceMaterial.Dirt => 0.45f + 0.55f * mudLoad,
            SurfaceMaterial.ForestFloor => 0.25f + 0.75f * mudLoad,
            // Hard ground only shows what the boot carried onto it.
            SurfaceMaterial.Stone or SurfaceMaterial.Wood => 0.85f * mudLoad,
            _ => mudLoad,
        };

        if (strength <= 0.04f)
            return;

        var tint = surface == SurfaceMaterial.Mud || mudLoad > 0.35f
            ? MuddyTint
            : mudLoad > 0.1f ? DampTint : DustTint;

        // Alternate feet so a walked line reads as a pair of tracks, not a single smear.
        _rightFoot = !_rightFoot;
        var right = new Vector3(MathF.Cos(yaw), 0f, -MathF.Sin(yaw));
        var offset = right * (_rightFoot ? StrideOffsetMetres : -StrideOffsetMetres);

        if (_pool[_cursor].Alive)
            ActivePrintCount--;

        _pool[_cursor] = new Print
        {
            Position = feetPosition + offset + Vector3.Up * GroundLiftMetres,
            Yaw = yaw,
            Age = 0f,
            Strength = Math.Clamp(strength, 0f, 1f),
            Tint = tint,
            Alive = true,
        };
        ActivePrintCount++;
        _cursor = (_cursor + 1) % Capacity;
    }

    public void Update(float deltaSeconds)
    {
        if (deltaSeconds <= 0f || ActivePrintCount == 0)
            return;

        for (int i = 0; i < Capacity; i++)
        {
            if (!_pool[i].Alive)
                continue;

            ref var print = ref _pool[i];
            print.Age += deltaSeconds;
            if (print.Age >= LifeSeconds)
            {
                print.Alive = false;
                ActivePrintCount--;
            }
        }
    }

    public void Queue(IBillboardSink batch, TopDownCamera cam)
    {
        for (int i = 0; i < Capacity; i++)
        {
            if (!_pool[i].Alive)
                continue;

            ref var print = ref _pool[i];
            float t = print.Age / LifeSeconds;

            // Holds its weight, then gives way near the end of its life.
            float alpha = MathF.Pow(1f - t, 1.6f) * print.Strength * 0.72f;
            if (alpha <= 0.01f)
                continue;

            batch.AddGroundDecal(
                _bootTex, print.Position,
                HalfWidthMetres, HalfLengthMetres,
                print.Tint * alpha, cam, print.Yaw);
        }
    }

    /// <summary>Clears every print, for a teleport, a respawn or a loaded save.</summary>
    public void Clear()
    {
        Array.Clear(_pool);
        ActivePrintCount = 0;
        _cursor = 0;
    }

    public void Dispose() => _bootTex.Dispose();
}
