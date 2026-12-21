using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Sole owner of the local atmosphere (§4.4, §8.20.11): blends the presets of the Tiled <c>Atmosphere</c> areas at the
/// player's position into one <see cref="AtmosphereState"/> (applied by <see cref="TimeOfDay"/>) and one set of
/// <see cref="BedWeights"/> (read by <see cref="LoopMixer"/>). No other module reads atmosphere areas.
/// </summary>
/// <remarks>
/// Composition follows the relief's <c>HeightArea</c> rule: start from <c>default</c>, then every area in layout order
/// applies <c>state = lerp(state, preset, w)</c> with <c>w = 1</c> inside the outline, falling off by smoothstep to 0 at
/// <c>blend_m</c> outside it. The bed weights fold the same way, so they always sum to 1. The result then approaches
/// the target exponentially in closed form (§7.3); a teleport snaps.
/// </remarks>
public sealed class AtmosphereField
{
    // Concrete list (not an interface): Target runs every fixed step, and foreach over an interface boxes its enumerator (R7-15).
    private readonly List<(AtmosphereAreaLayout Area, AtmospherePreset Preset)> _areas;
    private readonly AtmospherePresets _presets;
    private readonly BedWeights _beds = new();
    private readonly List<(AtmospherePreset Preset, float Weight)> _contributions = new();
    private bool _primed;
    private Vector3 _lastPosition;

    /// <summary>A jump longer than this in one update is a teleport (fogueira, death, debug): the atmosphere snaps.</summary>
    private const float TeleportJumpMeters = 15f;

    public AtmosphereField(IReadOnlyList<AtmosphereAreaLayout> areas, AtmospherePresets presets, Action<string>? warn = null)
    {
        _presets = presets;
        var resolved = new List<(AtmosphereAreaLayout, AtmospherePreset)>(areas.Count);
        foreach (var area in areas)
        {
            if (presets.Find(area.PresetId) is { } preset)
                resolved.Add((area, preset));
            else
                warn?.Invoke($"Atmosphere area '{area.Shape.Name}' ({area.ZoneId}) cites unknown preset '{area.PresetId}'; ignored.");
        }
        _areas = resolved;
        Current = presets.Default.State;
    }

    /// <summary>Light modulation right now (smoothed).</summary>
    public AtmosphereState Current { get; private set; }

    /// <summary>Bed weights right now (target of the blend; the loop voices already fade on their own).</summary>
    public BedWeights Beds => _beds;

    /// <summary>Preset with the largest share at the last update, for the debug overlay.</summary>
    public string DominantPresetId { get; private set; } = AtmospherePresets.DefaultPresetId;

    /// <summary>Recomputes the blend at the player and moves the smoothed state toward it.</summary>
    /// <param name="snap">Apply the target at once (also automatic after a teleport-sized jump).</param>
    public void Update(Vector3 player, float dt, bool snap = false)
    {
        var target = Target(player.X, player.Z);
        bool teleported = _primed && Vector2.DistanceSquared(new Vector2(player.X, player.Z), new Vector2(_lastPosition.X, _lastPosition.Z))
            > TeleportJumpMeters * TeleportJumpMeters;
        _lastPosition = player;
        if (snap || teleported || !_primed || _presets.SmoothingSeconds <= 0f)
        {
            Current = target;
            _primed = true;
            return;
        }
        float k = 1f - MathF.Exp(-dt / _presets.SmoothingSeconds);
        Current = AtmosphereState.Lerp(Current, target, k);
    }

    /// <summary>Blended state at a point, unsmoothed. Also refreshes <see cref="Beds"/> and <see cref="DominantPresetId"/>.</summary>
    public AtmosphereState Target(float x, float z)
    {
        var state = _presets.Default.State;
        _contributions.Clear();
        _contributions.Add((_presets.Default, 1f));

        for (int a = 0; a < _areas.Count; a++)
        {
            var (area, preset) = _areas[a];
            float w = Weight(area, x, z);
            if (w <= 0f)
                continue;
            state = AtmosphereState.Lerp(state, preset.State, w);
            for (int i = 0; i < _contributions.Count; i++)
                _contributions[i] = (_contributions[i].Preset, _contributions[i].Weight * (1f - w));
            _contributions.Add((preset, w));
        }

        _beds.Clear();
        float best = -1f;
        for (int i = 0; i < _contributions.Count; i++)
        {
            var (preset, weight) = _contributions[i];
            _beds.AddDay(preset.BedDayCue, weight);
            _beds.AddNight(preset.BedNightCue, weight);
            if (weight > best)
            {
                best = weight;
                DominantPresetId = preset.Id;
            }
        }
        return state;
    }

    /// <summary>1 inside the outline, smoothstep down to 0 at <c>blend_m</c> outside it.</summary>
    private static float Weight(AtmosphereAreaLayout area, float x, float z)
    {
        var shape = area.Shape;
        float blend = MathF.Max(area.BlendMeters, 0f);
        var b = shape.Bounds;
        if (x < b.X - blend || x > b.MaxX + blend || z < b.Z - blend || z > b.MaxZ + blend)
            return 0f;
        if (shape.Contains(x, z))
            return 1f;
        if (blend <= 0f)
            return 0f;
        float d = DistanceToOutline(shape.Outline, x, z);
        return d >= blend ? 0f : 1f - MathHelper.SmoothStep(0f, 1f, d / blend);
    }

    private static float DistanceToOutline(IReadOnlyList<Vector2> outline, float x, float z)
    {
        var p = new Vector2(x, z);
        float best = float.MaxValue;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            var a = outline[j];
            var ab = outline[i] - a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            best = MathF.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }
}
