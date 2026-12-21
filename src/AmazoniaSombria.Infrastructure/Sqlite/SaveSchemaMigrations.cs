using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.Infrastructure.Sqlite;

/// <summary>
/// Ordered upgrade steps of the save file (V33): step <c>i</c> takes <c>PRAGMA user_version</c> from
/// <see cref="FirstUpgradableVersion"/> + i to the next version. A file is upgraded by running every step from its version
/// to <see cref="SchemaBootstrap.CurrentSaveSchemaVersion"/> in one transaction, so a failure leaves it untouched.
/// </summary>
/// <remarks>
/// Policy: a shipped step is frozen history and is never edited. A schema change edits Part 2 of
/// docs/database_schema.sql (what a new file gets), appends one step here that turns the previous version into exactly
/// that, bumps <see cref="SchemaBootstrap.CurrentSaveSchemaVersion"/>, and adds a fixture of the previous version to
/// Infrastructure.Tests. A step that drops a column or a table, or rewrites saved values, is marked
/// <see cref="Step.RemovesData"/>: the repository copies the file to <c>save_profiles.db.v{N}.bak</c> before running it.
/// Versions 0 (new file) and 1 (pre-release; its files were wiped by the build that introduced v2) have no step: 0 gets
/// the full Part 2 and 1 is refused like any version newer than this build.
/// </remarks>
internal static class SaveSchemaMigrations
{
    public const int FirstUpgradableVersion = 2;

    private static readonly Step[] Steps =
    [
        // v2 -> v3: map pickups taken for good (D28).
        new("""
        CREATE TABLE IF NOT EXISTS player_collected_pickups (
            slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
            pickup_key          TEXT NOT NULL,
            PRIMARY KEY (slot_index, pickup_key)
        );
        """),

        // v3 -> v4: keys of the aligned seal stones (puzzle progress survives a reload).
        new("""
        CREATE TABLE IF NOT EXISTS player_aligned_seal_stones (
            slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
            stone_key           TEXT NOT NULL,
            PRIMARY KEY (slot_index, stone_key)
        );
        """),

        // v4 -> v5: mission rewards waiting for room in the Bornal.
        new("""
        CREATE TABLE IF NOT EXISTS player_pending_mission_rewards (
            slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
            mission_id          TEXT NOT NULL,
            PRIMARY KEY (slot_index, mission_id)
        );
        """),

        // v5 -> v6 (V31): the season position and the Rito das Cinzas last use are saved; columns that were always
        // written with a constant or never read are dropped.
        new("""
        ALTER TABLE save_profiles ADD COLUMN season_normalized_year REAL
            CHECK (season_normalized_year IS NULL OR (season_normalized_year >= 0.0 AND season_normalized_year < 1.0));
        ALTER TABLE save_profiles ADD COLUMN last_ash_rite_played_sec INTEGER;
        ALTER TABLE player_mission_progress DROP COLUMN started_at_sec;
        ALTER TABLE player_mission_progress DROP COLUMN completed_at_sec;
        ALTER TABLE player_tools DROP COLUMN is_equipped_quick;
        ALTER TABLE player_unlocked_zones DROP COLUMN unlocked_at_sec;
        ALTER TABLE player_discovered_campfires DROP COLUMN discovered_at_sec;
        ALTER TABLE player_discovered_clues DROP COLUMN discovered_at_sec;
        """, RemovesData: true),

        // v6 -> v7 (V58): the hotbar has 4 slots. A skill saved in slot 5 or 6 moves to its profile's first free slot
        // 1..4 (slot 5 before slot 6), or leaves the hotbar when none is free. SQLite cannot change a CHECK in place,
        // so the table is rebuilt: nothing references player_unlocked_skills, and the new table is created with its
        // final name so its stored CREATE text matches Part 2.
        new("""
        ALTER TABLE player_unlocked_skills RENAME TO player_unlocked_skills_v6;
        CREATE TABLE player_unlocked_skills (
            slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
            skill_id            TEXT NOT NULL,
            source_type         TEXT NOT NULL CHECK (source_type IN ('skill_tree', 'village_gift', 'village_mastery')),
            tree_node_id        TEXT,
            hotbar_slot         INTEGER CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 4),
            PRIMARY KEY (slot_index, skill_id)
        );
        WITH
            hotbar(n) AS (VALUES (1), (2), (3), (4)),
            free_slots AS (
                SELECT p.slot_index, h.n, ROW_NUMBER() OVER (PARTITION BY p.slot_index ORDER BY h.n) AS nth
                FROM (SELECT DISTINCT slot_index FROM player_unlocked_skills_v6) AS p
                CROSS JOIN hotbar AS h
                WHERE NOT EXISTS (
                    SELECT 1 FROM player_unlocked_skills_v6 AS taken
                    WHERE taken.slot_index = p.slot_index AND taken.hotbar_slot = h.n)),
            moved AS (
                SELECT slot_index, skill_id,
                       ROW_NUMBER() OVER (PARTITION BY slot_index ORDER BY hotbar_slot, skill_id) AS nth
                FROM player_unlocked_skills_v6
                WHERE hotbar_slot > 4)
        INSERT INTO player_unlocked_skills (slot_index, skill_id, source_type, tree_node_id, hotbar_slot)
        SELECT s.slot_index, s.skill_id, s.source_type, s.tree_node_id,
               CASE WHEN s.hotbar_slot > 4 THEN f.n ELSE s.hotbar_slot END
        FROM player_unlocked_skills_v6 AS s
        LEFT JOIN moved AS m ON m.slot_index = s.slot_index AND m.skill_id = s.skill_id
        LEFT JOIN free_slots AS f ON f.slot_index = m.slot_index AND f.nth = m.nth;
        DROP TABLE player_unlocked_skills_v6;
        """, RemovesData: true),

        // v7 -> v8 (V97): a lost mission stays marked until it is taken again.
        new("""
        ALTER TABLE player_mission_progress ADD COLUMN failed INTEGER NOT NULL DEFAULT 0 CHECK (failed IN (0, 1));
        """),

        // v8 -> v9: expand keyboard hotbar from 4 to 7 skill slots (1..7).
        new("""
        ALTER TABLE player_unlocked_skills RENAME TO player_unlocked_skills_v8;
        CREATE TABLE player_unlocked_skills (
            slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
            skill_id            TEXT NOT NULL,
            source_type         TEXT NOT NULL CHECK (source_type IN ('skill_tree', 'village_gift', 'village_mastery')),
            tree_node_id        TEXT,
            hotbar_slot         INTEGER CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 7),
            PRIMARY KEY (slot_index, skill_id)
        );
        INSERT INTO player_unlocked_skills (slot_index, skill_id, source_type, tree_node_id, hotbar_slot)
        SELECT slot_index, skill_id, source_type, tree_node_id, hotbar_slot
        FROM player_unlocked_skills_v8;
        DROP TABLE player_unlocked_skills_v8;
        """),
    ];

