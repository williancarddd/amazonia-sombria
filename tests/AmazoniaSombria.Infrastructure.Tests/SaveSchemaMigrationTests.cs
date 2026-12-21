using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Infrastructure.Sqlite;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

/// <summary>
/// The ordered save migrations (V33) against one frozen fixture per historical schema version (Fixtures/save_schema_vN.sql).
/// </summary>
public sealed class SaveSchemaMigrationTests
{
    private static readonly int[] Versions = [2, 3, 4, 5, 6, 7, 8];

    public static TheoryData<int> HistoricalVersions
    {
        get
        {
            var data = new TheoryData<int>();
            foreach (int version in Versions)
                data.Add(version);
            return data;
        }
    }

    [Fact]
    public void Every_version_below_the_current_one_has_exactly_one_step()
    {
        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveSchemaMigrations.LatestVersion);
        Assert.Equal(Enumerable.Range(SaveSchemaMigrations.FirstUpgradableVersion, SchemaBootstrap.CurrentSaveSchemaVersion - SaveSchemaMigrations.FirstUpgradableVersion), Versions);
        foreach (int version in Versions)
            Assert.True(File.Exists(FixturePath(version)), $"missing fixture for save schema v{version}");
    }

    [Fact]
    public void A_new_file_gets_part_2_of_the_schema_and_the_current_version()
    {
        using var dir = new TempSaveDirectory();
        _ = new SqliteSaveRepository(dir.SaveFile);

        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveTestSupport.UserVersion(dir.SaveFile));
        using var conn = SaveTestSupport.Open(dir.SaveFile);
        Assert.Equal(FreshSchemaShape(), SaveTestSupport.SchemaShape(conn));
    }

    [Theory]
    [MemberData(nameof(HistoricalVersions))]
    public void Each_step_turns_its_version_into_exactly_the_next_one(int version)
    {
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, File.ReadAllText(FixturePath(version)));
        using var conn = SaveTestSupport.Open(dir.SaveFile);
        var rowsBefore = SaveTestSupport.RowCounts(conn);

        SaveSchemaMigrations.Upgrade(conn, version, version + 1);

        Assert.Equal(version + 1, SaveTestSupport.UserVersion(dir.SaveFile));
        var expected = version + 1 == SchemaBootstrap.CurrentSaveSchemaVersion ? FreshSchemaShape() : FixtureSchemaShape(version + 1);
        Assert.Equal(expected, SaveTestSupport.SchemaShape(conn));
        var rowsAfter = SaveTestSupport.RowCounts(conn);
        foreach (var (table, count) in rowsBefore)
            Assert.True(rowsAfter[table] == count, $"{table}: {count} rows before the step, {rowsAfter[table]} after");
    }

    [Theory]
    [MemberData(nameof(HistoricalVersions))]
    public void Every_historical_file_upgrades_to_the_current_schema_keeping_the_profile(int version)
    {
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, File.ReadAllText(FixturePath(version)));
        var log = new ListLog();

        var repo = new SqliteSaveRepository(dir.SaveFile, log);

        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveTestSupport.UserVersion(dir.SaveFile));
        Assert.False(repo.RecoveredFromCorruptFile);
        Assert.Contains(log.At(Core.Abstractions.LogLevel.Info), m => m.Contains($"from schema v{version}", StringComparison.Ordinal));
        using (var conn = SaveTestSupport.Open(dir.SaveFile))
            Assert.Equal(FreshSchemaShape(), SaveTestSupport.SchemaShape(conn));

        Assert.Equivalent(ExpectedFixtureProfile(version), repo.Load(1), strict: true);

        // The upgraded file takes current writes like a new one.
        var next = repo.Load(1)! with { SeasonNormalizedYear = 0.5f, LastAshRitePlayedSec = 3500, Tools = [] };
        repo.SaveSnapshot(next);
        Assert.Equivalent(next, repo.Load(1), strict: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(42)]
    public void A_version_this_build_cannot_upgrade_is_refused_and_the_file_is_kept(int version)
    {
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile,
            $"CREATE TABLE save_profiles (slot_index INTEGER PRIMARY KEY); INSERT INTO save_profiles VALUES (1); PRAGMA user_version = {version};");
        byte[] before = File.ReadAllBytes(dir.SaveFile);

        Assert.Throws<InvalidDataException>(() => new SqliteSaveRepository(dir.SaveFile));

        Assert.Equal(before, File.ReadAllBytes(dir.SaveFile));
        Assert.Empty(dir.OtherFiles());
    }

    [Fact]
    public void A_failing_step_leaves_the_file_at_its_old_version()
    {
        // A v5 file whose tools table already lost the column the v6 step drops: the step fails and rolls back whole.
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, BrokenV5Script());
        using var conn = SaveTestSupport.Open(dir.SaveFile);
        var shapeBefore = SaveTestSupport.SchemaShape(conn);

        Assert.ThrowsAny<Exception>(() => SaveSchemaMigrations.Upgrade(conn, 5));

        Assert.Equal(5, SaveTestSupport.UserVersion(dir.SaveFile));
        Assert.Equal(shapeBefore, SaveTestSupport.SchemaShape(conn));
    }

    [Fact]
    public void A_failing_step_is_refused_as_unreadable_never_quarantined_and_the_backup_is_kept()
    {
        // R2 (W2 review): the file passed integrity_check, so a step that throws is not corruption. The file stays at
        // its version, nothing is renamed .corrupt, and the copy taken before the column-dropping step is there.
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, BrokenV5Script());
        byte[] before = File.ReadAllBytes(dir.SaveFile);
        var log = new ListLog();

        var failure = Assert.Throws<InvalidDataException>(() => new SqliteSaveRepository(dir.SaveFile, log));

        Assert.IsType<Microsoft.Data.Sqlite.SqliteException>(failure.InnerException);
        Assert.Contains("upgrade from schema v5", failure.Message, StringComparison.Ordinal);
        Assert.Equal(5, SaveTestSupport.UserVersion(dir.SaveFile));
        Assert.Equal([dir.SaveFile + ".v5.bak"], dir.OtherFiles());
        Assert.Equal(before, File.ReadAllBytes(dir.SaveFile + ".v5.bak"));
        Assert.Empty(log.At(Core.Abstractions.LogLevel.Error)); // nothing was quarantined; the caller reports the failure

        // The next launch fails the same way and does not pile up copies of the same file.
        Assert.Throws<InvalidDataException>(() => new SqliteSaveRepository(dir.SaveFile));
        Assert.Equal([dir.SaveFile + ".v5.bak"], dir.OtherFiles());
    }

    [Fact]
    public void An_upgrade_that_drops_data_backs_the_file_up_first_and_never_overwrites_an_older_backup()
    {
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, File.ReadAllText(FixturePath(6)));
        byte[] original = File.ReadAllBytes(dir.SaveFile);
        byte[] olderBackup = "an older backup of another v6 file"u8.ToArray();
        File.WriteAllBytes(dir.SaveFile + ".v6.bak", olderBackup);

        _ = new SqliteSaveRepository(dir.SaveFile);

        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveTestSupport.UserVersion(dir.SaveFile));
        Assert.Equal(olderBackup, File.ReadAllBytes(dir.SaveFile + ".v6.bak"));
        Assert.Equal(original, File.ReadAllBytes(dir.SaveFile + ".v6-1.bak"));
        Assert.Equal([dir.SaveFile + ".v6-1.bak", dir.SaveFile + ".v6.bak"], dir.OtherFiles());
        Assert.True(SaveSchemaMigrations.RemovesData(2));
        Assert.False(SaveSchemaMigrations.RemovesData(SchemaBootstrap.CurrentSaveSchemaVersion));
    }

    [Fact]
    public void A_current_file_is_opened_without_a_backup()
    {
        using var dir = new TempSaveDirectory();
        _ = new SqliteSaveRepository(dir.SaveFile);
        _ = new SqliteSaveRepository(dir.SaveFile);

        Assert.Empty(dir.OtherFiles());
    }

    [Fact]
    public void The_v7_step_moves_hotbar_slots_5_and_6_to_the_first_free_slots_or_clears_them()
    {
        // V58: 4 hotbar slots. Slot 5 is placed before slot 6; with no free slot left the skill leaves the hotbar.
        using var dir = new TempSaveDirectory();
        string script = File.ReadAllText(FixturePath(6)).Replace("PRAGMA user_version = 6;", """
            INSERT INTO save_profiles (slot_index, profile_name, class_id, current_health, current_sap,
                current_zone_id, last_campfire_id, world_x, world_y, world_z)
            VALUES (2, 'Full', 'stone_warden', 100, 50, 'master_clearing', 'campfire_master_clearing', 0, 0, 0),
                   (3, 'Gaps', 'stone_warden', 100, 50, 'master_clearing', 'campfire_master_clearing', 0, 0, 0);
            INSERT INTO player_unlocked_skills (slot_index, skill_id, source_type, tree_node_id, hotbar_slot) VALUES
                (2, 'a1', 'skill_tree', NULL, 1), (2, 'a2', 'skill_tree', NULL, 2), (2, 'a3', 'skill_tree', NULL, 3),
                (2, 'a4', 'skill_tree', NULL, 4), (2, 'a5', 'skill_tree', 'node_a5', 5), (2, 'a6', 'village_gift', NULL, 6),
                (3, 'b2', 'skill_tree', NULL, 2), (3, 'z5', 'village_mastery', NULL, 5), (3, 'c6', 'skill_tree', NULL, 6),
                (3, 'idle', 'skill_tree', NULL, NULL);
            PRAGMA user_version = 6;
            """, StringComparison.Ordinal);
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, script);
        using var conn = SaveTestSupport.Open(dir.SaveFile);

        SaveSchemaMigrations.Upgrade(conn, 6, 7);

        Assert.Equal(
            [
                "1|basalt_stomp|skill_tree|stone_lv1_root|1",
                "1|gift_animals_pounce|village_gift|NULL|NULL",
                "1|ridge_fissure|skill_tree|stone_lv2_a|2",
                "2|a1|skill_tree|NULL|1",
                "2|a2|skill_tree|NULL|2",
                "2|a3|skill_tree|NULL|3",
                "2|a4|skill_tree|NULL|4",
                "2|a5|skill_tree|node_a5|NULL",
                "2|a6|village_gift|NULL|NULL",
                "3|b2|skill_tree|NULL|2",
                "3|c6|skill_tree|NULL|3",
                "3|idle|skill_tree|NULL|NULL",
                "3|z5|village_mastery|NULL|1",
            ],
            SaveTestSupport.Rows(conn, "SELECT slot_index, skill_id, source_type, tree_node_id, hotbar_slot FROM player_unlocked_skills ORDER BY slot_index, skill_id"));
        Assert.Empty(SaveTestSupport.Rows(conn, "SELECT name FROM sqlite_master WHERE name LIKE '%_v6%'"));
    }

    [Fact]
    public void A_v7_file_refuses_a_hotbar_slot_the_game_does_not_have()
    {
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        var snapshot = SaveTestSupport.FullSnapshot() with
        {
            UnlockedSkills = [new UnlockedSkillSnapshot("basalt_stomp", "skill_tree", "stone_lv1_root", 8)],
        };

        // A CHECK violation is not corruption: the write fails as a storage error and nothing is quarantined.
        Assert.Throws<SaveStorageException>(() => repo.CreateProfile(snapshot));
        Assert.False(repo.SlotExists(1));
        Assert.False(repo.RecoveredFromCorruptFile);
        Assert.DoesNotContain(dir.OtherFiles(), f => f.Contains(".corrupt", StringComparison.Ordinal));
    }

    [Fact]
    public void The_backup_reads_the_file_while_another_connection_holds_it_open_for_writing()
    {
        // Windows refuses a plain File.Copy/ReadAllBytes of a file SQLite holds open for writing (B1): the backup and
        // its same-bytes check must share the file. Another game window (or tool) keeps a read/write connection open.
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, BrokenV5Script());
        byte[] before = File.ReadAllBytes(dir.SaveFile);
        using var other = SaveTestSupport.Open(dir.SaveFile);
        Assert.Equal(5, SaveTestSupport.UserVersion(dir.SaveFile));

        Assert.Throws<InvalidDataException>(() => new SqliteSaveRepository(dir.SaveFile)); // backup taken, step fails
        Assert.Throws<InvalidDataException>(() => new SqliteSaveRepository(dir.SaveFile)); // same-bytes check reads it again

        Assert.Equal([dir.SaveFile + ".v5.bak"], dir.OtherFiles());
        Assert.Equal(before, File.ReadAllBytes(dir.SaveFile + ".v5.bak"));

        using var healthy = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(healthy.SaveFile, File.ReadAllText(FixturePath(6)));
        using var holder = SaveTestSupport.Open(healthy.SaveFile);
        _ = new SqliteSaveRepository(healthy.SaveFile);
        Assert.True(File.Exists(healthy.SaveFile + ".v6.bak"));
        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveTestSupport.UserVersion(healthy.SaveFile));
    }

    [Fact]
    public void A_file_locked_by_another_process_fails_fast_as_a_storage_failure()
    {
        // Opening runs on the game thread (boot and every Play retry): it must not wait the 30 s default for a lock.
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, File.ReadAllText(FixturePath(6)));
        using var other = SaveTestSupport.Open(dir.SaveFile);
        using (var lockCmd = other.CreateCommand())
        {
            lockCmd.CommandText = "BEGIN EXCLUSIVE;";
            lockCmd.ExecuteNonQuery();
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Throws<SaveStorageException>(() => new SqliteSaveRepository(dir.SaveFile));
        clock.Stop();

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"opening a locked file took {clock.Elapsed}");
        Assert.DoesNotContain(dir.OtherFiles(), f => !f.EndsWith("-journal", StringComparison.Ordinal));
        using (var rollback = other.CreateCommand())
        {
            rollback.CommandText = "ROLLBACK;";
            rollback.ExecuteNonQuery();
        }
        Assert.Equal(6, SaveTestSupport.UserVersion(dir.SaveFile));
    }

    [Fact]
    public void An_upgrade_another_instance_already_finished_does_nothing()
    {
        // Two game windows open the same old file: the second one re-reads user_version under the write lock.
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, File.ReadAllText(FixturePath(6)));
        using var first = SaveTestSupport.Open(dir.SaveFile);
        using var second = SaveTestSupport.Open(dir.SaveFile);

        Assert.True(SaveSchemaMigrations.Upgrade(first, 6));
        Assert.False(SaveSchemaMigrations.Upgrade(second, 6));

        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveTestSupport.UserVersion(dir.SaveFile));
        Assert.Equal(FreshSchemaShape(), SaveTestSupport.SchemaShape(second));
    }

    [Fact]
    public void Nothing_in_part_2_references_player_unlocked_skills()
    {
        // The v7 step rebuilds the table by renaming it away first, which is only safe while no foreign key, trigger or
        // view points at it. A schema change that adds one needs a different rebuild.
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, SchemaBootstrap.SaveSchemaSql);
        using var conn = SaveTestSupport.Open(dir.SaveFile);

        foreach (string table in SaveTestSupport.Rows(conn, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'"))
        {
            Assert.DoesNotContain(
                SaveTestSupport.Rows(conn, $"SELECT \"table\" FROM pragma_foreign_key_list('{table}')"),
                target => string.Equals(target, "player_unlocked_skills", StringComparison.OrdinalIgnoreCase));
        }
        Assert.Empty(SaveTestSupport.Rows(conn, "SELECT name FROM sqlite_master WHERE type IN ('trigger', 'view')"));
    }

    [Fact]
    public void The_schema_shape_sees_a_CHECK_that_differs_but_not_comments_or_spacing()
    {
        using var dir = new TempSaveDirectory();
        string sameLayout = Path.Combine(dir.Path, "a.db");
        string otherCheck = Path.Combine(dir.Path, "b.db");
        string spaced = Path.Combine(dir.Path, "c.db");
        SaveTestSupport.CreateFileFromScript(sameLayout, "CREATE TABLE t (x INTEGER CHECK (x BETWEEN 1 AND 4), s TEXT DEFAULT 'A b');");
        SaveTestSupport.CreateFileFromScript(otherCheck, "CREATE TABLE t (x INTEGER CHECK (x BETWEEN 1 AND 6), s TEXT DEFAULT 'A b');");
        SaveTestSupport.CreateFileFromScript(spaced, "CREATE TABLE IF NOT EXISTS \"t\" (\n  x   INTEGER  -- slot\n     CHECK(x BETWEEN 1 AND 4) ,\n  s TEXT DEFAULT 'A b'\n);");

        List<string> Shape(string path)
        {
            using var c = SaveTestSupport.Open(path);
            return SaveTestSupport.SchemaShape(c);
        }

        Assert.Equal(Shape(sameLayout), Shape(spaced));
        Assert.NotEqual(Shape(sameLayout), Shape(otherCheck));
        Assert.NotEqual(
            SaveTestSupport.NormalizeSql("CREATE TABLE t (s TEXT DEFAULT 'A b')"),
            SaveTestSupport.NormalizeSql("CREATE TABLE t (s TEXT DEFAULT 'a b')"));
    }

    /// <summary>The v5 fixture with the column the v6 step drops already gone, so that step fails.</summary>
    private static string BrokenV5Script() => File.ReadAllText(FixturePath(5)).Replace(
        "PRAGMA user_version = 5;",
        "ALTER TABLE player_tools DROP COLUMN is_equipped_quick; PRAGMA user_version = 5;",
        StringComparison.Ordinal);

    /// <summary>What every fixture holds in slot 1, as the current build reads it after the upgrade.</summary>
    private static SessionSnapshot ExpectedFixtureProfile(int version) => new(
        SlotIndex: 1,
        ProfileName: "Tainã",
        ClassId: "stone_warden",
        DifficultyId: "hard",
        Level: 4,
        CurrentXp: 610,
        UnspentAttributePts: 1,
        UnspentSkillPts: 2,
        CurrentHealth: 150.5f,
        CurrentSap: 70.25f,
        AmberBalance: 120,
        CurrentZoneId: "jaguar_village",
        LastCampfireId: "campfire_jaguar_village",
        WorldX: 210.5f,
        WorldY: 3.25f,
        WorldZ: 380.75f,
        TimeOfDayHours: 19.5f,
        PlayedSeconds: 3600,
        LastRespecPlayedSec: 900,
        DeathCount: 2,
        GameVersion: "0.1.0",
        Attributes: new AttributeBlock(12, 4, 8, 5),
        Inventory:
        [
            new InventorySlotSnapshot(0, "dragonblood_extract", 3, 0),
            new InventorySlotSnapshot(4, "fiber_cloak", 1, 55),
        ],
        Equipment: [new EquipmentSlotSnapshot("weapon", "itauba_club", 70)],
        UnlockedZones: ["jaguar_village", "master_clearing"],
        DiscoveredCampfires: ["campfire_jaguar_village"],
        UnlockedSkills: version >= 6
            ?
            [
                new UnlockedSkillSnapshot("basalt_stomp", "skill_tree", "stone_lv1_root", 1),
                new UnlockedSkillSnapshot("gift_animals_pounce", "village_gift", null, null),
                // Saved in hotbar slot 5 by v6; the v7 step moves it to the first free slot (V58).
                new UnlockedSkillSnapshot("ridge_fissure", "skill_tree", "stone_lv2_a", 2),
            ]
            :
            [
                new UnlockedSkillSnapshot("basalt_stomp", "skill_tree", "stone_lv1_root", 1),
                new UnlockedSkillSnapshot("gift_animals_pounce", "village_gift", null, null),
            ],
        Tools: ["smoke_gourd"],
        ShopPurchases: [new ShopPurchaseSnapshot("shop_jaguar_village", "fiber_cloak", 1)],
        Missions:
        [
            new MissionProgressSnapshot("m1_clearing", "completed"),
            new MissionProgressSnapshot("m2_riverbank", "active"),
        ],
        Objectives: [new ObjectiveProgressSnapshot("m2_obj2", 2, false)],
        DiscoveredClues: ["clue_m2_camp"],
        CollectedPickups: version >= 3 ? ["jaguar_village:412"] : [],
        AlignedSealStones: version >= 4 ? ["thorn_village:seal_stone_2"] : [],
        PendingMissionRewards: version >= 5 ? ["m1_clearing"] : [],
        SeasonNormalizedYear: version >= 6 ? 0.6875f : null,
        LastAshRitePlayedSec: version >= 6 ? 3000 : null);

    private static string FixturePath(int version) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", $"save_schema_v{version}.sql");

    private static List<string> FreshSchemaShape()
    {
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, SchemaBootstrap.SaveSchemaSql);
        using var conn = SaveTestSupport.Open(dir.SaveFile);
        return SaveTestSupport.SchemaShape(conn);
    }

    private static List<string> FixtureSchemaShape(int version)
    {
        using var dir = new TempSaveDirectory();
        SaveTestSupport.CreateFileFromScript(dir.SaveFile, File.ReadAllText(FixturePath(version)));
        using var conn = SaveTestSupport.Open(dir.SaveFile);
        return SaveTestSupport.SchemaShape(conn);
    }
}
