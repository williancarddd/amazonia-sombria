using System.Text.Json;
using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Data.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The D28 authoring classes of the Tiled world against their sources: atmosphere presets (I-29), hand-placed sound
/// emitters and pickups (I-15), one Clue per Fear Trace (I-28) and sprite variants that exist in their sheets.
/// </summary>
public sealed class MapAuthoringContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly string PresetsFile = Path.Combine(Root, "Content", "Rendering", "atmospheres.json");

    private static readonly Lazy<WorldLayout> World = new(() => ContentTestSupport.ReadWorldWithoutWarnings(Root));

    private static readonly string[] Schedules = ["always", "daylight", "nightfall"];

    private static readonly Dictionary<string, CueDefinition> Cues =
        SoundCatalog.Sfx.Concat(SoundCatalog.Ambience).ToDictionary(c => c.Id, StringComparer.Ordinal);

    [Fact]
    public void Atmosphere_presets_are_complete_and_their_beds_are_non_directional()
    {
        var presets = AtmospherePresets.Load(PresetsFile); // throws on a missing field or a missing 'default' (I-29)
        foreach (var preset in presets.All)
        {
            var s = preset.State;
            foreach (float v in new[] { s.FogTint.X, s.FogTint.Y, s.FogTint.Z, s.SunTint.X, s.SunTint.Y, s.SunTint.Z,
                         s.AmbientTint.X, s.AmbientTint.Y, s.AmbientTint.Z, s.FogDistanceMult })
                Assert.InRange(v, 0.05f, 2f);

            foreach (string? bed in new[] { preset.BedDayCue, preset.BedNightCue })
            {
                if (string.IsNullOrEmpty(bed))
                    continue;
                Assert.True(Cues.TryGetValue(bed, out var cue), $"preset '{preset.Id}': '{bed}' is not a cue of SoundCatalog.");
                Assert.True(cue!.Bus == AudioBus.Ambience && !cue.Spatial,
                    $"preset '{preset.Id}': bed '{bed}' must be a non-directional ambience cue (§8.24.2).");
            }
        }
    }

    [Fact]
    public void Atmosphere_areas_and_emitters_cite_existing_presets_and_positional_cues()
    {
        var presets = AtmospherePresets.Load(PresetsFile);
        Assert.NotEmpty(World.Value.Atmospheres);
        Assert.All(World.Value.Atmospheres, a =>
            Assert.True(presets.Find(a.PresetId) is not null, $"atmosphere '{a.Shape.Name}': unknown preset '{a.PresetId}'"));

        Assert.All(World.Value.AmbientEmitters, e =>
        {
            Assert.True(Cues.TryGetValue(e.CueId, out var cue), $"emitter in {e.ZoneId}: unknown cue '{e.CueId}'");
            Assert.True(cue!.Spatial, $"emitter in {e.ZoneId}: '{e.CueId}' is a bed, not a positional cue");
            Assert.Contains(e.Schedule, Schedules);
        });
    }

    [Fact]
    public void Every_fear_trace_has_exactly_one_clue_on_the_map()
    {
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id FROM dialogues WHERE trigger_type = 'fear_clue'";
        var traces = new List<string>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
                traces.Add(reader.GetString(0));
        }

        var clues = World.Value.Clues.Select(c => c.DialogueId).ToList();
        Assert.Equal(traces.OrderBy(t => t, StringComparer.Ordinal), clues.OrderBy(c => c, StringComparer.Ordinal)); // I-28
    }

    [Fact]
    public void Pickups_cite_items_with_a_world_sprite_and_mission_pickups_sit_in_their_mission_zone()
    {
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);
        var sprites = ReadPairs(db, "SELECT id, world_sprite_asset_id FROM items");
        var missionZones = ReadPairs(db, "SELECT id, zone_id FROM missions");

        Assert.NotEmpty(World.Value.Pickups);
        Assert.Equal(World.Value.Pickups.Count, World.Value.Pickups.Select(p => p.Key).Distinct().Count());
        foreach (var p in World.Value.Pickups)
        {
            Assert.True(sprites.TryGetValue(p.ItemId, out var sprite), $"pickup '{p.Key}': unknown item '{p.ItemId}'");
            Assert.False(string.IsNullOrEmpty(sprite), $"pickup '{p.Key}': item '{p.ItemId}' has no world_sprite_asset_id");
            if (p.MissionId is not null)
            {
                Assert.True(missionZones.TryGetValue(p.MissionId, out var zone), $"pickup '{p.Key}': unknown mission '{p.MissionId}'");
                Assert.Equal(zone, p.ZoneId);
            }
        }
    }

    [Fact]
    public void Sprite_variants_exist_in_their_sheets()
    {
        var catalog = ContentTestSupport.LoadCatalog(Root);
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);
        var sprites = ReadPairs(db, "SELECT id, world_sprite_asset_id FROM items");

        var uses = World.Value.Props.Where(p => p.Variant is not null).Select(p => (p.AssetId, p.Variant!, p.Name))
            .Concat(World.Value.Pickups.Where(p => p.Variant is not null).Select(p => (sprites[p.ItemId]!, p.Variant!, p.Key)));
        foreach (var (assetId, variant, owner) in uses)
        {
            string sheet = Path.Combine(Root, catalog[assetId].Path);
            var clips = Clips(Path.ChangeExtension(sheet, ".json"));
            string decals = sheet.Replace("_sheet.png", "_decals_sheet.png", StringComparison.Ordinal);
            if (File.Exists(Path.ChangeExtension(decals, ".json")))
                clips.UnionWith(Clips(Path.ChangeExtension(decals, ".json")));
            Assert.True(clips.Contains(variant), $"'{owner}': variant '{variant}' is not an animation of '{assetId}' (nor of its decals)");
        }
    }

    [Fact]
    public void Atmosphere_blends_smoothly_across_a_border()
    {
        // Two biomes side by side: halfway through the blend band the fog is between the two presets.
        var presets = AtmospherePresets.Load(PresetsFile);
        var igapo = new AtmosphereAreaLayout("season_igapo",
            new WorldShape("igapo", [new(100, 0), new(200, 0), new(200, 100), new(100, 100)]), "igapo", 40f);
        var field = new AtmosphereField([igapo], presets);

        float inside = field.Target(150, 50).FogDistanceMult;
        float halfway = field.Target(80, 50).FogDistanceMult;
        float outside = field.Target(50, 50).FogDistanceMult;
        Assert.Equal(presets.Find("igapo")!.State.FogDistanceMult, inside, 3);
        Assert.Equal(presets.Default.State.FogDistanceMult, outside, 3);
        Assert.InRange(halfway, inside + 0.05f, outside - 0.05f);

        field.Target(80, 50);
        Assert.Equal(1f, field.Beds.Day("amb.forest") + field.Beds.Day("amb.jungle.storm"), 3); // bed weights sum to 1
    }

    private static Dictionary<string, string?> ReadPairs(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var pairs = new Dictionary<string, string?>(StringComparer.Ordinal);
        while (reader.Read())
            pairs[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
        return pairs;
    }

    private static HashSet<string> Clips(string jsonPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        return doc.RootElement.GetProperty("animations").EnumerateArray()
            .Select(a => a.GetProperty("name").GetString()!).ToHashSet(StringComparer.Ordinal);
    }
}
