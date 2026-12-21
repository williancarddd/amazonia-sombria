using System.Text.Json;
using System.Text.RegularExpressions;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

public sealed class ContentValidationTests
{
    internal readonly record struct ForbiddenRule(string Term, string Mode, string[] Exceptions);

    [Fact]
    public void Database_PassesForeignKeyAndIntegrityChecks()
    {
        string dbPath = EnsureContentDatabase();
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();

        using (var fk = conn.CreateCommand())
        {
            fk.CommandText = "PRAGMA foreign_key_check;";
            using var r = fk.ExecuteReader();
            Assert.False(r.Read(), "Foreign key violation detected in game_data.db.");
        }

        using (var integrity = conn.CreateCommand())
        {
            integrity.CommandText = "PRAGMA integrity_check;";
            Assert.Equal("ok", integrity.ExecuteScalar() as string);
        }
    }

    [Fact]
    public void PlayerFacingTexts_ContainNoForbiddenDictionaryWords()
    {
        string root = FindRepoRoot();
        var rules = LoadForbiddenWords(Path.Combine(root, "docs", "GDD_DICIONARIO.md"));
        Assert.NotEmpty(rules);

        var texts = CollectAllPlayerFacingTexts(root);
        Assert.NotEmpty(texts);

        var violations = new List<string>();
        foreach (var (source, text) in texts)
        {
            foreach (var rule in rules)
            {
                if (ContainsForbiddenTerm(text, rule))
                    violations.Add($"{source}: forbidden term '{rule.Term}' in \"{text}\"");
            }
        }

        Assert.True(violations.Count == 0, "Forbidden dictionary words found:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void FontAtlas_CoversAllPlayerFacingPtBrCharacters()
    {
        string root = FindRepoRoot();
        string fontJsonPath = Path.Combine(root, "Content", "Fonts", "font_ui.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(fontJsonPath));
        var glyphs = doc.RootElement.GetProperty("glyphs").EnumerateObject()
            .Select(p => p.Name[0])
            .ToHashSet();

        var missing = new HashSet<char>();
        foreach (var (_, text) in CollectAllPlayerFacingTexts(root))
        {
            foreach (char c in text)
            {
                if (!char.IsWhiteSpace(c) && !glyphs.Contains(c))
                    missing.Add(c);
            }
        }

        Assert.True(missing.Count == 0, "Characters missing from Content/Fonts/font_ui.json: " + string.Join(", ", missing));
    }

    [Fact]
    public void CameraConfig_SatisfiesInvariantI24ApparentSpriteHeight()
    {
        string root = FindRepoRoot();
        string camPath = Path.Combine(root, "Content", "Rendering", "camera.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(camPath));
        double pitchDeg = doc.RootElement.GetProperty("pitch_deg").GetDouble();
        double tiltFrac = doc.RootElement.GetProperty("billboard_tilt_fraction").GetDouble();

        double pitchRad = pitchDeg * Math.PI / 180.0;
        double ratio = Math.Cos((1.0 - tiltFrac) * pitchRad);
        Assert.True(ratio >= 0.90, $"I-24 violated: apparent sprite height ratio {ratio:F3} < 0.90.");

        // One-way scroll zoom inward on the player: never zooms out past distance_m.
        var camConfig = AmazoniaSombria.Client.Rendering.Camera.CameraConfig.Load(camPath);
        var cam = new AmazoniaSombria.Client.Rendering.Camera.TopDownCamera(camConfig, Microsoft.Xna.Framework.Vector3.Zero);
        Assert.Equal(camConfig.DistanceMeters, cam.TargetDistanceMeters, 3);
        cam.AdjustZoom(-240); // scroll down from default cannot zoom further out
        Assert.Equal(camConfig.DistanceMeters, cam.TargetDistanceMeters, 3);
        cam.AdjustZoom(360); // scroll up zooms inward toward the player
        Assert.True(cam.TargetDistanceMeters < camConfig.DistanceMeters);
        Assert.True(cam.TargetDistanceMeters >= cam.MinDistanceMeters);
        cam.AdjustZoom(24000); // clamped at min_distance_m
        Assert.Equal(cam.MinDistanceMeters, cam.TargetDistanceMeters, 3);
    }

    [Fact]
    public void AssetCatalog_IsValidAndDoneEntriesHaveLicenses()
    {
        string root = FindRepoRoot();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        var assets = doc.RootElement.GetProperty("assets");
        Assert.True(assets.GetArrayLength() > 0);

        foreach (var item in assets.EnumerateArray())
        {
            string id = item.GetProperty("id").GetString()!;
            string status = item.GetProperty("status").GetString()!;
            string license = item.GetProperty("license_or_source").GetString() ?? "";

            if (status is "done" or "reusable")
                Assert.False(string.IsNullOrWhiteSpace(license), $"Asset '{id}' is '{status}' without license_or_source.");
        }
    }

    [Fact]
    public void BalanceConstants_DefineBasicAttackAndDeathTimings()
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = EnsureContentDatabase(),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, value FROM balance_constants;";
        var constants = new Dictionary<string, double>(StringComparer.Ordinal);
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
                constants[r.GetString(0)] = r.GetDouble(1);
        }

        // RpgSessionController reads these at session start and fails fast when one is missing.
        string[] required =
        [
            "basic_attack_damage", "basic_attack_range_m", "basic_attack_arc_cos", "basic_attack_knockback_m",
            "basic_attack_windup_s", "basic_attack_cooldown_s", "player_death_sequence_s",
            "jump_distance_m", "jump_height_m", "jump_duration_s", "jump_cooldown_s",
        ];
        foreach (string id in required)
            Assert.True(constants.ContainsKey(id), $"Missing balance constant '{id}'.");

        Assert.True(constants["basic_attack_windup_s"] < constants["basic_attack_cooldown_s"],
            "basic_attack_windup_s must be shorter than basic_attack_cooldown_s so a swing resolves before the next one.");
        Assert.True(constants["player_death_sequence_s"] >= 0.0);
        Assert.True(constants["jump_distance_m"] > 0.0 && constants["jump_height_m"] > 0.0 && constants["jump_duration_s"] > 0.0 && constants["jump_cooldown_s"] >= 0.0);
    }

    [Fact]
    public void InputBindings_BornalRotateKeys_DefaultToQAndE_FitTheInputMaskAndAreLabelled()
    {
        var defaults = new AmazoniaSombria.Client.Input.InputBindings();
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.Q, defaults.GetKey(AmazoniaSombria.Client.Input.GameAction.RotatePreviewLeft));
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.E, defaults.GetKey(AmazoniaSombria.Client.Input.GameAction.RotatePreviewRight));

        // InputFrame keeps one bit per action in a ulong.
        Assert.True(Enum.GetValues<AmazoniaSombria.Client.Input.GameAction>().Length <= 64);

        // Settings (rebind list), the in-game Manual and the Bornal read these keys.
        string locPath = Path.Combine(FindRepoRoot(), "Content", "Localization", "pt-BR.json");
        var loc = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(locPath))!;
        foreach (string key in new[] { "ui.key.RotatePreviewLeft", "ui.key.RotatePreviewRight", "ui.manual.bag_rotate_desc",
                     "ui.bag.rotate_hint", "ui.bag.action_unequip" })
            Assert.True(loc.ContainsKey(key), $"Missing localization key '{key}'.");
    }

    [Fact]
    public void InputBindings_DefaultsAndLegacyDodgeMigration_UseLeftControlAndSpace()
    {
        var defaults = new AmazoniaSombria.Client.Input.InputBindings();
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.LeftControl, defaults.GetKey(AmazoniaSombria.Client.Input.GameAction.Dodge));
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.Space, defaults.GetKey(AmazoniaSombria.Client.Input.GameAction.Jump));

        // Pre-Jump saved settings with old Dodge=Space migrate to LeftControl while preserving other custom keys.
        var migrated = new AmazoniaSombria.Client.Input.InputBindings();
        migrated.Import(new Dictionary<string, string>
        {
            ["Dodge"] = "Space",
            ["Interact"] = "G",
        });
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.LeftControl, migrated.GetKey(AmazoniaSombria.Client.Input.GameAction.Dodge));
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.Space, migrated.GetKey(AmazoniaSombria.Client.Input.GameAction.Jump));
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.G, migrated.GetKey(AmazoniaSombria.Client.Input.GameAction.Interact));

        // Explicit custom rebind to Space after Jump exists is respected (Enter is a reserved menu key, so V here).
        var custom = new AmazoniaSombria.Client.Input.InputBindings();
        custom.Import(new Dictionary<string, string>
        {
            ["Dodge"] = "Space",
            ["Jump"] = "V",
        });
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.Space, custom.GetKey(AmazoniaSombria.Client.Input.GameAction.Dodge));
        Assert.Equal(Microsoft.Xna.Framework.Input.Keys.V, custom.GetKey(AmazoniaSombria.Client.Input.GameAction.Jump));
    }

    [Fact]
    public void TitleBackdrop_LayersNeverRevealCanvasEdgesAndAnchorsFitCanvas()
    {
        string root = FindRepoRoot();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Content", "UI", "Title", "title_backdrop.json")));
        var c = doc.RootElement;
        double canvasW = c.GetProperty("canvas_width").GetDouble();
        double canvasH = c.GetProperty("canvas_height").GetDouble();
        double margin = c.GetProperty("view_cover_margin").GetDouble();
        double parallaxX = c.GetProperty("parallax_px")[0].GetDouble();
        double parallaxY = c.GetProperty("parallax_px")[1].GetDouble();

        // Cover scaling at 16:9 hides (1 - 1/margin) of the canvas, split between both sides.
        double hiddenX = canvasW * (1.0 - 1.0 / margin) * 0.5;
        double hiddenY = canvasH * (1.0 - 1.0 / margin) * 0.5;
        foreach (var layer in c.GetProperty("layers").EnumerateArray())
        {
            double depth = layer.GetProperty("depth").GetDouble();
            double swayPeak = layer.GetProperty("sway_px").GetDouble() * 1.35; // TitleBackdrop sway = sin + 0.35 sin
            string file = layer.GetProperty("file").GetString()!;
            Assert.True(parallaxX * depth + swayPeak <= hiddenX, $"{file}: horizontal offset exceeds the {hiddenX:F1} px cover margin.");
            Assert.True(parallaxY * depth <= hiddenY, $"{file}: vertical offset exceeds the {hiddenY:F1} px cover margin.");
        }

        foreach (string anchor in new[] { "fire", "protagonist", "eyes" })
        {
            var a = c.GetProperty(anchor);
            double x = a.GetProperty("x").GetDouble(), y = a.GetProperty("y").GetDouble();
            Assert.True(x >= 0 && x <= canvasW && y >= 0 && y <= canvasH, $"Anchor '{anchor}' ({x}, {y}) lies outside the canvas.");
        }
    }

    [Fact]
    public void EnemySpritesheets_DoneEntriesHaveRequiredClips()
    {
        string root = FindRepoRoot();
        using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        var entries = catalog.RootElement.GetProperty("assets").EnumerateArray()
            .ToDictionary(a => a.GetProperty("id").GetString()!, a => (Path: a.GetProperty("path").GetString()!, Status: a.GetProperty("status").GetString()!));

        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = EnsureContentDatabase(),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, sprite_asset_id FROM enemies WHERE is_boss = 0 AND sprite_asset_id IS NOT NULL;";
        var checkedSheets = 0;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            string enemyId = r.GetString(0), assetId = r.GetString(1);
            if (!entries.TryGetValue(assetId, out var entry) || entry.Status != "done")
                continue; // art still pending: the game keeps the placeholder

            string png = Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(png), $"{enemyId}: catalog entry '{assetId}' is done but {entry.Path} is missing.");
            using var meta = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
            Assert.Equal(8, meta.RootElement.GetProperty("directions").GetInt32());
            var clips = meta.RootElement.GetProperty("animations").EnumerateArray().Select(a => a.GetProperty("name").GetString()!).ToHashSet();
            // §8.22: enemies need idle, patrol/run, alert, attack, hurt and death in the 5 drawn directions.
            foreach (string anim in new[] { "idle", "patrol", "alert", "attack", "hurt", "death" })
                foreach (string row in new[] { "s", "se", "e", "ne", "n" })
                    Assert.True(clips.Contains($"{anim}_{row}"), $"{enemyId}: missing clip '{anim}_{row}'.");
            checkedSheets++;
        }
        Assert.True(checkedSheets > 0, "Expected at least one enemy spritesheet marked done.");
    }

    [Fact]
    public void PathBoundWeapons_FitTheirPathAndReachAnEnabledClass()
    {
        // D30: each class's starting weapon must be wearable by that class, and every path-bound weapon a
        // shop sells must belong to an enabled class (otherwise no player could ever see or wield it).
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = EnsureContentDatabase(),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();

        var problems = new List<string>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT c.id, c.starting_weapon_id, i.required_class_id
                FROM classes c JOIN items i ON i.id = c.starting_weapon_id
                WHERE i.required_class_id IS NOT NULL AND i.required_class_id <> c.id;
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
                problems.Add($"{r.GetString(0)}: starting weapon '{r.GetString(1)}' belongs to '{r.GetString(2)}'.");
        }
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT si.shop_id, si.item_id, i.required_class_id
                FROM shop_inventory si
                JOIN items i ON i.id = si.item_id
                JOIN classes c ON c.id = i.required_class_id
                WHERE c.is_enabled = 0;
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
                problems.Add($"{r.GetString(0)}: sells '{r.GetString(1)}' for disabled class '{r.GetString(2)}'.");
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Weapons_HaveValidCombatRangeAndVfxProfilesAlignedWithProtagonistActionSheets()
    {
        // D34/D35: every weapon declares combat_range ('melee' | 'ranged') and a valid effect_json
        // (vfx_profile, hit_weight, optional balance_constants keys). Ranged weapons must use either
        // attack_blowgun or have cast_* clips on their action sheet (e.g. storm_staff).
        string root = FindRepoRoot();
        string protagonistDir = Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist");

        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = EnsureContentDatabase(),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();

        var balanceKeys = new HashSet<string>(StringComparer.Ordinal);
        using (var bcCmd = conn.CreateCommand())
        {
            bcCmd.CommandText = "SELECT id FROM balance_constants;";
            using var r = bcCmd.ExecuteReader();
            while (r.Read())
                balanceKeys.Add(r.GetString(0));
        }

        var problems = new List<string>();
        int weaponCount = 0;

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT id, equipment_slot, combat_range, effect_json FROM items ORDER BY id;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                string id = r.GetString(0);
                string? slot = r.IsDBNull(1) ? null : r.GetString(1);
                string? combatRange = r.IsDBNull(2) ? null : r.GetString(2);
                string effectJson = r.GetString(3);

                if (string.Equals(slot, "weapon", StringComparison.Ordinal))
                {
                    weaponCount++;
                    if (combatRange is not ("melee" or "ranged"))
                    {
                        problems.Add($"{id}: weapon must declare combat_range 'melee' or 'ranged', got '{combatRange ?? "<null>"}'.");
                        continue;
                    }

                    using (var fxDoc = JsonDocument.Parse(effectJson))
                    {
                        var rootEl = fxDoc.RootElement;
                        if (!rootEl.TryGetProperty("vfx_profile", out var vp) || string.IsNullOrWhiteSpace(vp.GetString()))
                            problems.Add($"{id}: weapon effect_json missing non-empty 'vfx_profile'.");
                        if (!rootEl.TryGetProperty("hit_weight", out var hw) || hw.GetString() is not ("light" or "medium" or "heavy"))
                            problems.Add($"{id}: weapon effect_json missing valid 'hit_weight' ('light'|'medium'|'heavy').");

                        foreach (string keyProp in new[] { "range_key", "projectile_speed_key", "projectile_range_key" })
                        {
                            if (rootEl.TryGetProperty(keyProp, out var kp) && kp.GetString() is { Length: > 0 } k && !balanceKeys.Contains(k))
                                problems.Add($"{id}: effect_json.{keyProp} references missing balance_constant '{k}'.");
                        }
                    }

                    string actionJson = Path.Combine(protagonistDir, $"item_{id}_action.json");
                    if (File.Exists(actionJson))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(actionJson));
                        string? style = doc.RootElement.TryGetProperty("attack_style", out var s) ? s.GetString() : null;
                        bool hasCastClip = doc.RootElement.GetProperty("animations")
                            .EnumerateArray()
                            .Any(a => string.Equals(a.GetProperty("name").GetString(), "cast_s", StringComparison.Ordinal));

                        if (string.Equals(style, "blowgun", StringComparison.Ordinal) &&
                            !string.Equals(combatRange, "ranged", StringComparison.Ordinal))
                        {
                            problems.Add($"{id}: blowgun action sheet must declare combat_range='ranged'.");
                        }
                        else if (string.Equals(combatRange, "ranged", StringComparison.Ordinal) &&
                                 !string.Equals(style, "blowgun", StringComparison.Ordinal) &&
                                 !hasCastClip)
                        {
                            problems.Add($"{id}: ranged non-blowgun weapon requires cast_* clips on its action sheet.");
                        }
                    }
                }
                else if (combatRange is not null)
                {
                    problems.Add($"{id}: non-weapon (slot='{slot ?? "<null>"}') must not set combat_range ('{combatRange}').");
                }
            }
        }

        Assert.True(weaponCount >= 7, $"Expected at least 7 weapons in items table, found {weaponCount}.");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void MasterKaueRevealedMood_AppearsOnlyInM8Confession()
    {
        // D20: portrait_master_kaue_revealed must never fire before M8 (e.g. M6 dlg_m6_outro stays 'dark').
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = EnsureContentDatabase(),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT dialogue_id FROM dialogue_lines WHERE portrait_mood = 'revealed' ORDER BY dialogue_id;";
        var dialogues = new List<string>();
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
                dialogues.Add(r.GetString(0));
        }

        // The confession and the fall of Kaue (the boss scene that follows it) are the only M8 scenes that show it.
        Assert.Equal(["dlg_m8_confession", "dlg_m8_fall"], dialogues);
    }

    private static List<(string Source, string Text)> CollectAllPlayerFacingTexts(string root)
    {
        var result = new List<(string, string)>();

        string locPath = Path.Combine(root, "Content", "Localization", "pt-BR.json");
        var loc = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(locPath))!;
        foreach (var (k, v) in loc)
            result.Add(($"pt-BR.json:{k}", v));

        string dbPath = EnsureContentDatabase();
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conn.Open();

        (string Table, string[] Cols)[] queries =
        [
            ("elements", ["display_name", "description"]),
            ("items", ["display_name", "description"]),
            ("classes", ["display_name", "fantasy_summary"]),
            ("skills", ["display_name", "description"]),
            ("zones", ["display_name", "description"]),
            ("campfires", ["display_name"]),
            ("npcs", ["display_name", "title"]),
            ("missions", ["display_name", "summary"]),
            ("mission_objectives", ["display_text"]),
            ("dialogues", ["journal_entry_text"]),
            ("dialogue_lines", ["text"]),
            ("shops", ["display_name"]),
            ("enemies", ["display_name"]),
            ("difficulty_presets", ["display_name"]),
        ];

        foreach (var (table, cols) in queries)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT id, {string.Join(", ", cols)} FROM {table}";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                string id = r.GetValue(0).ToString() ?? "";
                for (int i = 0; i < cols.Length; i++)
                {
                    if (!r.IsDBNull(i + 1))
                        result.Add(($"{table}.{id}.{cols[i]}", r.GetString(i + 1)));
                }
            }
        }

        return result;
    }

    internal static List<ForbiddenRule> LoadForbiddenWords(string dictionaryPath)
    {
        string content = File.ReadAllText(dictionaryPath);
        int start = content.IndexOf("<!-- forbidden-words:begin -->", StringComparison.Ordinal);
        int end = content.IndexOf("<!-- forbidden-words:end -->", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "forbidden-words block not found in GDD_DICIONARIO.md");

        string block = content[start..end];
        var rules = new List<ForbiddenRule>();
        foreach (string raw in block.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') ||
                line.StartsWith("```", StringComparison.Ordinal) ||
                line.StartsWith("<!--", StringComparison.Ordinal))
                continue;

            var parts = line.Split('|');
            if (parts.Length < 2) continue;

            string term = parts[0].Trim();
            string mode = parts[1].Trim();
            string[] exceptions = parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2])
                ? parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : [];
            rules.Add(new ForbiddenRule(term, mode, exceptions));
        }

        return rules;
    }

    internal static bool ContainsForbiddenTerm(string text, ForbiddenRule rule)
    {
        string scrubbed = text;
        foreach (string ex in rule.Exceptions)
            scrubbed = scrubbed.Replace(ex, " ", StringComparison.OrdinalIgnoreCase);

        var options = rule.Mode.EndsWith("-case", StringComparison.Ordinal)
            ? RegexOptions.None
            : RegexOptions.IgnoreCase;

        string pattern = $@"(?<![\p{{L}}\p{{Nd}}]){Regex.Escape(rule.Term)}(?![\p{{L}}\p{{Nd}}])";
        return Regex.IsMatch(scrubbed, pattern, options);
    }

    /// <summary>
    /// The committed content database, opened read-only by the tests. Tests never write into the tree (R3-09): a missing
    /// file fails with the command that builds it instead of being created here.
    /// </summary>
    private static string EnsureContentDatabase()
    {
        string dbPath = Path.Combine(FindRepoRoot(), "Content", "Data", "game_data.db");
        if (!File.Exists(dbPath))
            throw new FileNotFoundException("Content/Data/game_data.db missing: run `dotnet run --project tools/DataBuilder`.", dbPath);
        return dbPath;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AmazoniaSombria.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing AmazoniaSombria.sln.");
    }
}
