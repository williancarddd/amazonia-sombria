using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

public sealed class SqlitePersistenceTests
{
    [Fact]
    public void GameDataSource_LoadsAllSeededContentTables()
    {
        string repoRoot = SaveTestSupport.FindRepoRoot();
        using var dir = new TempSaveDirectory();
        string tempDb = Path.Combine(dir.Path, "game_data.db");

        BuildTempContentDb(repoRoot, tempDb);
        var data = new SqliteGameDataSource(tempDb).Load();

        Assert.Equal(5, data.Elements.Count);
        Assert.Equal(5, data.Classes.Count);
        Assert.Equal(7, data.Zones.Count);
        Assert.Equal(7, data.Campfires.Count);
        Assert.Equal(3, data.DifficultyPresets.Count);
        Assert.Equal(15, data.LevelProgression.Count);
        Assert.True(data.BalanceConstants.Count >= 20);
        Assert.True(data.Items.Count >= 20);
        Assert.True(data.Skills.Count >= 85);
        // V61: per class, 1 root + 2 nodes at each even Grau 2..14 = 15 nodes, 5 classes.
        Assert.Equal(75, data.SkillTreeNodes.Count);
        Assert.Equal(8, data.Npcs.Count);
        Assert.Equal(8, data.Missions.Count);
        Assert.True(data.Dialogues.Count >= 18);
        Assert.Equal(5, data.Shops.Count);
        Assert.Equal(12, data.Enemies.Count); // 5 archetypes, 4 elite rows (V107), 3 bosses

        // Spot-check foreign-key linked data
        Assert.Equal("itauba_club", data.Classes["stone_warden"].StartingWeaponId);
        Assert.Equal("melee", data.Items["itauba_club"].CombatRange);
        Assert.Equal("ranged", data.Items["storm_staff"].CombatRange);
        Assert.Equal("ranged", data.Items["tucum_blowgun"].CombatRange);
        Assert.Null(data.Items["fiber_cloak"].CombatRange);
        Assert.Equal("gift_animals_pounce", data.Npcs["shaman_jaguara"].GiftSkillId);
        Assert.Equal("mastery_animals_instinct", data.Npcs["shaman_jaguara"].SameElementMasterySkillId);
        Assert.Equal(4, data.Missions["m1_clearing"].Objectives.Count);
        Assert.NotEmpty(data.Dialogues["dlg_m8_confession"].Lines);
        Assert.NotEmpty(data.Enemies["touched_shade"].LootTable!);
        Assert.Equal(6.0f, data.GetConstant("player_move_speed_mps"));
        Assert.True(data.Campfires["campfire_master_clearing"].AllowsRespec);
        Assert.Equal(2, data.SkillTreeNodes["stone_lv14_left"].PointCost);
        Assert.Equal(1, data.SkillTreeNodes["stone_lv4_left"].PointCost);
        Assert.Equal("stone_lv1_root", data.SkillTreeNodes["stone_lv4_left"].ParentNodeId);
        Assert.False(data.Campfires["campfire_jaguar_village"].AllowsRespec);
    }

    [Fact]
    public void GameDataSource_MapsEveryItemColumnByName()
    {
        // R3-15: compare one full row read through the loader with the same row read column by column by name.
        string repoRoot = SaveTestSupport.FindRepoRoot();
        using var dir = new TempSaveDirectory();
        string tempDb = Path.Combine(dir.Path, "game_data.db");
        BuildTempContentDb(repoRoot, tempDb);

        var item = new SqliteGameDataSource(tempDb).Load().Items["dragonblood_extract"];
        using var conn = SaveTestSupport.Open(tempDb);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM items WHERE id = 'dragonblood_extract'";
        using var r = cmd.ExecuteReader();
        Assert.True(r.Read());
        Assert.Equal(r.GetString(r.GetOrdinal("display_name")), item.DisplayName);
        Assert.Equal(r.GetInt32(r.GetOrdinal("max_stack")), item.MaxStack);
        Assert.Equal(r.GetInt32(r.GetOrdinal("buy_price_amber")), item.BuyPriceAmber);
        Assert.Equal(r.GetInt32(r.GetOrdinal("sell_price_amber")), item.SellPriceAmber);
        Assert.Equal((float)r.GetDouble(r.GetOrdinal("heal_health_amount")), item.HealHealthAmount);
        Assert.Equal((float)r.GetDouble(r.GetOrdinal("heal_sap_amount")), item.HealSapAmount);
        Assert.Equal((float)r.GetDouble(r.GetOrdinal("heal_duration_seconds")), item.HealDurationSeconds);
        Assert.Equal(r.GetString(r.GetOrdinal("effect_json")), item.EffectJson);
    }

    [Fact]
    public void SaveRepository_RoundTripsEveryFieldAndCollection()
    {
        // R3-13: the whole v6 snapshot, every collection filled, comes back unchanged.
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        var original = SaveTestSupport.FullSnapshot(slotIndex: 2);

        repo.CreateProfile(original);
        Assert.Equivalent(original, repo.Load(2), strict: true);

        var updated = original with
        {
            Level = 7,
            WorldX = 12f,
            DeathCount = 4,
            Inventory = [new InventorySlotSnapshot(3, "fiber_cloak", 1, 30)],
            Tools = [],
            DiscoveredCampfires = ["campfire_master_clearing"],
            SeasonNormalizedYear = null,
            LastAshRitePlayedSec = null,
        };
        repo.SaveSnapshot(updated);
        Assert.Equivalent(updated, repo.Load(2), strict: true);
    }

