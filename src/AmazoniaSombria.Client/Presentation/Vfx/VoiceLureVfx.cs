using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// The Eco-Faminto's voice lure seen in the world (V70): while a lure lasts, concentric pale rings ripple outward in the
/// air where the voice comes from, a point that keeps its offset from the enemy's drawn position (the scene's draw alpha,
/// §6.1), fading in and out with the lure. When the lure is sprung, the ambush strike flashes one fast ring at the
/// attacker. Additive billboards (Additive pass), kept subtle: cold rings that read against the Breu without lighting it.
/// Gameplay-timed (the lure's duration), so it advances on the presentation's simulated time. Driven only by
/// <see cref="Feedback.FeedbackDirector"/>, which owns the events.
/// </summary>
public sealed class VoiceLureVfx
{
    /// <summary>Height above the ground of the voice (about a person's mouth), in metres.</summary>
    public const float VoiceHeightMeters = 1.45f;

    private const int RingCount = 3;
    private const float RingCycleSeconds = 1.5f;
    private const float RingMinRadiusMeters = 0.2f;
    private const float RingMaxRadiusMeters = 1.35f;
    private const float RingIntensity = 0.42f;
    private const float RingSpinRadiansPerSecond = 0.6f;
    private const float FadeInSeconds = 0.35f;
    private const float FadeOutSeconds = 0.6f;

    /// <summary>How fast a lure that was sprung or interrupted fades out, in seconds.</summary>
    public const float EndFadeSeconds = 0.25f;

    private const float AmbushFlashSeconds = 0.35f;
    private const float AmbushFlashMinRadiusMeters = 0.4f;
    private const float AmbushFlashMaxRadiusMeters = 1.9f;
    private const float AmbushFlashIntensity = 0.7f;
    private const float AmbushFlashHeightShare = 0.7f;

    private static readonly Color RingColor = new(198, 214, 236);

    private struct Lure
    {
        public ActorId Actor;
        public Vector3 Offset;
        public float Age;
        public float Duration;
        public bool Ending;
        public float EndAge;
        public float EndEnvelope;
    }

    private readonly Texture2D _ring;
    private readonly Func<float, float, float>? _groundHeight;
    private readonly List<Lure> _lures = new(4);
    private readonly List<(Vector3 Position, float Age)> _flashes = new(2);

    /// <param name="ring">A soft ring texture (premultiplied).</param>
    /// <param name="groundHeight">Terrain height at (x, z); without it the voice hangs above the enemy's feet height.</param>
    public VoiceLureVfx(Texture2D ring, Func<float, float, float>? groundHeight = null)
    {
        _ring = ring ?? throw new ArgumentNullException(nameof(ring));
        _groundHeight = groundHeight;
    }

    /// <summary>Lures currently drawn (diagnostics and tests).</summary>
    public int ActiveLureCount => _lures.Count;

    /// <summary>Ambush flashes currently drawn.</summary>
    public int ActiveFlashCount => _flashes.Count;

    /// <summary>A lure began; a second lure of the same enemy replaces the first.</summary>
    public void Start(in VoiceLureStarted e)
    {
        var actor = e.Actor;
        _lures.RemoveAll(l => l.Actor == actor);
        _lures.Add(new Lure
        {
            Actor = actor,
            Offset = new Vector3(e.Offset.X, 0f, e.Offset.Z),
            Duration = MathF.Max(0.01f, e.DurationSeconds),
        });
    }

    /// <summary>The lure of <paramref name="actor"/> ended early: it fades out over <see cref="EndFadeSeconds"/>.</summary>
    public void End(ActorId actor)
    {
        for (int i = 0; i < _lures.Count; i++)
        {
            var lure = _lures[i];
            if (lure.Actor != actor || lure.Ending)
                continue;
            lure.EndEnvelope = Envelope(in lure);
            lure.Ending = true;
            lure.EndAge = lure.Age;
            _lures[i] = lure;
        }
    }

    /// <summary>The enemy is gone (killed, by actor index as <c>ActorKilled</c> carries it): its voice stops at once.</summary>
    public void ForgetIndex(int actorIndex) => _lures.RemoveAll(l => l.Actor.Index == actorIndex);

    /// <summary>The ambush strike was thrown from <paramref name="attackerPosition"/>.</summary>
    public void Flash(Vector3 attackerPosition) => _flashes.Add((attackerPosition, 0f));

    /// <summary>Drops the ambush flashes only (a teleport): the lures follow live simulation state.</summary>
    public void ClearFlashes() => _flashes.Clear();

    public void Clear()
    {
        _lures.Clear();
        _flashes.Clear();
    }

