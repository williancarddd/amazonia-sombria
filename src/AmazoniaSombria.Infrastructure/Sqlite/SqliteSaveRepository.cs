using System.Globalization;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Session;
using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.Infrastructure.Sqlite;

/// <summary>
/// Single-file SQLite repository for the 3 player save slots (D4, §8.19). Persists all 15 save tables atomically with
/// synchronous=FULL; the layout is Part 2 of docs/database_schema.sql (V32) and older files are upgraded step by step
/// (<see cref="SaveSchemaMigrations"/>, V33).
/// </summary>
/// <remarks>
/// Failure policy at this boundary (V29): a file SQLite reports as corrupted (not a database, malformed pages, failed
/// <c>integrity_check</c>) is renamed to <c>save_profiles.db.corrupt-&lt;utc&gt;</c> together with its journal, a clean
/// file takes its place and <see cref="RecoveredFromCorruptFile"/> is set so the profile screen can warn the player.
/// Any other storage error (file locked, no permission, disk failure) leaves the file untouched and surfaces as
/// <see cref="SaveStorageException"/>. A file whose schema version this build cannot upgrade is refused with
/// <see cref="InvalidDataException"/> and kept as it is. Upgrading an older file is never treated as corruption: the
/// file passed <c>integrity_check</c> first, a step that fails rolls back whole and the file is kept (a step that drops
/// or rewrites data runs only after a copy was made to <c>save_profiles.db.v{N}.bak</c>).
/// </remarks>
public sealed class SqliteSaveRepository : ISaveRepository
{
    private const string LogCategory = "Save";

    /// <summary>SQLITE_CORRUPT: the database disk image is malformed.</summary>
    private const int SqliteCorruptCode = 11;

    /// <summary>SQLITE_NOTADB: the file is not a database.</summary>
    private const int SqliteNotADatabaseCode = 26;

    /// <summary>
    /// SQLite primary result codes of a failure that may pass when the player tries again (SQLITE_PERM, BUSY, LOCKED,
    /// NOMEM, READONLY, IOERR, FULL, CANTOPEN): an upgrade that fails with one of these is a storage failure, any other
    /// failure of an upgrade step means this build cannot convert the file.
    /// </summary>
    private static readonly int[] TransientSqliteCodes = [3, 5, 6, 7, 8, 10, 13, 14];

    /// <summary>
    /// How long opening (and upgrading) the file waits for a lock held by another process before giving up as a storage
    /// failure. Opening runs on the game thread at boot and on every Play retry, so it must not stall for the 30 s default
    /// that reads and writes keep.
    /// </summary>
    private const int OpenBusyTimeoutSeconds = 2;

    private const int CopyBufferBytes = 81920;

    private readonly string _databasePath;
    private readonly ILog? _log;
    private readonly Lock _fileGate = new();

