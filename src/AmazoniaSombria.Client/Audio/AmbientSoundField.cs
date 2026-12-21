using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// The positional half of the ambience (§8.24.2): the places in the zone that make noise on their own.
/// <see cref="LoopMixer"/> keeps the beds that are everywhere (forest floor, wind); everything the player
/// can walk toward or away from — a roosting flock, the river bank, a cricket patch — lives here as an
/// <see cref="AmbientEmitter"/> and is mixed by distance, direction and occlusion.
///
/// Hardware voices are scarce, so only the loudest <see cref="MaxActiveVoices"/> emitters hold one.
/// Incumbents get a ranking bonus (hysteresis), which stops two emitters of equal gain from stealing the
/// same voice back and forth on a border.
/// </summary>
public sealed class AmbientSoundField : IDisposable
{
    /// <summary>Simultaneous positional ambience loops. The rest stay silent until they outrank an active one.</summary>
    public const int MaxActiveVoices = 8;

    private const float IncumbentBonus = 1.3f;

    private readonly AudioService _audio;
    private readonly List<AmbientEmitter> _emitters = new();
    private readonly List<(int Index, float Rank)> _ranking = new();

    public AmbientSoundField(AudioService audio) => _audio = audio;

    public int EmitterCount => _emitters.Count;

    public int ActiveVoiceCount
    {
        get
        {
            int count = 0;
            foreach (var emitter in _emitters)
                if (emitter.HasVoice) count++;
            return count;
        }
    }

    public AmbientSoundField Add(AmbientEmitter emitter)
    {
        if (!_audio.TryGetCueDefinition(emitter.CueId, out var definition))
            return this; // cue not shipped yet: the emitter simply does not exist

        emitter.Bind(definition);
        _emitters.Add(emitter);
        return this;
    }

    public void Update(float dt, in AudioSnapshot snapshot)
    {
        if (_emitters.Count == 0)
            return;

        var listener = _audio.Listener;

        _ranking.Clear();
        for (int i = 0; i < _emitters.Count; i++)
        {
            var emitter = _emitters[i];
            emitter.Evaluate(_audio, in listener, in snapshot, dt);
            if (emitter.CurrentGain > 0f)
                _ranking.Add((i, emitter.CurrentGain * (emitter.HasVoice ? IncumbentBonus : 1f)));
        }

        _ranking.Sort(static (a, b) => b.Rank.CompareTo(a.Rank));

        int budget = Math.Min(MaxActiveVoices, _ranking.Count);
        for (int rank = 0; rank < _ranking.Count; rank++)
        {
            int index = _ranking[rank].Index;
            _emitters[index].Apply(_audio, voiceAllowed: rank < budget, dt);
        }

        // Emitters that produced no gain at all this frame (out of range, wrong time of day) still need
        // their fade-out driven and their voice recycled.
        for (int i = 0; i < _emitters.Count; i++)
        {
            var emitter = _emitters[i];
            if (emitter.CurrentGain <= 0f && emitter.HasVoice)
                emitter.Apply(_audio, voiceAllowed: false, dt);
        }
    }

    public void Dispose()
    {
        foreach (var emitter in _emitters)
            emitter.Release(_audio);
        _emitters.Clear();
        _ranking.Clear();
    }

