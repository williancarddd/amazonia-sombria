using System.Text.Json;
using System.Text.Json.Serialization;
using AmazoniaSombria.Client.Assets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Animation;

public sealed record SpriteFrameEvent(
    [property: JsonPropertyName("frame")] int Frame,
    [property: JsonPropertyName("name")] string Name);

public sealed record SpriteAnimationClip(
    string Name,
    int Row,
    int FrameCount,
    float Fps,
    bool Loop,
    bool FlipX,
    IReadOnlyList<SpriteFrameEvent> Events,
    int Column = 0);

/// <summary>
/// Grid spritesheet with directional metadata, world height, camera authoring pitch, frame events,
/// and optional paper-doll layer metadata (§8.22, D2/D15/D31, ADR 0001).
/// </summary>
public sealed class SpriteSheet : IDisposable
{
    /// <summary>Default sprite pixel density (D18): 64 px per meter, so the 1.75 m protagonist is ~112 px tall.</summary>
    public const float PixelsPerMeter = 64f;

    /// <summary>
    /// This sheet's pixel density (<c>pixels_per_m</c> in its JSON, default <see cref="PixelsPerMeter"/>). Sprites
    /// pre-rendered from 3D at double density (128 px/m, V85) keep the same world size with twice the detail.
    /// </summary>
    public float SheetPixelsPerMeter { get; }

    private readonly Dictionary<string, SpriteAnimationClip> _clips;

    public Texture2D Texture { get; }
    public int CellWidth { get; }
    public int CellHeight { get; }
    public float WorldHeightMeters { get; }
    public int Directions { get; }
    public float ViewPitchDegrees { get; }
    public string? Layer { get; }
    public string? Variant { get; }
    public string? ItemId { get; }
    public string? AttackStyle { get; }
    public int GroundOffsetPixels { get; }
    public IReadOnlyDictionary<string, SpriteAnimationClip> Clips => _clips;

    /// <summary>World size of one cell's billboard quad, anchored at the feet (anchor = 0.5, 1.0).</summary>
    public float CellWorldWidth => CellWidth / SheetPixelsPerMeter;
    public float CellWorldHeight => CellHeight / SheetPixelsPerMeter;

    internal SpriteSheet(
        Texture2D texture,
        int cellWidth,
        int cellHeight,
        float worldHeightMeters,
        int directions,
        float viewPitchDegrees,
        Dictionary<string, SpriteAnimationClip> clips,
        string? layer = null,
        string? variant = null,
        string? itemId = null,
        string? attackStyle = null,
        int groundOffsetPixels = 0,
        float pixelsPerMeter = PixelsPerMeter)
    {
        Texture = texture;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        WorldHeightMeters = worldHeightMeters;
        Directions = directions;
        ViewPitchDegrees = viewPitchDegrees;
        _clips = clips;
        Layer = layer;
        Variant = variant;
        ItemId = itemId;
        AttackStyle = attackStyle;
        GroundOffsetPixels = groundOffsetPixels;
        SheetPixelsPerMeter = pixelsPerMeter > 0f ? pixelsPerMeter : PixelsPerMeter;
    }

    public bool HasClip(string name) => _clips.ContainsKey(name);

    public SpriteAnimationClip GetClip(string name) => _clips[name];

    public Rectangle GetSourceRectangle(SpriteAnimationClip clip, int frame)
    {
        int clamped = Math.Clamp(frame, 0, Math.Max(0, clip.FrameCount - 1));
        return new Rectangle((clip.Column + clamped) * CellWidth, clip.Row * CellHeight, CellWidth, CellHeight);
    }

    public void Dispose() => Texture?.Dispose();
}

