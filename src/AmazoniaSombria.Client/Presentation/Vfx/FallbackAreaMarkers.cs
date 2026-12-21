using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Plain amber markers for a skill area when the rich skill surfaces cannot be drawn (atlas or shader missing, R8-06).
/// They are driven only by the telegraph and zone events the simulation publishes, with the radius it actually uses
/// (R8-04): a skill without an area publishes neither, so it gets no marker, and an <c>area_slam</c> never gets a second
/// ring beside its rich telegraph.
/// </summary>
public sealed class FallbackAreaMarkers
{
    private const int Capacity = 24;
    private const float ZoneFadeSeconds = 0.35f;

    private struct Marker
    {
        public bool Alive;
        public bool IsZone;
        public int ZoneId;
        public Vector3 Center;
        public float RadiusX;
        public float RadiusZ;
        public float Rotation;
        public float Age;
        public float Duration;
    }

    private readonly Marker[] _markers = new Marker[Capacity];
    private readonly Color _tint;
    private int _cursor;

    public FallbackAreaMarkers(Color tint) => _tint = tint;

    /// <summary>Markers currently shown.</summary>
    public int ActiveCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _markers.Length; i++)
                if (_markers[i].Alive) n++;
            return n;
        }
    }

    /// <summary>The largest horizontal radius currently shown (for tests and the debug overlay).</summary>
    public float LargestRadius
    {
        get
        {
            float r = 0f;
            for (int i = 0; i < _markers.Length; i++)
                if (_markers[i].Alive) r = MathF.Max(r, MathF.Max(_markers[i].RadiusX, _markers[i].RadiusZ));
            return r;
        }
    }

    /// <summary>Marks a windup: a disc of the telegraphed radius, or a lane for a line strike.</summary>
    public void OnTelegraphStarted(in AbilityTelegraphStarted e)
    {
        bool isLine = e.HalfWidthMeters > 0.01f && e.RadiusMeters <= 0.01f;
        if (isLine)
        {
            var dir = new Vector3(e.Direction.X, 0f, e.Direction.Z);
            dir = dir.LengthSquared() > 1e-6f ? Vector3.Normalize(dir) : Vector3.UnitZ;
            float half = MathF.Max(0.5f, e.RangeMeters) * 0.5f;
            Add(new Marker
            {
                Center = e.Origin + dir * half,
                RadiusX = MathF.Max(0.35f, e.HalfWidthMeters),
                RadiusZ = half,
                Rotation = MathF.Atan2(-dir.X, dir.Z),
                Duration = MathF.Max(0.08f, e.WindupSeconds),
            });
            return;
        }

        if (e.RadiusMeters <= 0.01f)
            return;
        Add(new Marker
        {
            Center = e.TargetPoint,
            RadiusX = e.RadiusMeters,
            RadiusZ = e.RadiusMeters,
            Duration = MathF.Max(0.08f, e.WindupSeconds),
        });
    }

    /// <summary>Marks a ground zone for as long as it lasts.</summary>
    public void OnZoneSpawned(in AbilityZoneSpawned e)
    {
        if (e.RadiusMeters <= 0.01f)
            return;
        Add(new Marker
        {
            IsZone = true,
            ZoneId = e.ZoneId,
            Center = e.Center,
            RadiusX = e.RadiusMeters,
            RadiusZ = e.RadiusMeters,
            Duration = MathF.Max(0.25f, e.DurationSeconds),
        });
    }

    public void OnZoneExpired(in AbilityZoneExpired e)
    {
        for (int i = 0; i < _markers.Length; i++)
        {
            ref var m = ref _markers[i];
            if (m.Alive && m.IsZone && m.ZoneId == e.ZoneId)
                m.Duration = MathF.Min(m.Duration, m.Age + ZoneFadeSeconds);
        }
    }

    /// <summary>Ages the markers on simulated time, like the windups and zones they mark.</summary>
    public void Update(float simulatedDt)
    {
        for (int i = 0; i < _markers.Length; i++)
        {
            ref var m = ref _markers[i];
            if (!m.Alive)
                continue;
            m.Age += simulatedDt;
            if (m.Age >= m.Duration)
                m.Alive = false;
        }
    }

    public void Queue(IBillboardSink batch, Texture2D disc, TopDownCamera cam, Func<float, float, float>? groundHeight)
    {
        for (int i = 0; i < _markers.Length; i++)
        {
            ref readonly var m = ref _markers[i];
            if (!m.Alive)
                continue;

            float t = Math.Clamp(m.Age / m.Duration, 0f, 1f);
            float scale;
            float alpha;
            if (m.IsZone)
            {
                scale = 1f;
                float fadeIn = Math.Clamp(m.Age / ZoneFadeSeconds, 0f, 1f);
                float fadeOut = Math.Clamp((m.Duration - m.Age) / ZoneFadeSeconds, 0f, 1f);
                alpha = 0.40f * fadeIn * fadeOut;
            }
            else
            {
                // A windup grows into its full radius as it charges.
                scale = 0.65f + 0.35f * t;
                alpha = 0.30f + 0.25f * t;
            }

            float rx = m.RadiusX * scale;
            float rz = m.RadiusZ * scale;
            if (groundHeight is not null)
                batch.AddTerrainGroundDecal(disc, m.Center, rx, rz, _tint * alpha, cam, groundHeight, liftY: 0.12f, rotation: m.Rotation, gridCols: 8, gridRows: 8);
            else
                batch.AddGroundDecal(disc, m.Center + Vector3.Up * 0.06f, rx, rz, _tint * alpha, cam, m.Rotation);
        }
    }

    public void Clear() => Array.Clear(_markers);

    private void Add(Marker marker)
    {
        marker.Alive = true;
        _markers[_cursor] = marker;
        _cursor = (_cursor + 1) % _markers.Length;
    }
}