    /// <summary>
    /// Advances the lures and flashes by <paramref name="dt"/> seconds; with <paramref name="actors"/>, a lure whose
    /// enemy is no longer in the world or alive (despawned at dawn, retired) is dropped.
    /// </summary>
    public void Update(float dt, IReadOnlyList<Actor>? actors = null)
    {
        for (int i = _lures.Count - 1; i >= 0; i--)
        {
            var lure = _lures[i];
            lure.Age += dt;
            bool done = lure.Ending ? lure.Age - lure.EndAge >= EndFadeSeconds : lure.Age >= lure.Duration;
            if (done || (actors is not null && FindLiving(actors, lure.Actor) is null))
                _lures.RemoveAt(i);
            else
                _lures[i] = lure;
        }

        for (int i = _flashes.Count - 1; i >= 0; i--)
        {
            var (position, age) = _flashes[i];
            age += dt;
            if (age >= AmbushFlashSeconds)
                _flashes.RemoveAt(i);
            else
                _flashes[i] = (position, age);
        }
    }

    /// <summary>
    /// Where the voice of <paramref name="actor"/>'s lure is drawn this frame: its offset from the enemy's position at
    /// <paramref name="interpolationAlpha"/>, at <see cref="VoiceHeightMeters"/> above the ground there. False when that
    /// enemy has no lure or is not among <paramref name="actors"/>.
    /// </summary>
    public bool TryGetVoicePoint(ActorId actor, IReadOnlyList<Actor> actors, float interpolationAlpha, out Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(actors);
        for (int i = 0; i < _lures.Count; i++)
        {
            if (_lures[i].Actor != actor)
                continue;
            if (FindLiving(actors, actor) is { } enemy)
            {
                point = VoicePoint(enemy, _lures[i].Offset, interpolationAlpha);
                return true;
            }
            break;
        }
        point = default;
        return false;
    }

    /// <summary>Queues the rings of every lure and the ambush flashes (Additive pass).</summary>
    public void QueueAdditive(IBillboardSink batch, TopDownCamera cam, IReadOnlyList<Actor> actors, float interpolationAlpha)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(actors);
        for (int i = 0; i < _lures.Count; i++)
        {
            var lure = _lures[i];
            if (FindLiving(actors, lure.Actor) is not { } enemy)
                continue;
            float envelope = Envelope(in lure);
            if (envelope <= 0f)
                continue;

            var center = VoicePoint(enemy, lure.Offset, interpolationAlpha);
            for (int k = 0; k < RingCount; k++)
            {
                // Rings born one after another, each growing and fading as it travels outward.
                float phase = (lure.Age / RingCycleSeconds + k / (float)RingCount) % 1f;
                float grown = 1f - (1f - phase) * (1f - phase);
                float radius = MathHelper.Lerp(RingMinRadiusMeters, RingMaxRadiusMeters, grown);
                float intensity = envelope * RingIntensity * MathF.Min(1f, phase * 6f) * (1f - phase);
                if (intensity <= 0.004f)
                    continue;
                batch.AddBillboard(_ring, null, center, radius * 2f, radius * 2f, VfxColor.Light(RingColor, intensity), cam,
                    rotation: lure.Age * RingSpinRadiansPerSecond + k * 2.1f, additive: true);
            }
        }

        for (int i = 0; i < _flashes.Count; i++)
        {
            var (position, age) = _flashes[i];
            float t = Math.Clamp(age / AmbushFlashSeconds, 0f, 1f);
            float radius = MathHelper.Lerp(AmbushFlashMinRadiusMeters, AmbushFlashMaxRadiusMeters, 1f - (1f - t) * (1f - t));
            float intensity = AmbushFlashIntensity * (1f - t) * (1f - t);
            var center = position + Vector3.Up * (VoiceHeightMeters * AmbushFlashHeightShare);
            batch.AddBillboard(_ring, null, center, radius * 2f, radius * 2f, VfxColor.Light(RingColor, intensity), cam,
                additive: true);
        }
    }

    private Vector3 VoicePoint(Actor enemy, Vector3 offset, float interpolationAlpha)
    {
        var anchor = enemy.GetInterpolatedPosition(interpolationAlpha) + offset;
        float ground = _groundHeight?.Invoke(anchor.X, anchor.Z) ?? anchor.Y;
        return new Vector3(anchor.X, ground + VoiceHeightMeters, anchor.Z);
    }

    /// <summary>Fade in at the start, out at the end of the lure, or out fast after it ended early.</summary>
    private static float Envelope(in Lure lure)
    {
        if (lure.Ending)
            return lure.EndEnvelope * Math.Clamp(1f - (lure.Age - lure.EndAge) / EndFadeSeconds, 0f, 1f);
        float fadeIn = Math.Clamp(lure.Age / FadeInSeconds, 0f, 1f);
        float fadeOut = Math.Clamp((lure.Duration - lure.Age) / FadeOutSeconds, 0f, 1f);
        return MathF.Min(fadeIn, fadeOut);
    }

    private static Actor? FindLiving(IReadOnlyList<Actor> actors, ActorId id)
    {
        for (int i = 0; i < actors.Count; i++)
        {
            if (actors[i].Id == id)
                return actors[i].Health is { IsAlive: true } ? actors[i] : null;
        }
        return null;
    }
}