public static class SpriteSheetLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static SpriteSheet Load(GraphicsDevice device, string pngPath)
    {
        string jsonPath = Path.ChangeExtension(pngPath, ".json");
        var (meta, clips) = ParseMetadata(File.ReadAllText(jsonPath), jsonPath);
        // Mipmapped (R7-14, V23): sheets are minified on screen, and BillboardBatch samples them linear-between-mips.
        // Frames are alpha-tested in SpritesCutout, so the smaller levels keep their coverage (W8 review N8).
        var texture = TextureLoader.LoadPremultipliedWithMipmaps(device, pngPath, preserveCutout: true);
        try
        {
            foreach (var clip in clips.Values)
            {
                if (((long)clip.Column + clip.FrameCount) * meta.CellWidth > texture.Width
                    || ((long)clip.Row + 1) * meta.CellHeight > texture.Height)
                    throw new InvalidDataException($"{jsonPath}: clip '{clip.Name}' exceeds the texture bounds.");
            }

            return CreateSheet(meta, clips, texture);
        }
        catch
        {
            texture.Dispose();
            throw;
        }
    }

    internal static SpriteSheet LoadMetadataOnly(string jsonPath) =>
        ParseMetadataJson(File.ReadAllText(jsonPath), jsonPath);

    internal static SpriteSheet ParseMetadataJson(string json, string sourceName = "<memory>")
    {
        var (meta, clips) = ParseMetadata(json, sourceName);
        return CreateSheet(meta, clips, texture: null!);
    }

    private static (SheetMeta Meta, Dictionary<string, SpriteAnimationClip> Clips) ParseMetadata(string json, string sourceName)
    {
        var meta = JsonSerializer.Deserialize<SheetMeta>(json, JsonOptions)
                   ?? throw new InvalidDataException($"Invalid spritesheet metadata JSON: {sourceName}");
        if (meta.CellWidth <= 0 || meta.CellHeight <= 0 || meta.Animations is not { Count: > 0 })
            throw new InvalidDataException($"{sourceName}: expected positive cell dimensions and at least one animation.");

        var clips = new Dictionary<string, SpriteAnimationClip>(StringComparer.OrdinalIgnoreCase);
        foreach (var anim in meta.Animations)
        {
            if (anim is null || string.IsNullOrWhiteSpace(anim.Name) || anim.Row < 0 || anim.Col < 0 || anim.Frames <= 0)
                throw new InvalidDataException($"{sourceName}: invalid animation name, row, column or frame count.");

            if (anim.Events?.Any(e => e is null || e.Frame < 0 || e.Frame >= anim.Frames
                    || string.IsNullOrWhiteSpace(e.Name)) == true)
                throw new InvalidDataException($"{sourceName}: invalid event in clip '{anim.Name}'.");

            var clip = new SpriteAnimationClip(anim.Name, anim.Row, anim.Frames, anim.Fps > 0f ? anim.Fps : 10f,
                anim.Loop ?? true, anim.FlipX ?? false, anim.Events ?? [], anim.Col ?? 0);
            if (!clips.TryAdd(clip.Name, clip))
                throw new InvalidDataException($"{sourceName}: duplicate clip name '{clip.Name}'.");
        }

        return (meta, clips);
    }

    private static SpriteSheet CreateSheet(SheetMeta meta, Dictionary<string, SpriteAnimationClip> clips, Texture2D texture)
    {
        return new SpriteSheet(
            texture,
            meta.CellWidth,
            meta.CellHeight,
            meta.WorldHeightMeters > 0f ? meta.WorldHeightMeters : 1.75f,
            meta.Directions is 1 or 4 or 8 ? meta.Directions : 1,
            meta.ViewPitchDegrees > 0f ? meta.ViewPitchDegrees : 35f,
            clips,
            meta.Layer,
            meta.Variant,
            meta.ItemId,
            meta.AttackStyle,
            meta.GroundOffsetPixels ?? 0,
            meta.PixelsPerMeter ?? SpriteSheet.PixelsPerMeter);
    }

    private sealed record SheetMeta(
        [property: JsonPropertyName("cell_width")] int CellWidth,
        [property: JsonPropertyName("cell_height")] int CellHeight,
        [property: JsonPropertyName("world_height_m")] float WorldHeightMeters,
        [property: JsonPropertyName("directions")] int Directions,
        [property: JsonPropertyName("view_pitch_deg")] float ViewPitchDegrees,
        [property: JsonPropertyName("animations")] List<AnimMeta> Animations,
        [property: JsonPropertyName("layer")] string? Layer = null,
        [property: JsonPropertyName("variant")] string? Variant = null,
        [property: JsonPropertyName("item_id")] string? ItemId = null,
        [property: JsonPropertyName("attack_style")] string? AttackStyle = null,
        [property: JsonPropertyName("ground_offset_px")] int? GroundOffsetPixels = null,
        [property: JsonPropertyName("pixels_per_m")] float? PixelsPerMeter = null);

    private sealed record AnimMeta(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("row")] int Row,
        [property: JsonPropertyName("frames")] int Frames,
        [property: JsonPropertyName("fps")] float Fps,
        [property: JsonPropertyName("loop")] bool? Loop,
        [property: JsonPropertyName("flip_x")] bool? FlipX,
        [property: JsonPropertyName("events")] List<SpriteFrameEvent>? Events,
        [property: JsonPropertyName("col")] int? Col = null);
}