    /// <exception cref="InvalidDataException">The file uses a schema version this build cannot read; it is kept.</exception>
    /// <exception cref="SaveStorageException">The file could not be opened or created for another reason; it is kept.</exception>
    public SqliteSaveRepository(string databasePath, ILog? log = null)
    {
        _databasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));
        _log = log;
        lock (_fileGate)
        {
            try
            {
                OpenOrCreate();
            }
            catch (Exception ex) when (IsCorruption(ex))
            {
                RecoverFromCorruption("open", ex);
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                throw StorageFailure("open", ex);
            }
        }
    }

    public bool RecoveredFromCorruptFile => QuarantinedFilePath is not null;

    /// <summary>Where the last unreadable file was moved to during this run, or null when none was.</summary>
    public string? QuarantinedFilePath { get; private set; }

    public bool SlotExists(int slotIndex) => Read("SlotExists", conn =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM save_profiles WHERE slot_index = $slot LIMIT 1";
        cmd.Parameters.AddWithValue("$slot", slotIndex);
        return cmd.ExecuteScalar() is not null;
    }, ifQuarantined: false);

    public IReadOnlyList<SaveSlotSummary> ListSlots() => Read<IReadOnlyList<SaveSlotSummary>>("ListSlots", conn =>
    {
        var list = new List<SaveSlotSummary>(3);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT slot_index, profile_name, class_id, level, current_zone_id, played_seconds, game_version
            FROM save_profiles ORDER BY slot_index
            """;
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
        {
            list.Add(new SaveSlotSummary(
                r.Int("slot_index"),
                r.Text("profile_name"),
                r.Text("class_id"),
                r.Int("level"),
                r.Text("current_zone_id"),
                r.Int("played_seconds"),
                r.Text("game_version")));
        }
        return list;
    }, ifQuarantined: []);

    public void CreateProfile(SessionSnapshot snapshot) => Write("CreateProfile", snapshot, isCreate: true);

    public void SaveSnapshot(SessionSnapshot snapshot) => Write("SaveSnapshot", snapshot, isCreate: false);

    /// <summary>
    /// Checks the whole file (<c>integrity_check</c>) and reads the slot. A corrupted file is quarantined and the result is
    /// null, exactly as for an empty slot; check <see cref="RecoveredFromCorruptFile"/> to tell the two apart.
    /// </summary>
    public SessionSnapshot? Load(int slotIndex) => Read("Load", conn =>
    {
        VerifyIntegrity(conn);
        return ReadSnapshot(conn, slotIndex);
    }, ifQuarantined: null);

    public void DeleteSlot(int slotIndex) => Read("DeleteSlot", conn =>
    {
        // ON DELETE CASCADE (foreign_keys = ON) removes every child row of the slot.
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM save_profiles WHERE slot_index = $slot";
        cmd.Parameters.AddWithValue("$slot", slotIndex);
        return cmd.ExecuteNonQuery();
    }, ifQuarantined: 0);

    /// <summary>Runs a read (or a delete) under the failure policy; a quarantined file answers <paramref name="ifQuarantined"/>.</summary>
    private T Read<T>(string operation, Func<SqliteConnection, T> action, T ifQuarantined)
    {
        lock (_fileGate)
        {
            try
            {
                using var conn = OpenConnection();
                return action(conn);
            }
            catch (Exception ex) when (IsCorruption(ex))
            {
                RecoverFromCorruption(operation, ex);
                return ifQuarantined;
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                throw StorageFailure(operation, ex);
            }
        }
    }

    /// <summary>
    /// Writes the snapshot under the failure policy. When the file turns out to be corrupted it is quarantined and the
    /// snapshot is written as a new profile into the clean file, so the live session is not lost with the bad file.
    /// </summary>
    private void Write(string operation, SessionSnapshot snapshot, bool isCreate)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_fileGate)
        {
            try
            {
                using var conn = OpenConnection();
                WriteSnapshot(conn, snapshot, isCreate);
                return;
            }
            catch (Exception ex) when (IsCorruption(ex))
            {
                RecoverFromCorruption(operation, ex);
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                throw StorageFailure(operation, ex);
            }

            try
            {
                using var conn = OpenConnection();
                WriteSnapshot(conn, snapshot, isCreate: true);
                _log?.Info(LogCategory, $"Slot {snapshot.SlotIndex} written into the clean save file after the quarantine.");
            }
            catch (Exception ex) when (IsCorruption(ex) || IsStorageFailure(ex))
            {
                throw StorageFailure(operation, ex);
            }
        }
    }

    private static bool IsCorruption(Exception ex) =>
        ex is SaveFileCorruptException ||
        ex is SqliteException { SqliteErrorCode: SqliteCorruptCode or SqliteNotADatabaseCode };

    private static bool IsStorageFailure(Exception ex) =>
        ex is SqliteException or IOException or UnauthorizedAccessException;

    private SaveStorageException StorageFailure(string operation, Exception ex)
    {
        if (ex is SaveStorageException raised)
            return raised; // already logged where it was raised

        string message = $"Save file '{_databasePath}' unavailable during {operation}: {ex.Message}";
        _log?.Error(LogCategory, message);
        return new SaveStorageException(message, ex);
    }

    /// <summary>Moves the unreadable file (and its journal) aside and creates a clean one in its place.</summary>
    private void RecoverFromCorruption(string operation, Exception cause)
    {
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string target = $"{_databasePath}.corrupt-{stamp}";
        for (int n = 1; File.Exists(target) || File.Exists(target + "-journal"); n++)
            target = $"{_databasePath}.corrupt-{stamp}-{n}";

        bool moved = false;
        try
        {
            if (File.Exists(_databasePath))
            {
                File.Move(_databasePath, target);
                moved = true;
            }
            string journal = _databasePath + "-journal";
            if (File.Exists(journal))
                File.Move(journal, target + "-journal");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw StorageFailure($"{operation} (moving the corrupted file aside)", ex);
        }

        if (moved)
            QuarantinedFilePath = target;
        _log?.Error(LogCategory, moved
            ? $"Save file unreadable during {operation} ({cause.Message}); moved to '{target}', starting a clean save file."
            : $"Save file unreadable during {operation} ({cause.Message}) and already gone; starting a clean save file.");

        try
        {
            OpenOrCreate();
        }
        catch (Exception ex) when (IsCorruption(ex) || IsStorageFailure(ex))
        {
            throw StorageFailure($"{operation} (creating a clean save file)", ex);
        }
    }

    /// <summary>Opens the file, creating Part 2 of the schema in a new file or upgrading an older one.</summary>
    private void OpenOrCreate()
    {
        string? dir = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        using var conn = OpenConnection(configure: false, busyTimeoutSeconds: OpenBusyTimeoutSeconds);
        int version = ReadUserVersion(conn);
        bool supported = version == 0 || version == SchemaBootstrap.CurrentSaveSchemaVersion || SaveSchemaMigrations.CanUpgrade(version);
        if (!supported)
            throw new InvalidDataException($"Save schema {version} is not supported by this version of the game; the file was kept as it is.");

        SchemaBootstrap.ApplyStandardSavePragmas(conn);
        if (version == 0)
        {
            CreateSchema(conn);
            return;
        }

        // The only check whose failure quarantines an older file: past it, the file is known to be sound.
        VerifyIntegrity(conn);
        if (version < SchemaBootstrap.CurrentSaveSchemaVersion)
            Upgrade(conn, version);
    }

    /// <summary>
    /// Runs the migration steps on a file that passed <c>integrity_check</c>. A failure is never reported as
    /// corruption: the steps run in one transaction, so the file is left at <paramref name="version"/>, and the error
    /// is a <see cref="SaveStorageException"/> when trying again may help (locked, read-only, disk full) or an
    /// <see cref="InvalidDataException"/> when this build cannot convert the file.
    /// </summary>
    private void Upgrade(SqliteConnection conn, int version)
    {
        int target = SchemaBootstrap.CurrentSaveSchemaVersion;
        bool upgraded;
        try
        {
            if (SaveSchemaMigrations.RemovesData(version))
                BackUpBeforeUpgrade(conn, version);
            upgraded = SaveSchemaMigrations.Upgrade(conn, version);
        }
        catch (SqliteException ex) when (TransientSqliteCodes.Contains(ex.SqliteErrorCode))
        {
            throw StorageFailure($"upgrade from schema v{version} to v{target}", ex);
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException or ArgumentException)
        {
            // Reported by the caller, like an unsupported version (the message says which step failed and why).
            throw new InvalidDataException(
                $"Save file upgrade from schema v{version} to v{target} failed ({ex.Message}); the file was kept as it is.", ex);
        }
        _log?.Info(LogCategory, upgraded
            ? $"Save file upgraded from schema v{version} to v{target}."
            : $"Save file was already upgraded to v{target} by another instance of the game.");
    }

    /// <summary>
    /// Copies the file to <c>save_profiles.db.v{N}.bak</c> before an upgrade that drops or rewrites data. An existing
    /// backup is never overwritten: one with the same bytes is kept as the backup (the same file failed to upgrade on
    /// an earlier run), otherwise the copy gets a numbered name. A shared lock is held during the copy so no other
    /// connection can write the file meanwhile. The live file is read with <see cref="FileShare.ReadWrite"/> because
    /// SQLite (ours included) keeps it open for writing, which Windows would otherwise refuse; the copy is created new
    /// (never replacing a file) and flushed to disk before the upgrade starts. A failed copy stops the upgrade (storage
    /// failure, file kept).
    /// </summary>
    private void BackUpBeforeUpgrade(SqliteConnection conn, int version)
    {
        using var readLock = conn.BeginTransaction(deferred: true);
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = readLock;
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master;";
            cmd.ExecuteScalar();
        }

        string backup = $"{_databasePath}.v{version}.bak";
        for (int n = 1; File.Exists(backup); n++)
        {
            if (HaveSameBytes(backup, _databasePath))
            {
                _log?.Info(LogCategory, $"Save file already backed up to '{backup}' before the upgrade from schema v{version}.");
                return;
            }
            backup = $"{_databasePath}.v{version}-{n}.bak";
        }

        using (var source = OpenSharedRead(_databasePath))
        using (var target = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            source.CopyTo(target, CopyBufferBytes);
            target.Flush(flushToDisk: true);
        }
        _log?.Info(LogCategory, $"Save file backed up to '{backup}' before the upgrade from schema v{version}.");
    }

    private static bool HaveSameBytes(string pathA, string pathB)
    {
        using var a = OpenSharedRead(pathA);
        using var b = OpenSharedRead(pathB);
        if (a.Length != b.Length)
            return false;

        var bufferA = new byte[CopyBufferBytes];
        var bufferB = new byte[CopyBufferBytes];
        int read;
        while ((read = a.ReadAtLeast(bufferA, bufferA.Length, throwOnEndOfStream: false)) > 0)
        {
            if (b.ReadAtLeast(bufferB, read, throwOnEndOfStream: false) != read ||
                !bufferA.AsSpan(0, read).SequenceEqual(bufferB.AsSpan(0, read)))
                return false;
        }
        return true;
    }

    /// <summary>Reads a file another handle (SQLite) may hold open for writing.</summary>
    private static FileStream OpenSharedRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static int ReadUserVersion(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void VerifyIntegrity(SqliteConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "PRAGMA integrity_check;";
        string? result = check.ExecuteScalar() as string;
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            throw new SaveFileCorruptException($"Save database failed integrity check: {result}");
    }

    private static void CreateSchema(SqliteConnection connection)
    {
        using var tx = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = SchemaBootstrap.SaveSchemaSql
            + $"\nPRAGMA user_version = {SchemaBootstrap.CurrentSaveSchemaVersion};";
        command.ExecuteNonQuery();
        tx.Commit();
    }

    private SqliteConnection OpenConnection(bool configure = true, int? busyTimeoutSeconds = null)
    {
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };
        if (busyTimeoutSeconds is { } timeout)
            csb.DefaultTimeout = timeout;
        var conn = new SqliteConnection(csb.ToString());
        try
        {
            conn.Open();
            if (configure)
                SchemaBootstrap.ApplyStandardSavePragmas(conn);
            return conn;
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    private static SessionSnapshot? ReadSnapshot(SqliteConnection conn, int slotIndex)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT profile_name, class_id, difficulty_id, level, current_xp,
                   unspent_attribute_pts, unspent_skill_pts, current_health, current_sap,
                   amber_balance, current_zone_id, last_campfire_id,
                   world_x, world_y, world_z, time_of_day_hours,
                   played_seconds, last_respec_played_sec, death_count, game_version,
                   season_normalized_year, last_ash_rite_played_sec
            FROM save_profiles WHERE slot_index = $slot
            """;
        cmd.Parameters.AddWithValue("$slot", slotIndex);

        SessionSnapshot profile;
        using (var reader = cmd.ExecuteReader())
        {
            var r = new SqliteRow(reader);
            if (!r.Read())
                return null;

            profile = new SessionSnapshot(
                slotIndex,
                r.Text("profile_name"),
                r.Text("class_id"),
                r.Text("difficulty_id"),
                r.Int("level"),
                r.Int("current_xp"),
                r.Int("unspent_attribute_pts"),
                r.Int("unspent_skill_pts"),
                r.Real("current_health"),
                r.Real("current_sap"),
                r.Int("amber_balance"),
                r.Text("current_zone_id"),
                r.Text("last_campfire_id"),
                r.Real("world_x"),
                r.Real("world_y"),
                r.Real("world_z"),
                r.Real("time_of_day_hours"),
                r.Int("played_seconds"),
                r.Int("last_respec_played_sec"),
                r.Int("death_count"),
                r.Text("game_version"),
                default,
                [],
                [],
                [],
                [],
                SeasonNormalizedYear: r.RealOrNull("season_normalized_year"),
                LastAshRitePlayedSec: r.IntOrNull("last_ash_rite_played_sec"));
        }

        return profile with
        {
            Attributes = ReadAttributes(conn, slotIndex),
            Inventory = ReadInventory(conn, slotIndex),
            Equipment = ReadEquipment(conn, slotIndex),
            UnlockedZones = ReadStrings(conn, "SELECT zone_id FROM player_unlocked_zones WHERE slot_index = $slot ORDER BY zone_id", slotIndex),
            DiscoveredCampfires = ReadStrings(conn, "SELECT campfire_id FROM player_discovered_campfires WHERE slot_index = $slot ORDER BY campfire_id", slotIndex),
            UnlockedSkills = ReadUnlockedSkills(conn, slotIndex),
            Tools = ReadStrings(conn, "SELECT tool_item_id FROM player_tools WHERE slot_index = $slot ORDER BY tool_item_id", slotIndex),
            ShopPurchases = ReadShopPurchases(conn, slotIndex),
            Missions = ReadMissionProgress(conn, slotIndex),
            Objectives = ReadObjectiveProgress(conn, slotIndex),
            DiscoveredClues = ReadStrings(conn, "SELECT dialogue_id FROM player_discovered_clues WHERE slot_index = $slot ORDER BY dialogue_id", slotIndex),
            CollectedPickups = ReadStrings(conn, "SELECT pickup_key FROM player_collected_pickups WHERE slot_index = $slot ORDER BY pickup_key", slotIndex),
            AlignedSealStones = ReadStrings(conn, "SELECT stone_key FROM player_aligned_seal_stones WHERE slot_index = $slot ORDER BY stone_key", slotIndex),
            PendingMissionRewards = ReadStrings(conn, "SELECT mission_id FROM player_pending_mission_rewards WHERE slot_index = $slot ORDER BY mission_id", slotIndex),
        };
    }

    private static void WriteSnapshot(SqliteConnection conn, SessionSnapshot s, bool isCreate)
    {
        using var tx = conn.BeginTransaction();
        try
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = isCreate
                    ? """
                      INSERT INTO save_profiles (
                          slot_index, profile_name, class_id, difficulty_id, level, current_xp,
                          unspent_attribute_pts, unspent_skill_pts, current_health, current_sap,
                          amber_balance, current_zone_id, last_campfire_id,
                          world_x, world_y, world_z, time_of_day_hours,
                          played_seconds, last_respec_played_sec, death_count, game_version,
                          season_normalized_year, last_ash_rite_played_sec
                      ) VALUES (
                          $slot, $name, $cls, $diff, $lvl, $xp,
                          $uAttr, $uSkill, $hp, $sap,
                          $amber, $zone, $camp,
                          $wx, $wy, $wz, $tod,
                          $played, $respec, $deaths, $ver,
                          $season, $ashRite
                      )
                      """
                    : """
                      UPDATE save_profiles SET
                          profile_name = $name, difficulty_id = $diff, level = $lvl, current_xp = $xp,
                          unspent_attribute_pts = $uAttr, unspent_skill_pts = $uSkill,
                          current_health = $hp, current_sap = $sap, amber_balance = $amber,
                          current_zone_id = $zone, last_campfire_id = $camp,
                          world_x = $wx, world_y = $wy, world_z = $wz, time_of_day_hours = $tod,
                          played_seconds = $played, last_respec_played_sec = $respec,
                          death_count = $deaths, game_version = $ver,
                          season_normalized_year = $season, last_ash_rite_played_sec = $ashRite,
                          updated_at_utc = strftime('%Y-%m-%dT%H:%M:%SZ', 'now')
                      WHERE slot_index = $slot
                      """;

                cmd.Parameters.AddWithValue("$slot", s.SlotIndex);
                cmd.Parameters.AddWithValue("$name", s.ProfileName);
                if (isCreate) cmd.Parameters.AddWithValue("$cls", s.ClassId);
                cmd.Parameters.AddWithValue("$diff", s.DifficultyId);
                cmd.Parameters.AddWithValue("$lvl", s.Level);
                cmd.Parameters.AddWithValue("$xp", s.CurrentXp);
                cmd.Parameters.AddWithValue("$uAttr", s.UnspentAttributePts);
                cmd.Parameters.AddWithValue("$uSkill", s.UnspentSkillPts);
                cmd.Parameters.AddWithValue("$hp", s.CurrentHealth);
                cmd.Parameters.AddWithValue("$sap", s.CurrentSap);
                cmd.Parameters.AddWithValue("$amber", s.AmberBalance);
                cmd.Parameters.AddWithValue("$zone", s.CurrentZoneId);
                cmd.Parameters.AddWithValue("$camp", s.LastCampfireId);
                cmd.Parameters.AddWithValue("$wx", s.WorldX);
                cmd.Parameters.AddWithValue("$wy", s.WorldY);
                cmd.Parameters.AddWithValue("$wz", s.WorldZ);
                cmd.Parameters.AddWithValue("$tod", s.TimeOfDayHours);
                cmd.Parameters.AddWithValue("$played", s.PlayedSeconds);
                cmd.Parameters.AddWithValue("$respec", s.LastRespecPlayedSec);
                cmd.Parameters.AddWithValue("$deaths", s.DeathCount);
                cmd.Parameters.AddWithValue("$ver", s.GameVersion);
                cmd.Parameters.AddWithValue("$season", (object?)s.SeasonNormalizedYear ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$ashRite", (object?)s.LastAshRitePlayedSec ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            WriteAttributes(conn, tx, s.SlotIndex, s.Attributes);
            ReplaceInventory(conn, tx, s.SlotIndex, s.Inventory);
            ReplaceEquipment(conn, tx, s.SlotIndex, s.Equipment);
            ReplaceStringTable(conn, tx, "player_unlocked_zones", "zone_id", s.SlotIndex, s.UnlockedZones);
            ReplaceStringTable(conn, tx, "player_discovered_campfires", "campfire_id", s.SlotIndex, s.DiscoveredCampfires);
            ReplaceUnlockedSkills(conn, tx, s.SlotIndex, s.UnlockedSkills ?? []);
            ReplaceStringTable(conn, tx, "player_tools", "tool_item_id", s.SlotIndex, s.Tools ?? []);
            ReplaceShopPurchases(conn, tx, s.SlotIndex, s.ShopPurchases ?? []);
            ReplaceMissionProgress(conn, tx, s.SlotIndex, s.Missions ?? []);
            ReplaceObjectiveProgress(conn, tx, s.SlotIndex, s.Objectives ?? []);
            ReplaceStringTable(conn, tx, "player_discovered_clues", "dialogue_id", s.SlotIndex, s.DiscoveredClues ?? []);
            ReplaceStringTable(conn, tx, "player_collected_pickups", "pickup_key", s.SlotIndex, s.CollectedPickups ?? []);
            ReplaceStringTable(conn, tx, "player_aligned_seal_stones", "stone_key", s.SlotIndex, s.AlignedSealStones ?? []);
            ReplaceStringTable(conn, tx, "player_pending_mission_rewards", "mission_id", s.SlotIndex, s.PendingMissionRewards ?? []);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    private static void WriteAttributes(SqliteConnection conn, SqliteTransaction tx, int slot, AttributeBlock a)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO player_attributes (slot_index, strength, dexterity, vitality, spirit)
            VALUES ($slot, $str, $dex, $vit, $spi)
            ON CONFLICT(slot_index) DO UPDATE SET
                strength = excluded.strength, dexterity = excluded.dexterity,
                vitality = excluded.vitality, spirit = excluded.spirit
            """;
        cmd.Parameters.AddWithValue("$slot", slot);
        cmd.Parameters.AddWithValue("$str", a.Strength);
        cmd.Parameters.AddWithValue("$dex", a.Dexterity);
        cmd.Parameters.AddWithValue("$vit", a.Vitality);
        cmd.Parameters.AddWithValue("$spi", a.Spirit);
        cmd.ExecuteNonQuery();
    }

    private static void ReplaceInventory(SqliteConnection conn, SqliteTransaction tx, int slot, IReadOnlyList<InventorySlotSnapshot> items)
    {
        ExecDelete(conn, tx, "DELETE FROM player_inventory WHERE slot_index = $slot", slot);
        foreach (var item in items)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO player_inventory (slot_index, bag_slot, item_id, quantity, current_durability)
                VALUES ($slot, $bag, $id, $qty, $dur)
                """;
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$bag", item.BagSlot);
            cmd.Parameters.AddWithValue("$id", item.ItemId);
            cmd.Parameters.AddWithValue("$qty", item.Quantity);
            cmd.Parameters.AddWithValue("$dur", item.CurrentDurability ?? 0);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ReplaceEquipment(SqliteConnection conn, SqliteTransaction tx, int slot, IReadOnlyList<EquipmentSlotSnapshot> equip)
    {
        ExecDelete(conn, tx, "DELETE FROM player_equipment WHERE slot_index = $slot", slot);
        foreach (var eq in equip)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO player_equipment (slot_index, equipment_slot, item_id, current_durability)
                VALUES ($slot, $eqSlot, $id, $dur)
                """;
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$eqSlot", eq.EquipmentSlot);
            cmd.Parameters.AddWithValue("$id", eq.ItemId);
            cmd.Parameters.AddWithValue("$dur", eq.CurrentDurability);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ReplaceUnlockedSkills(SqliteConnection conn, SqliteTransaction tx, int slot, IReadOnlyList<UnlockedSkillSnapshot> skills)
    {
        ExecDelete(conn, tx, "DELETE FROM player_unlocked_skills WHERE slot_index = $slot", slot);
        foreach (var sk in skills)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO player_unlocked_skills (slot_index, skill_id, source_type, tree_node_id, hotbar_slot)
                VALUES ($slot, $skill, $src, $node, $hotbar)
                """;
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$skill", sk.SkillId);
            cmd.Parameters.AddWithValue("$src", sk.SourceType);
            cmd.Parameters.AddWithValue("$node", (object?)sk.TreeNodeId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$hotbar", (object?)sk.HotbarSlot ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ReplaceShopPurchases(SqliteConnection conn, SqliteTransaction tx, int slot, IReadOnlyList<ShopPurchaseSnapshot> purchases)
    {
        ExecDelete(conn, tx, "DELETE FROM player_shop_purchases WHERE slot_index = $slot", slot);
        foreach (var p in purchases)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO player_shop_purchases (slot_index, shop_id, item_id, purchased_count)
                VALUES ($slot, $shop, $item, $cnt)
                """;
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$shop", p.ShopId);
            cmd.Parameters.AddWithValue("$item", p.ItemId);
            cmd.Parameters.AddWithValue("$cnt", p.PurchasedCount);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ReplaceMissionProgress(SqliteConnection conn, SqliteTransaction tx, int slot, IReadOnlyList<MissionProgressSnapshot> missions)
    {
        ExecDelete(conn, tx, "DELETE FROM player_mission_progress WHERE slot_index = $slot", slot);
        foreach (var m in missions)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO player_mission_progress (slot_index, mission_id, status, failed)
                VALUES ($slot, $mission, $status, $failed)
                """;
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$mission", m.MissionId);
            cmd.Parameters.AddWithValue("$status", m.Status);
            cmd.Parameters.AddWithValue("$failed", m.Failed ? 1 : 0);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ReplaceObjectiveProgress(SqliteConnection conn, SqliteTransaction tx, int slot, IReadOnlyList<ObjectiveProgressSnapshot> objectives)
    {
        ExecDelete(conn, tx, "DELETE FROM player_objective_progress WHERE slot_index = $slot", slot);
        foreach (var o in objectives)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO player_objective_progress (slot_index, objective_id, current_count, is_completed)
                VALUES ($slot, $obj, $cnt, $done)
                """;
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$obj", o.ObjectiveId);
            cmd.Parameters.AddWithValue("$cnt", o.CurrentCount);
            cmd.Parameters.AddWithValue("$done", o.IsCompleted ? 1 : 0);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ReplaceStringTable(SqliteConnection conn, SqliteTransaction tx, string table, string col, int slot, IReadOnlyList<string> values)
    {
        ExecDelete(conn, tx, $"DELETE FROM {table} WHERE slot_index = $slot", slot);
        foreach (string val in values)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"INSERT INTO {table} (slot_index, {col}) VALUES ($slot, $val)";
            cmd.Parameters.AddWithValue("$slot", slot);
            cmd.Parameters.AddWithValue("$val", val);
            cmd.ExecuteNonQuery();
        }
    }

    private static void ExecDelete(SqliteConnection conn, SqliteTransaction tx, string sql, int slot)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$slot", slot);
        cmd.ExecuteNonQuery();
    }

    private static AttributeBlock ReadAttributes(SqliteConnection conn, int slot)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT strength, dexterity, vitality, spirit FROM player_attributes WHERE slot_index = $slot";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        return r.Read()
            ? new AttributeBlock(r.Int("strength"), r.Int("dexterity"), r.Int("vitality"), r.Int("spirit"))
            : default;
    }

    private static List<InventorySlotSnapshot> ReadInventory(SqliteConnection conn, int slot)
    {
        var list = new List<InventorySlotSnapshot>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT bag_slot, item_id, quantity, current_durability FROM player_inventory WHERE slot_index = $slot ORDER BY bag_slot";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
            list.Add(new InventorySlotSnapshot(r.Int("bag_slot"), r.Text("item_id"), r.Int("quantity"), r.IntOrNull("current_durability")));
        return list;
    }

    private static List<EquipmentSlotSnapshot> ReadEquipment(SqliteConnection conn, int slot)
    {
        var list = new List<EquipmentSlotSnapshot>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT equipment_slot, item_id, current_durability FROM player_equipment WHERE slot_index = $slot ORDER BY equipment_slot";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
            list.Add(new EquipmentSlotSnapshot(r.Text("equipment_slot"), r.Text("item_id"), r.Int("current_durability")));
        return list;
    }

    private static List<UnlockedSkillSnapshot> ReadUnlockedSkills(SqliteConnection conn, int slot)
    {
        var list = new List<UnlockedSkillSnapshot>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT skill_id, source_type, tree_node_id, hotbar_slot FROM player_unlocked_skills WHERE slot_index = $slot ORDER BY skill_id";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
            list.Add(new UnlockedSkillSnapshot(r.Text("skill_id"), r.Text("source_type"), r.TextOrNull("tree_node_id"), r.IntOrNull("hotbar_slot")));
        return list;
    }

    private static List<ShopPurchaseSnapshot> ReadShopPurchases(SqliteConnection conn, int slot)
    {
        var list = new List<ShopPurchaseSnapshot>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT shop_id, item_id, purchased_count FROM player_shop_purchases WHERE slot_index = $slot ORDER BY shop_id, item_id";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
            list.Add(new ShopPurchaseSnapshot(r.Text("shop_id"), r.Text("item_id"), r.Int("purchased_count")));
        return list;
    }

    private static List<MissionProgressSnapshot> ReadMissionProgress(SqliteConnection conn, int slot)
    {
        var list = new List<MissionProgressSnapshot>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT mission_id, status, failed FROM player_mission_progress WHERE slot_index = $slot ORDER BY mission_id";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
            list.Add(new MissionProgressSnapshot(r.Text("mission_id"), r.Text("status"), r.Flag("failed")));
        return list;
    }

    private static List<ObjectiveProgressSnapshot> ReadObjectiveProgress(SqliteConnection conn, int slot)
    {
        var list = new List<ObjectiveProgressSnapshot>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT objective_id, current_count, is_completed FROM player_objective_progress WHERE slot_index = $slot ORDER BY objective_id";
        cmd.Parameters.AddWithValue("$slot", slot);
        using var reader = cmd.ExecuteReader();
        var r = new SqliteRow(reader);
        while (r.Read())
            list.Add(new ObjectiveProgressSnapshot(r.Text("objective_id"), r.Int("current_count"), r.Flag("is_completed")));
        return list;
    }

    private static List<string> ReadStrings(SqliteConnection conn, string sql, int slot)
    {
        var list = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$slot", slot);
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    /// <summary>The file opened but <c>integrity_check</c> failed: treated like any other corruption (quarantine).</summary>
    private sealed class SaveFileCorruptException : Exception
    {
        public SaveFileCorruptException(string message)
            : base(message)
        {
        }
    }
}
