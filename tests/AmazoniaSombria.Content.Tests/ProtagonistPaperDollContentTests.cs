using System.Text.Json;
using Xunit;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Validates the 3D paper-doll protagonist contract (ADR 0001 §3–§6, D31):
/// 6 body variants (neutral + classes.palette_variant) and every database equipment item
/// (items.item_type = 'equipment') have synchronized base/action sheets under Content/Sprites/Characters/Protagonist/.
/// </summary>
public sealed class ProtagonistPaperDollContentTests
{
    private const string ProtagonistAssetId = "char_protagonist_base";
    private const int MaxAtlasSizePx = 4096;

    private static readonly string[] DrawnDirections = ["s", "se", "e", "ne", "n"];
    private static readonly HashSet<string> ValidAttackStyles = new(StringComparer.Ordinal)
    {
        "swing",
        "thrust",
        "claws",
        "blowgun",
        "point",
    };

    private static readonly (string Name, int Frames, double Fps, bool Loop)[] RequiredBaseClips =
    [
        ("idle", 4, 6.0, true),
        ("run", 6, 10.0, true),
        ("dodge", 4, 12.0, false),
        ("hurt", 2, 8.0, false),
        ("death", 6, 8.0, false),
    ];

    private static readonly string[] RequiredActionClips =
    [
        "attack_swing",
        "attack_thrust",
        "attack_claws",
        "attack_blowgun",
        "attack_point",
        "cast",
    ];

    private sealed record ClipSpec(
        string Name,
        int Row,
        int Col,
        int Frames,
        double Fps,
        bool Loop,
        IReadOnlyList<(int Frame, string Name)> Events);

    private sealed record SheetInfo(
        string FileStem,
        int PngWidth,
        int PngHeight,
        int CellWidth,
        int CellHeight,
        double WorldHeightMeters,
        int Directions,
        double ViewPitchDegrees,
        int? GroundOffsetPx,
        string? Layer,
        string? Variant,
        string? ItemId,
        string? AttackStyle,
        Dictionary<string, ClipSpec> Clips);