    /// <summary>Version a file reaches after every step.</summary>
    public static int LatestVersion => FirstUpgradableVersion + Steps.Length;

    /// <summary>True when a file at <paramref name="version"/> can be brought to the current version by these steps.</summary>
    public static bool CanUpgrade(int version) =>
        version >= FirstUpgradableVersion && version < SchemaBootstrap.CurrentSaveSchemaVersion;

    /// <summary>
    /// True when upgrading a file from <paramref name="fromVersion"/> to the current version runs a step that drops a
    /// column or a table or rewrites saved values, so the file must be backed up first.
    /// </summary>
    public static bool RemovesData(int fromVersion)
    {
        if (!CanUpgrade(fromVersion))
            return false;
        for (int version = fromVersion; version < SchemaBootstrap.CurrentSaveSchemaVersion; version++)
        {
            if (Steps[version - FirstUpgradableVersion].RemovesData)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Runs the steps from <paramref name="fromVersion"/> up to <paramref name="toVersion"/> and stamps the new
    /// <c>user_version</c>, all in one write transaction (<c>BEGIN IMMEDIATE</c>). The version is read again once the
    /// write lock is held: when another instance of the game upgraded the file meanwhile, nothing runs and the result is
    /// false. The connection must not have a transaction open.
    /// </summary>
    public static bool Upgrade(SqliteConnection connection, int fromVersion, int toVersion = SchemaBootstrap.CurrentSaveSchemaVersion)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (LatestVersion != SchemaBootstrap.CurrentSaveSchemaVersion)
            throw new InvalidOperationException(
                $"Save schema v{SchemaBootstrap.CurrentSaveSchemaVersion} has no migration step from v{LatestVersion}.");
        if (fromVersion < FirstUpgradableVersion || toVersion > LatestVersion || fromVersion > toVersion)
            throw new ArgumentOutOfRangeException(nameof(fromVersion), $"No migration path from v{fromVersion} to v{toVersion}.");

        using var tx = connection.BeginTransaction(deferred: false);
        int current = ReadUserVersion(connection, tx);
        if (current >= toVersion)
            return false;
        if (current != fromVersion)
            throw new InvalidOperationException($"Save schema changed from v{fromVersion} to v{current} while it was being upgraded.");

        for (int version = fromVersion; version < toVersion; version++)
            Execute(connection, tx, Steps[version - FirstUpgradableVersion].Sql);
        Execute(connection, tx, $"PRAGMA user_version = {toVersion};");
        tx.Commit();
        return true;
    }

    private static int ReadUserVersion(SqliteConnection connection, SqliteTransaction tx)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction tx, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>One upgrade step: its SQL, and whether it drops columns or tables or rewrites saved values.</summary>
    private sealed record Step(string Sql, bool RemovesData = false);
}