/// <summary>
/// Maps continuous actor yaw relative to the fixed camera into discrete 1/4/8 sprite sectors with angular hysteresis (§7.4).
/// </summary>
public sealed class DirectionResolver
{
    private const float HysteresisRadians = 5f * MathF.PI / 180f;

    // Drawn rows per layout (§8.22): 8 directions = S, SE, E, NE, N (west side mirrored); 4 = S, E, N.
    private static readonly string[] EightDirectionRows = ["s", "se", "e", "ne", "n"];
    private static readonly string[] FourDirectionRows = ["s", "e", "n"];

    private int _currentSector;

    // "<base>_<suffix>" clip names built once per pair: views ask for them every frame (R7-15).
    private readonly Dictionary<(string Base, string Suffix), string> _clipNames = new();

    /// <summary>
    /// The directional clip name "<paramref name="baseName"/>_&lt;suffix&gt;" for a row sector (just the base name on
    /// 1-direction sheets), cached so per-frame lookups do not allocate.
    /// </summary>
    public string ClipName(string baseName, int rowSector, int directions)
    {
        string suffix = RowSuffix(rowSector, directions);
        if (suffix.Length == 0)
            return baseName;
        if (!_clipNames.TryGetValue((baseName, suffix), out string? name))
        {
            name = $"{baseName}_{suffix}";
            _clipNames[(baseName, suffix)] = name;
        }
        return name;
    }

    /// <summary>
    /// Clip-name suffix ("s", "se", ...) for a row sector returned by <see cref="Resolve"/>; empty for 1-direction sheets.
    /// Sector 0 faces the camera (+Z, south), increasing with yaw: S, SE, E, NE, N.
    /// </summary>
    public static string RowSuffix(int rowSector, int directions) => directions switch
    {
        8 => EightDirectionRows[Math.Clamp(rowSector, 0, EightDirectionRows.Length - 1)],
        4 => FourDirectionRows[Math.Clamp(rowSector, 0, FourDirectionRows.Length - 1)],
        _ => "",
    };

    public (int SectorIndex, bool FlipX) Resolve(float actorYawRadians, int directions)
    {
        if (directions <= 1)
            return (0, false);

        float wrapped = ((actorYawRadians % MathHelper.TwoPi) + MathHelper.TwoPi) % MathHelper.TwoPi;
        float sectorSize = MathHelper.TwoPi / directions;
        int candidate = (int)MathF.Floor((wrapped + sectorSize * 0.5f) / sectorSize) % directions;

        if (candidate != _currentSector)
        {
            float currentCenter = _currentSector * sectorSize;
            float diff = MathF.Abs(MathHelper.WrapAngle(wrapped - currentCenter));
            if (diff >= sectorSize * 0.5f + HysteresisRadians)
                _currentSector = candidate;
        }

        // Mirror west sectors from east sectors when using 5-row (8-dir) or 3-row (4-dir) art layouts.
        bool flipX = directions == 8
            ? _currentSector is 5 or 6 or 7
            : directions == 4 && _currentSector == 3;

        int mappedRowSector = flipX ? directions - _currentSector : _currentSector;
        return (mappedRowSector, flipX);
    }
}

/// <summary>
/// Advances spritesheet playback on simulated time (so hit-stop freezes the current frame) and supports I-18 impact sync:
/// either by scaling the cadence to a known windup, or by holding just before the "impact" frame until the simulation
/// reports the Active phase (<see cref="ReleaseImpact"/>).
/// </summary>
public sealed class SpriteAnimator
{
    private readonly SpriteSheet _sheet;
    private SpriteAnimationClip? _current;
    private float _elapsedFrames;
    private float _speedMultiplier = 1f;
    private int _holdBeforeFrame = -1;
    private int _syncedImpactFrame = -1;

    public int CurrentFrame { get; private set; }
    public string? CurrentClipName => _current?.Name;
    public SpriteSheet Sheet => _sheet;

    /// <summary>Extra cadence factor kept across <see cref="Play"/> calls (e.g. run cycle following movement speed).</summary>
    public float PlaybackRate { get; set; } = 1f;