    /// <summary>
    /// Builds the positional ambience of the whole world from what it actually placed: flocks over the densest
    /// canopy clusters, crickets over the undergrowth, and the banks of every water body and river of the layout.
    /// Deterministic — same world, same emitters. Only the nearest few hold a voice (<see cref="MaxActiveVoices"/>).
    /// </summary>
    public static AmbientSoundField CreateForWorld(
        AudioService audio,
        ITerrainQuery terrain,
        IReadOnlyList<MapFootprint> footprints,
        WorldLayout layout,
        ILog log)
    {
        var field = new AmbientSoundField(audio);

        foreach (var roost in Cluster(footprints, MapFootprintKind.Canopy, cellSize: 24f, minProps: 4, maxClusters: RoostClusters))
        {
            var position = new Vector3(roost.X, terrain.GetHeight(roost.X, roost.Y) + CanopyHeightMeters, roost.Y);
            field.Add(new AmbientEmitter(Cues.AmbBirdsRoost, position, Schedules.Daylight, gain: 0.95f));
        }

        foreach (var patch in Cluster(footprints, MapFootprintKind.Undergrowth, cellSize: 26f, minProps: 5, maxClusters: CricketClusters))
        {
            var position = new Vector3(patch.X, terrain.GetHeight(patch.X, patch.Y) + 0.4f, patch.Y);
            field.Add(new AmbientEmitter(Cues.AmbCricketPatch, position, Schedules.Nightfall, gain: 0.9f));
        }

        // Water is heard from its bank, not from one point in the middle: emitters walk each outline and river.
        foreach (var body in layout.WaterBodies)
        {
            foreach (var bank in AlongPath(body.Shape.Outline, closed: true, BankSpacingMeters))
                field.Add(new AmbientEmitter(Cues.AmbWaterBank, new Vector3(bank.X, body.SurfaceY + 0.3f, bank.Y), Schedules.AlwaysAudible, gain: 0.85f));
        }
        foreach (var river in layout.Rivers)
        {
            float travelled = BankSpacingMeters; // first emitter at the source
            for (int i = 0; i + 1 < river.Points.Count; i++)
            {
                var a = river.Points[i];
                var b = river.Points[i + 1];
                travelled += Vector2.Distance(a.Position, b.Position);
                if (travelled < BankSpacingMeters)
                    continue;
                travelled = 0f;
                field.Add(new AmbientEmitter(Cues.AmbWaterBank, new Vector3(a.Position.X, a.SurfaceY + 0.3f, a.Position.Y), Schedules.AlwaysAudible, gain: 0.85f));
            }
        }

        // Hand-placed in Tiled (D28): a waterfall, frogs in a marsh, a humming Seal. Same voice budget as the rest.
        foreach (var placed in layout.AmbientEmitters)
        {
            var schedule = placed.Schedule switch
            {
                "daylight" => Schedules.Daylight,
                "nightfall" => Schedules.Nightfall,
                _ => Schedules.AlwaysAudible,
            };
            var position = new Vector3(placed.Position.X, terrain.GetHeight(placed.Position.X, placed.Position.Y) + 0.4f, placed.Position.Y);
            field.Add(new AmbientEmitter(placed.CueId, position, schedule, gain: placed.Gain <= 0f ? 1f : placed.Gain));
        }

        log.Info("Audio", $"Ambient sound field: {field.EmitterCount} positional emitters, up to {MaxActiveVoices} voices.");
        return field;
    }

    /// <summary>Canopy emitters sit in the crowns, where the birds are, not at the foot of the trunks.</summary>
    private const float CanopyHeightMeters = 9f;

    // Sized for the 640 x 480 m world (D25): about one grove of birds and one cricket patch per region and a half.
    private const int RoostClusters = 24;
    private const int CricketClusters = 18;
    private const float BankSpacingMeters = 28f;

    /// <summary>Points every <paramref name="spacing"/> meters along a polyline (or polygon when closed).</summary>
    private static IEnumerable<Vector2> AlongPath(IReadOnlyList<Vector2> points, bool closed, float spacing)
    {
        float carry = 0f;
        int segments = closed ? points.Count : points.Count - 1;
        for (int i = 0; i < segments; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            float length = Vector2.Distance(a, b);
            float t = carry;
            while (t < length)
            {
                yield return Vector2.Lerp(a, b, t / length);
                t += spacing;
            }
            carry = t - length;
        }
    }

    /// <summary>
    /// Buckets footprints of one kind into a coarse grid and returns the centroid of the densest cells.
    /// One emitter per grove instead of one per tree: the forest sounds like a place, not like 160 speakers.
    /// </summary>
    private static List<Vector2> Cluster(
        IReadOnlyList<MapFootprint> footprints,
        MapFootprintKind kind,
        float cellSize,
        int minProps,
        int maxClusters)
    {
        var buckets = new Dictionary<(int X, int Z), (Vector2 Sum, int Count)>();
        foreach (var footprint in footprints)
        {
            if (footprint.Kind != kind)
                continue;

            var key = ((int)MathF.Floor(footprint.CenterXZ.X / cellSize), (int)MathF.Floor(footprint.CenterXZ.Y / cellSize));
            var bucket = buckets.TryGetValue(key, out var existing) ? existing : (Sum: Vector2.Zero, Count: 0);
            buckets[key] = (bucket.Sum + footprint.CenterXZ, bucket.Count + 1);
        }

        return buckets
            .Where(b => b.Value.Count >= minProps)
            .OrderByDescending(b => b.Value.Count)
            .ThenBy(b => b.Key.X)
            .ThenBy(b => b.Key.Z)
            .Take(maxClusters)
            .Select(b => b.Value.Sum / b.Value.Count)
            .ToList();
    }
}
