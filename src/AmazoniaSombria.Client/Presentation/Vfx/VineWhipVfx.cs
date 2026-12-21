using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>The Blender clip reaches full extension on frame eight. The simulation owns the strike.</summary>
internal sealed class VineWhipVfx : IDisposable
{
    internal const string AssetId = "vfx_vine_whip";
    private const int ImpactFrame = 7;
    private const int FrameCount = 26;
    private const float FrameRate = 48f;
    private readonly Texture2D? _texture;
    private readonly List<Clip> _clips = new(4);

    private sealed class Clip(Vector3 origin, Vector3 direction, float range, float width,
        float duration, bool windup, Vector3[] contacts)
    {
        public readonly Vector3 Origin = origin;
        public readonly Vector3 Forward = SkillVfxContext.SafeHorizontal(direction);
        public readonly float Range = range;
        public readonly float Width = width;
        public readonly float Duration = duration;
        public readonly bool Windup = windup;
        public Vector3[] Contacts = contacts;
        public float Age;
    }

    public VineWhipVfx(GraphicsDevice device, string? path)
    {
        if (File.Exists(path))
            _texture = TextureLoader.LoadPremultiplied(device, path);
    }

    public bool IsReady => _texture is not null;

    public void Prepare(in AbilityTelegraphStarted e) =>
        _clips.Add(new(e.Origin, e.Direction, e.RangeMeters, e.HalfWidthMeters, e.WindupSeconds, true, []));

    public void Strike(in AbilityLineStruck e) =>
        _clips.Add(new(e.Origin, e.Direction, e.RangeMeters, e.HalfWidthMeters,
            (FrameCount - ImpactFrame) / FrameRate, false, e.HitPoints));

    public void Update(float simulatedDt, float realDt, ParticleSystem particles)
    {
        for (int i = _clips.Count - 1; i >= 0; i--)
        {
            var clip = _clips[i];
            clip.Age += clip.Windup ? simulatedDt : realDt;
            if (clip.Contacts.Length > 0 && clip.Age >= 2f / FrameRate)
            {
                foreach (var contact in clip.Contacts)
                    particles.EmitVineFibers(contact);
                clip.Contacts = [];
            }
            if (clip.Age >= clip.Duration)
                _clips.RemoveAt(i);
        }
    }

    public void Queue(IBillboardSink batch, TopDownCamera camera)
    {
        if (_texture is null)
            return;
        foreach (var clip in _clips)
        {
            int frame = clip.Windup
                ? Math.Min(ImpactFrame - 1, (int)(ImpactFrame * clip.Age / clip.Duration))
                : Math.Min(FrameCount - 1, ImpactFrame + (int)(clip.Age * FrameRate));
            var cell = new Rectangle(frame % 6 * 448, frame / 6 * 128, 448, 128);
            // The 7 m camera crop has a 0.25 m gutter at either end of the 6.5 m authored strike.
            Vector3 along = clip.Forward * clip.Range;
            Vector3 across = new(-clip.Forward.Z, 0f, clip.Forward.X);
            var center = clip.Origin + along * 0.5f + Vector3.Up * 0.83f;
            batch.AddOrientedQuad(_texture, center, along * (3.5f / 6.5f),
                across * (1.55f * clip.Width), Color.White, camera, src: cell);
        }
    }

    public void QueueBinding(IBillboardSink batch, TopDownCamera camera, Actor actor, float interpolationAlpha)
    {
        if (_texture is null)
            return;
        float radius = MathF.Max(0.32f, actor.RadiusMeters);
        Vector3 center = actor.GetInterpolatedPosition(interpolationAlpha) + Vector3.Up * radius
            - camera.Forward * radius;
        float size = radius * 2.65f;
        batch.AddBillboard(_texture, new Rectangle(896, 512, 128, 128), center, size, size, Color.White, camera);
    }

    public void ClearAwayFrom(Vector3 center, float radius) =>
        _clips.RemoveAll(clip => Vector3.DistanceSquared(clip.Origin, center) > radius * radius);

    public void Dispose() => _texture?.Dispose();
}