    /// <summary>
    /// True while the cadence is scaled to land the impact frame on a known windup (I-18). Any extra
    /// <see cref="PlaybackRate"/> during this stretch would move the impact away from the hit.
    /// </summary>
    public bool IsSyncingImpact => _syncedImpactFrame > 0 && _elapsedFrames < _syncedImpactFrame - 0.001f;

    /// <summary>True once a non-looping clip has shown its last frame for a full frame duration.</summary>
    public bool IsFinished => _current is { Loop: false } clip && _holdBeforeFrame < 0 && _elapsedFrames >= clip.FrameCount;

    /// <summary>True once the current clip is showing its "impact" frame or a later one (always true without that event).</summary>
    public bool HasReachedImpact => _current is not null && _holdBeforeFrame < 0 && _elapsedFrames >= FindImpactFrame(_current);

    public SpriteAnimator(SpriteSheet sheet)
    {
        _sheet = sheet;
    }

    /// <summary>
    /// Starts <paramref name="clipName"/>. Returns false when the sheet has no such clip (playback unchanged).
    /// <paramref name="preserveTime"/> keeps the playback position and impact hold, for switching facing mid-clip.
    /// <paramref name="holdUntilImpact"/> stops just before the "impact" frame until <see cref="ReleaseImpact"/>.
    /// </summary>
    public bool Play(
        string clipName,
        float? syncImpactAtSeconds = null,
        bool restart = false,
        bool preserveTime = false,
        bool holdUntilImpact = false)
    {
        if (!_sheet.HasClip(clipName))
            return false;

        if (!restart && string.Equals(_current?.Name, clipName, StringComparison.OrdinalIgnoreCase))
            return true;

        _current = _sheet.GetClip(clipName);
        if (preserveTime)
        {
            RefreshFrame();
            return true;
        }

        _elapsedFrames = 0f;
        CurrentFrame = 0;
        _speedMultiplier = 1f;
        _holdBeforeFrame = -1;
        _syncedImpactFrame = -1;

        int impactFrame = FindImpactFrame(_current);
        if (impactFrame > 0 && syncImpactAtSeconds is > 0f && _current.Fps > 0f)
        {
            _speedMultiplier = impactFrame / _current.Fps / syncImpactAtSeconds.Value;
            _syncedImpactFrame = impactFrame;
        }
        else if (impactFrame > 0 && holdUntilImpact)
            _holdBeforeFrame = impactFrame;

        return true;
    }

    /// <summary>I-18: the simulation entered the Active phase, so jump to the impact frame now.</summary>
    public void ReleaseImpact()
    {
        if (_holdBeforeFrame < 0)
            return;

        _elapsedFrames = MathF.Max(_elapsedFrames, _holdBeforeFrame);
        _holdBeforeFrame = -1;
        RefreshFrame();
    }

    internal bool TrySeekWindup(float elapsedSeconds, float durationSeconds)
    {
        if (_holdBeforeFrame < 0)
            return false;

        float progress = durationSeconds > 0f ? Math.Clamp(elapsedSeconds / durationSeconds, 0f, 1f) : 1f;
        _elapsedFrames = MathF.Min(progress * _holdBeforeFrame, _holdBeforeFrame - 0.001f);
        RefreshFrame();
        return true;
    }

    public void Update(float simulatedDeltaSeconds)
    {
        if (_current is null)
            return;

        _elapsedFrames += simulatedDeltaSeconds * _current.Fps * _speedMultiplier * PlaybackRate;
        if (_holdBeforeFrame > 0 && _elapsedFrames >= _holdBeforeFrame)
            _elapsedFrames = _holdBeforeFrame - 0.001f;

        RefreshFrame();
    }

    public Rectangle GetCurrentSourceRectangle() =>
        _current is null ? Rectangle.Empty : _sheet.GetSourceRectangle(_current, CurrentFrame);

    private void RefreshFrame()
    {
        if (_current is null)
            return;

        int rawFrame = (int)_elapsedFrames;
        CurrentFrame = _current.Loop
            ? rawFrame % Math.Max(1, _current.FrameCount)
            : Math.Min(rawFrame, _current.FrameCount - 1);
    }

    private static int FindImpactFrame(SpriteAnimationClip clip)
    {
        foreach (var e in clip.Events)
        {
            if (string.Equals(e.Name, "impact", StringComparison.OrdinalIgnoreCase))
                return e.Frame;
        }
        return -1;
    }
}