    [Fact]
    public void ProtagonistPresentSheets_SatisfyFormatPitchAtlasAndGroundOffsetContract()
    {
        string root = FindRepoRoot();
        string dir = ResolveProtagonistFolder(root);
        double cameraPitch = ReadCameraPitch(root);

        var jsonFiles = Directory.GetFiles(dir, "*.json").OrderBy(Path.GetFileName, StringComparer.Ordinal).ToList();
        Assert.True(jsonFiles.Count >= 4, $"Expected at least the sample protagonist sheets in {dir}.");

        var sheets = new Dictionary<string, SheetInfo>(StringComparer.Ordinal);
        var problems = new List<string>();
        int? sharedGroundOffset = null;

        foreach (string jsonPath in jsonFiles)
        {
            string stem = Path.GetFileNameWithoutExtension(jsonPath);
            var info = LoadSheetInfo(dir, stem, problems);
            if (info is null)
                continue;

            sheets[stem] = info;
            ValidateCommonSheetRules(info, cameraPitch, ref sharedGroundOffset, problems);
        }

        if (!sheets.TryGetValue("body_neutral_base", out var neutralBase))
            problems.Add("Missing sample reference sheet 'body_neutral_base'.");
        if (!sheets.TryGetValue("body_neutral_action", out var neutralAction))
            problems.Add("Missing sample reference sheet 'body_neutral_action'.");

        foreach (var (stem, info) in sheets)
        {
            if (!stem.StartsWith("item_", StringComparison.Ordinal))
                continue;

            bool isAction = stem.EndsWith("_action", StringComparison.Ordinal);
            bool isBase = stem.EndsWith("_base", StringComparison.Ordinal);
            if (!isAction && !isBase)
            {
                problems.Add($"{stem}: item sheet must end with '_base' or '_action'.");
                continue;
            }

            var refBody = isAction ? neutralAction : neutralBase;
            if (refBody is not null)
                ValidateLayerSubsetMatchesBody(info, refBody, problems);

            if (string.Equals(info.Layer, "weapon", StringComparison.Ordinal))
                ValidateWeaponAttackStyle(info, isAction, problems);
        }

        Assert.True(problems.Count == 0, "Present protagonist sheet contract violations:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void ProtagonistBodyVariants_AllSixExistWithCompleteClips()
    {
        string root = FindRepoRoot();
        string dir = ResolveProtagonistFolder(root);
        double cameraPitch = ReadCameraPitch(root);

        var variants = new List<string> { "neutral" };
        variants.AddRange(LoadClassPaletteVariants(root));
        Assert.Equal(6, variants.Count);

        var problems = new List<string>();
        int? sharedGroundOffset = null;

        foreach (string variant in variants)
        {
            var baseSheet = LoadSheetInfo(dir, $"body_{variant}_base", problems);
            if (baseSheet is not null)
            {
                ValidateCommonSheetRules(baseSheet, cameraPitch, ref sharedGroundOffset, problems);
                if (!string.Equals(baseSheet.Layer, "body", StringComparison.Ordinal))
                    problems.Add($"{baseSheet.FileStem}: expected layer='body', got '{baseSheet.Layer ?? "<null>"}'.");
                if (!string.Equals(baseSheet.Variant, variant, StringComparison.Ordinal))
                    problems.Add($"{baseSheet.FileStem}: expected variant='{variant}', got '{baseSheet.Variant ?? "<null>"}'.");
                if (baseSheet.CellWidth != 128 || baseSheet.CellHeight != 128)
                    problems.Add($"{baseSheet.FileStem}: base body cell must be 128x128, got {baseSheet.CellWidth}x{baseSheet.CellHeight}.");

                foreach (var (anim, frames, fps, loop) in RequiredBaseClips)
                {
                    foreach (string d in DrawnDirections)
                    {
                        string clipName = $"{anim}_{d}";
                        if (!baseSheet.Clips.TryGetValue(clipName, out var clip))
                        {
                            problems.Add($"{baseSheet.FileStem}: missing required base clip '{clipName}'.");
                            continue;
                        }
                        if (clip.Frames != frames || Math.Abs(clip.Fps - fps) > 1e-3 || clip.Loop != loop)
                            problems.Add($"{baseSheet.FileStem}/{clipName}: expected {frames}f@{fps}fps loop={loop}, got {clip.Frames}f@{clip.Fps}fps loop={clip.Loop}.");
                    }
                }
            }

            var actionSheet = LoadSheetInfo(dir, $"body_{variant}_action", problems);
            if (actionSheet is not null)
            {
                ValidateCommonSheetRules(actionSheet, cameraPitch, ref sharedGroundOffset, problems);
                if (!string.Equals(actionSheet.Layer, "body", StringComparison.Ordinal))
                    problems.Add($"{actionSheet.FileStem}: expected layer='body', got '{actionSheet.Layer ?? "<null>"}'.");
                if (!string.Equals(actionSheet.Variant, variant, StringComparison.Ordinal))
                    problems.Add($"{actionSheet.FileStem}: expected variant='{variant}', got '{actionSheet.Variant ?? "<null>"}'.");
                if (actionSheet.CellWidth != 192 || actionSheet.CellHeight != 192)
                    problems.Add($"{actionSheet.FileStem}: action body cell must be 192x192, got {actionSheet.CellWidth}x{actionSheet.CellHeight}.");

                foreach (string anim in RequiredActionClips)
                {
                    foreach (string d in DrawnDirections)
                    {
                        string clipName = $"{anim}_{d}";
                        if (!actionSheet.Clips.TryGetValue(clipName, out var clip))
                        {
                            problems.Add($"{actionSheet.FileStem}: missing required action clip '{clipName}'.");
                            continue;
                        }
                        if (clip.Frames != 6 || Math.Abs(clip.Fps - 12.0) > 1e-3 || clip.Loop)
                            problems.Add($"{actionSheet.FileStem}/{clipName}: expected 6f@12fps loop=false, got {clip.Frames}f@{clip.Fps}fps loop={clip.Loop}.");
                        if (!clip.Events.Any(e => e.Frame == 3 && string.Equals(e.Name, "impact", StringComparison.Ordinal)))
                            problems.Add($"{actionSheet.FileStem}/{clipName}: missing I-18 event 'impact' at frame 3.");
                    }
                }
            }
        }

        Assert.True(problems.Count == 0,
            "Protagonist full-pack body contract failed (depends on complete Codex 3D delivery):\n" + string.Join("\n", problems));
    }

    [Fact]
    public void ProtagonistEquipmentItems_AllDatabaseEquipmentHaveValidBaseAndActionSheets()
    {
        string root = FindRepoRoot();
        string dir = ResolveProtagonistFolder(root);
        double cameraPitch = ReadCameraPitch(root);

        var problems = new List<string>();
        int? sharedGroundOffset = null;

        var neutralBase = LoadSheetInfo(dir, "body_neutral_base", problems);
        var neutralAction = LoadSheetInfo(dir, "body_neutral_action", problems);
        if (neutralBase is not null)
            ValidateCommonSheetRules(neutralBase, cameraPitch, ref sharedGroundOffset, problems);
        if (neutralAction is not null)
            ValidateCommonSheetRules(neutralAction, cameraPitch, ref sharedGroundOffset, problems);

        var equipment = LoadEquipmentItems(root);
        Assert.NotEmpty(equipment);

        foreach (var (itemId, slot) in equipment)
        {
            var baseSheet = LoadSheetInfo(dir, $"item_{itemId}_base", problems);
            var actionSheet = LoadSheetInfo(dir, $"item_{itemId}_action", problems);

            if (baseSheet is not null)
            {
                ValidateCommonSheetRules(baseSheet, cameraPitch, ref sharedGroundOffset, problems);
                ValidateItemIdentity(baseSheet, itemId, slot, problems);
                if (neutralBase is not null)
                    ValidateLayerSubsetMatchesBody(baseSheet, neutralBase, problems);
                if (string.Equals(slot, "weapon", StringComparison.Ordinal))
                    ValidateWeaponAttackStyle(baseSheet, isAction: false, problems);
            }

            if (actionSheet is not null)
            {
                ValidateCommonSheetRules(actionSheet, cameraPitch, ref sharedGroundOffset, problems);
                ValidateItemIdentity(actionSheet, itemId, slot, problems);
                if (neutralAction is not null)
                    ValidateLayerSubsetMatchesBody(actionSheet, neutralAction, problems);

                if (string.Equals(slot, "weapon", StringComparison.Ordinal))
                {
                    ValidateWeaponAttackStyle(actionSheet, isAction: true, problems);
                    if (baseSheet is not null
                        && !string.IsNullOrEmpty(baseSheet.AttackStyle)
                        && !string.IsNullOrEmpty(actionSheet.AttackStyle)
                        && !string.Equals(baseSheet.AttackStyle, actionSheet.AttackStyle, StringComparison.Ordinal))
                    {
                        problems.Add($"item_{itemId}: attack_style mismatch between base ('{baseSheet.AttackStyle}') and action ('{actionSheet.AttackStyle}').");
                    }
                }
                else
                {
                    // ADR 0001 §5.1: outfits and talismans carry all action clips.
                    foreach (string anim in RequiredActionClips)
                    {
                        foreach (string d in DrawnDirections)
                        {
                            string clipName = $"{anim}_{d}";
                            if (!actionSheet.Clips.ContainsKey(clipName))
                                problems.Add($"{actionSheet.FileStem}: {slot} missing action clip '{clipName}'.");
                        }
                    }
                }
            }
        }

        Assert.True(problems.Count == 0,
            "Protagonist full-pack equipment contract failed (depends on complete Codex 3D delivery):\n" + string.Join("\n", problems));
    }

    private static string ResolveProtagonistFolder(string root)
    {
        var catalog = LoadCatalog(root);
        Assert.True(catalog.TryGetValue(ProtagonistAssetId, out var entry), $"Catalog missing '{ProtagonistAssetId}'.");
        Assert.False(Path.HasExtension(entry.Path.TrimEnd('/', '\\')),
            $"'{ProtagonistAssetId}' must be a folder entry pointing to Content/Sprites/Characters/Protagonist/.");
        string dir = Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(Directory.Exists(dir), $"Protagonist folder missing: {dir}");
        return dir;
    }

    private static double ReadCameraPitch(string root)
    {
        using var cam = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Content", "Rendering", "camera.json")));
        return cam.RootElement.GetProperty("pitch_deg").GetDouble();
    }

    private static List<string> LoadClassPaletteVariants(string root)
    {
        using var conn = OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT palette_variant FROM classes ORDER BY palette_variant;";
        using var r = cmd.ExecuteReader();
        var list = new List<string>();
        while (r.Read())
            list.Add(r.GetString(0));
        return list;
    }

    private static List<(string Id, string Slot)> LoadEquipmentItems(string root)
    {
        using var conn = OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, equipment_slot FROM items WHERE item_type = 'equipment' ORDER BY id;";
        using var r = cmd.ExecuteReader();
        var list = new List<(string, string)>();
        while (r.Read())
            list.Add((r.GetString(0), r.GetString(1)));
        return list;
    }

    private static SheetInfo? LoadSheetInfo(string dir, string stem, List<string> problems)
    {
        string pngPath = Path.Combine(dir, stem + ".png");
        string jsonPath = Path.Combine(dir, stem + ".json");
        bool missing = false;
        if (!File.Exists(pngPath))
        {
            problems.Add($"Missing PNG: {stem}.png");
            missing = true;
        }
        if (!File.Exists(jsonPath))
        {
            problems.Add($"Missing JSON: {stem}.json");
            missing = true;
        }
        if (missing)
            return null;

        var (pngW, pngH) = ReadPngSize(pngPath);
        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        var m = doc.RootElement;

        var clips = new Dictionary<string, ClipSpec>(StringComparer.Ordinal);
        foreach (var a in m.GetProperty("animations").EnumerateArray())
        {
            string name = a.GetProperty("name").GetString()!;
            int row = a.GetProperty("row").GetInt32();
            int col = a.TryGetProperty("col", out var colProp) ? colProp.GetInt32() : 0;
            int frames = a.GetProperty("frames").GetInt32();
            double fps = a.GetProperty("fps").GetDouble();
            bool loop = !a.TryGetProperty("loop", out var loopProp) || loopProp.GetBoolean();
            var events = new List<(int, string)>();
            if (a.TryGetProperty("events", out var evProp) && evProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in evProp.EnumerateArray())
                    events.Add((e.GetProperty("frame").GetInt32(), e.GetProperty("name").GetString()!));
            }
            clips[name] = new ClipSpec(name, row, col, frames, fps, loop, events);
        }

        return new SheetInfo(
            stem,
            pngW,
            pngH,
            m.GetProperty("cell_width").GetInt32(),
            m.GetProperty("cell_height").GetInt32(),
            m.GetProperty("world_height_m").GetDouble(),
            m.GetProperty("directions").GetInt32(),
            m.GetProperty("view_pitch_deg").GetDouble(),
            m.TryGetProperty("ground_offset_px", out var go) && go.ValueKind == JsonValueKind.Number ? go.GetInt32() : null,
            m.TryGetProperty("layer", out var ly) && ly.ValueKind == JsonValueKind.String ? ly.GetString() : null,
            m.TryGetProperty("variant", out var vr) && vr.ValueKind == JsonValueKind.String ? vr.GetString() : null,
            m.TryGetProperty("item_id", out var it) && it.ValueKind == JsonValueKind.String ? it.GetString() : null,
            m.TryGetProperty("attack_style", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() : null,
            clips);
    }

    private static void ValidateCommonSheetRules(
        SheetInfo info,
        double cameraPitch,
        ref int? sharedGroundOffset,
        List<string> problems)
    {
        if (info.PngWidth > MaxAtlasSizePx || info.PngHeight > MaxAtlasSizePx)
            problems.Add($"{info.FileStem}: atlas {info.PngWidth}x{info.PngHeight} exceeds {MaxAtlasSizePx} px.");
        if (info.CellWidth <= 0 || info.CellHeight <= 0 || info.PngWidth % info.CellWidth != 0 || info.PngHeight % info.CellHeight != 0)
            problems.Add($"{info.FileStem}: atlas {info.PngWidth}x{info.PngHeight} is not a clean multiple of cell {info.CellWidth}x{info.CellHeight}.");
        if (info.Directions != 8)
            problems.Add($"{info.FileStem}: expected directions=8, got {info.Directions}.");
        if (info.WorldHeightMeters < 1.75 * 0.98 || info.WorldHeightMeters > 1.75 * 1.02)
            problems.Add($"{info.FileStem}: world_height_m={info.WorldHeightMeters} outside 1.75 +/- 2%.");
        if (Math.Abs(info.ViewPitchDegrees - cameraPitch) > 5.0)
            problems.Add($"{info.FileStem}: |view_pitch_deg ({info.ViewPitchDegrees}) - camera pitch ({cameraPitch})| > 5.");

        if (info.GroundOffsetPx is null)
            problems.Add($"{info.FileStem}: missing ground_offset_px.");
        else if (sharedGroundOffset is null)
            sharedGroundOffset = info.GroundOffsetPx;
        else if (sharedGroundOffset.Value != info.GroundOffsetPx.Value)
            problems.Add($"{info.FileStem}: ground_offset_px={info.GroundOffsetPx} differs from expected {sharedGroundOffset}.");

        foreach (var clip in info.Clips.Values)
        {
            if (clip.Frames < 1 || clip.Col < 0 || clip.Row < 0)
                problems.Add($"{info.FileStem}/{clip.Name}: invalid row/col/frames ({clip.Row}, {clip.Col}, {clip.Frames}).");
            if ((clip.Col + clip.Frames) * info.CellWidth > info.PngWidth)
                problems.Add($"{info.FileStem}/{clip.Name}: col {clip.Col} + {clip.Frames} frames exceeds atlas width {info.PngWidth}.");
            if ((clip.Row + 1) * info.CellHeight > info.PngHeight)
                problems.Add($"{info.FileStem}/{clip.Name}: row {clip.Row} exceeds atlas height {info.PngHeight}.");
        }
    }

    private static void ValidateItemIdentity(SheetInfo info, string expectedItemId, string expectedSlot, List<string> problems)
    {
        if (!string.Equals(info.Layer, expectedSlot, StringComparison.Ordinal))
            problems.Add($"{info.FileStem}: expected layer='{expectedSlot}', got '{info.Layer ?? "<null>"}'.");
        if (!string.Equals(info.ItemId, expectedItemId, StringComparison.Ordinal))
            problems.Add($"{info.FileStem}: expected item_id='{expectedItemId}', got '{info.ItemId ?? "<null>"}'.");
    }

    private static void ValidateLayerSubsetMatchesBody(SheetInfo layer, SheetInfo body, List<string> problems)
    {
        if (layer.CellWidth != body.CellWidth || layer.CellHeight != body.CellHeight)
            problems.Add($"{layer.FileStem}: cell {layer.CellWidth}x{layer.CellHeight} differs from body {body.CellWidth}x{body.CellHeight}.");

        foreach (var (name, clip) in layer.Clips)
        {
            if (!body.Clips.TryGetValue(name, out var bodyClip))
            {
                problems.Add($"{layer.FileStem}: clip '{name}' is not present in {body.FileStem}.");
                continue;
            }
            if (clip.Frames != bodyClip.Frames)
                problems.Add($"{layer.FileStem}/{name}: frames={clip.Frames} differs from body ({bodyClip.Frames}).");
            if (Math.Abs(clip.Fps - bodyClip.Fps) > 1e-3)
                problems.Add($"{layer.FileStem}/{name}: fps={clip.Fps} differs from body ({bodyClip.Fps}).");
            if (clip.Loop != bodyClip.Loop)
                problems.Add($"{layer.FileStem}/{name}: loop={clip.Loop} differs from body ({bodyClip.Loop}).");
            if (!clip.Events.SequenceEqual(bodyClip.Events))
                problems.Add($"{layer.FileStem}/{name}: events differ from {body.FileStem}.");
        }
    }

    private static void ValidateWeaponAttackStyle(SheetInfo info, bool isAction, List<string> problems)
    {
        if (string.IsNullOrEmpty(info.AttackStyle) || !ValidAttackStyles.Contains(info.AttackStyle))
        {
            problems.Add($"{info.FileStem}: weapon must declare valid attack_style (swing|thrust|claws|blowgun|point), got '{info.AttackStyle ?? "<null>"}'.");
            return;
        }

        if (!isAction)
            return;

        foreach (string d in DrawnDirections)
        {
            string attackClip = $"attack_{info.AttackStyle}_{d}";
            if (!info.Clips.ContainsKey(attackClip))
                problems.Add($"{info.FileStem}: weapon action sheet missing '{attackClip}'.");

            string castClip = $"cast_{d}";
            if (!info.Clips.ContainsKey(castClip))
                problems.Add($"{info.FileStem}: weapon action sheet missing '{castClip}'.");
        }
    }
}