    [Fact]
    public void SaveRepository_FailedSaveRollsBackTheWholeTransaction()
    {
        // NFR-8: a save that fails midway (bag_slot 99 breaks CHECK 0..19) leaves the previous slot untouched.
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        var saved = SaveTestSupport.FullSnapshot();
        repo.CreateProfile(saved);

        var invalid = saved with
        {
            Level = 9,
            Inventory = [new InventorySlotSnapshot(99, "dragonblood_extract", 1, 0)],
        };
        var failure = Assert.Throws<SaveStorageException>(() => repo.SaveSnapshot(invalid));
        Assert.IsType<SqliteException>(failure.InnerException);

        Assert.Equivalent(saved, repo.Load(1), strict: true);
        Assert.False(repo.RecoveredFromCorruptFile);
    }

    [Fact]
    public void SaveRepository_DeleteSlotRemovesEveryChildRowOfThatSlotOnly()
    {
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        repo.CreateProfile(SaveTestSupport.FullSnapshot(slotIndex: 1));
        repo.CreateProfile(SaveTestSupport.FullSnapshot(slotIndex: 3));

        repo.DeleteSlot(1);

        Assert.False(repo.SlotExists(1));
        Assert.Null(repo.Load(1));
        Assert.Equal([3], repo.ListSlots().Select(s => s.SlotIndex));
        using var conn = SaveTestSupport.Open(dir.SaveFile);
        foreach (var (table, _) in SaveTestSupport.RowCounts(conn))
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM \"{table}\" WHERE slot_index = 1";
            Assert.True((long)cmd.ExecuteScalar()! == 0, $"{table} kept rows of the deleted slot");
        }
        Assert.Equivalent(SaveTestSupport.FullSnapshot(slotIndex: 3), repo.Load(3), strict: true);
    }

    [Fact]
    public void SaveService_SessionEndCreatesThenUpdatesTheSlotKeepingPositionAndTimeOfDay()
    {
        // D38: closing the game saves where the player stands; the next close overwrites the same slot.
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        var live = SaveTestSupport.FullSnapshot(slotIndex: 2) with
        {
            WorldX = 231.5f,
            WorldZ = 401.25f,
            TimeOfDayHours = 21.75f,
        };
        var saves = new SaveService(repo, () => live);

        Assert.Equal(SaveResult.Created, saves.Save(SaveTrigger.SessionEnd));
        var first = repo.Load(2)!;
        Assert.Equal(231.5f, first.WorldX);
        Assert.Equal(401.25f, first.WorldZ);
        Assert.Equal(21.75f, first.TimeOfDayHours);

        live = live with { WorldX = 12f, WorldZ = 34f, Level = 4 };
        Assert.Equal(SaveResult.Updated, saves.Save(SaveTrigger.SessionEnd));
        var second = repo.Load(2)!;
        Assert.Equal(12f, second.WorldX);
        Assert.Equal(34f, second.WorldZ);
        Assert.Equal(4, second.Level);
    }

    [Fact]
    public void SaveService_RespawnSaveWritesTheDeathPenaltyKeyedByItemNotBySlot()
    {
        // V30/R3-02: after the player moved gear and died, the respawn save writes each item with its own durability,
        // in the background, against real SQLite.
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        var live = SaveTestSupport.FullSnapshot();
        var saves = new SaveService(repo, () => live);
        Assert.Equal(SaveResult.Created, saves.Save(SaveTrigger.Campfire));

        live = live with
        {
            DeathCount = live.DeathCount + 1,
            Inventory =
            [
                new InventorySlotSnapshot(1, "fiber_cloak", 1, 44),
                new InventorySlotSnapshot(7, "dragonblood_extract", 3, 0),
            ],
        };
        Assert.True(saves.SaveInBackground(SaveTrigger.Respawn));
        saves.WaitForPendingWrite();

        Assert.Equal(SaveResult.Updated, saves.LastResult);
        var loaded = repo.Load(1)!;
        Assert.Equal(4, loaded.DeathCount);
        Assert.Equivalent(live.Inventory, loaded.Inventory, strict: true);
    }

    private static void BuildTempContentDb(string repoRoot, string dbPath)
    {
        string schemaSql = File.ReadAllText(Path.Combine(repoRoot, "docs", "database_schema.sql"));
        var (contentSql, _) = SchemaBootstrap.SplitSchemaSql(schemaSql);

        using var conn = SaveTestSupport.Open(dbPath);
        SchemaBootstrap.ExecuteNonQuery(conn, "PRAGMA foreign_keys = ON;");
        SchemaBootstrap.ExecuteNonQuery(conn, contentSql);

        foreach (string seed in Directory.GetFiles(Path.Combine(repoRoot, "data", "seed"), "*.sql").OrderBy(Path.GetFileName))
            SchemaBootstrap.ExecuteNonQuery(conn, File.ReadAllText(seed));
    }
}
