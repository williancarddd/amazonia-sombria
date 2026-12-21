using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Infrastructure.Sqlite;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

/// <summary>
/// V29/R3-01: an unreadable save file never crashes the game. It is renamed to save_profiles.db.corrupt-&lt;utc&gt; (with
/// its journal), a clean file takes its place and the repository reports it; any other storage failure keeps the file.
/// </summary>
public sealed class SaveFileRecoveryTests
{
    private const int SqlitePageBytes = 4096;

    [Fact]
    public void A_garbage_file_is_quarantined_on_open_and_a_clean_file_starts()
    {
        using var dir = new TempSaveDirectory();
        var garbage = new byte[3 * SqlitePageBytes];
        new Random(7).NextBytes(garbage);
        File.WriteAllBytes(dir.SaveFile, garbage);
        var log = new ListLog();

        var repo = new SqliteSaveRepository(dir.SaveFile, log);

        AssertQuarantined(dir, repo, garbage);
        Assert.Empty(repo.ListSlots());
        Assert.Contains(log.At(LogLevel.Error), m => m.Contains("corrupt-", StringComparison.Ordinal));
        repo.CreateProfile(SaveTestSupport.FullSnapshot());
        Assert.NotNull(repo.Load(1));
    }

    [Fact]
    public void A_truncated_file_is_quarantined_on_open()
    {
        using var dir = new TempSaveDirectory();
        WriteProfiles(dir.SaveFile);
        byte[] whole = File.ReadAllBytes(dir.SaveFile);
        byte[] truncated = whole[..(whole.Length / 2)];
        File.WriteAllBytes(dir.SaveFile, truncated);

        var repo = new SqliteSaveRepository(dir.SaveFile);

        AssertQuarantined(dir, repo, truncated);
        Assert.Empty(repo.ListSlots());
    }

    [Fact]
    public void A_file_with_a_corrupted_page_is_quarantined_on_open()
    {
        using var dir = new TempSaveDirectory();
        WriteProfiles(dir.SaveFile);
        byte[] damaged = CorruptLastPage(File.ReadAllBytes(dir.SaveFile));
        File.WriteAllBytes(dir.SaveFile, damaged);

        var repo = new SqliteSaveRepository(dir.SaveFile);

        AssertQuarantined(dir, repo, damaged);
        Assert.Empty(repo.ListSlots());
    }

    [Fact]
    public void Corruption_found_by_Load_after_boot_is_quarantined_and_reads_as_no_profile()
    {
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        WriteProfiles(repo);
        Assert.Equal(3, repo.ListSlots().Count);
        byte[] damaged = CorruptLastPage(File.ReadAllBytes(dir.SaveFile));
        File.WriteAllBytes(dir.SaveFile, damaged);

        Assert.Null(repo.Load(1));

        AssertQuarantined(dir, repo, damaged);
        Assert.Empty(repo.ListSlots());
    }

    [Fact]
    public void Corruption_found_by_ListSlots_SlotExists_or_DeleteSlot_never_throws()
    {
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        WriteProfiles(repo);

        OverwriteHeader(dir.SaveFile);
        Assert.Empty(repo.ListSlots());
        Assert.True(repo.RecoveredFromCorruptFile);

        WriteProfiles(repo);
        OverwriteHeader(dir.SaveFile);
        Assert.False(repo.SlotExists(2));

        WriteProfiles(repo);
        OverwriteHeader(dir.SaveFile);
        repo.DeleteSlot(2);
        Assert.Empty(repo.ListSlots());
        Assert.Equal(3, dir.OtherFiles().Count(f => f.Contains(".corrupt-", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_save_into_a_file_that_turned_corrupt_lands_in_the_clean_file()
    {
        // The live session is not lost with the bad file: SaveService sees no slot and creates it in the clean file.
        using var dir = new TempSaveDirectory();
        var repo = new SqliteSaveRepository(dir.SaveFile);
        var live = SaveTestSupport.FullSnapshot();
        var saves = new SaveService(repo, () => live);
        Assert.Equal(SaveResult.Created, saves.Save(SaveTrigger.Campfire));

        OverwriteHeader(dir.SaveFile);
        Assert.Equal(SaveResult.Created, saves.Save(SaveTrigger.SessionEnd));

        Assert.True(repo.RecoveredFromCorruptFile);
        Assert.Equivalent(live, repo.Load(1), strict: true);

        // A direct update of the vanished slot is written as a new profile too.
        OverwriteHeader(dir.SaveFile);
        repo.SaveSnapshot(live with { Level = 8 });
        Assert.Equal(8, repo.Load(1)!.Level);
    }

    [Fact]
    public void The_hot_journal_is_quarantined_together_with_its_database()
    {
        // The journal's first byte is zero, so SQLite leaves it alone (not hot) and only the quarantine moves it.
        using var dir = new TempSaveDirectory();
        var database = new byte[SqlitePageBytes];
        "not a database file at all"u8.CopyTo(database);
        File.WriteAllBytes(dir.SaveFile, database);
        byte[] journal = [0, .. "journal of the bad file"u8];
        File.WriteAllBytes(dir.SaveFile + "-journal", journal);

        var repo = new SqliteSaveRepository(dir.SaveFile);

        Assert.True(repo.RecoveredFromCorruptFile);
        Assert.False(File.Exists(dir.SaveFile + "-journal"));
        Assert.Equal(journal, File.ReadAllBytes(repo.QuarantinedFilePath + "-journal"));
        Assert.Equal(database, File.ReadAllBytes(repo.QuarantinedFilePath!));
    }

    [Fact]
    public void A_storage_failure_that_is_not_corruption_keeps_the_file_and_throws_SaveStorageException()
    {
        using var dir = new TempSaveDirectory();
        Directory.CreateDirectory(dir.SaveFile); // the save path is taken by a folder: SQLite cannot open it

        var failure = Assert.Throws<SaveStorageException>(() => new SqliteSaveRepository(dir.SaveFile));

        Assert.NotNull(failure.InnerException);
        Assert.True(Directory.Exists(dir.SaveFile));
        Assert.Empty(dir.OtherFiles());
    }

    private static void AssertQuarantined(TempSaveDirectory dir, SqliteSaveRepository repo, byte[] badBytes)
    {
        Assert.True(repo.RecoveredFromCorruptFile);
        string quarantined = Assert.Single(dir.OtherFiles(), f => !f.EndsWith("-journal", StringComparison.Ordinal));
        Assert.Equal(repo.QuarantinedFilePath, quarantined);
        Assert.Matches(@"save_profiles\.db\.corrupt-\d{8}T\d{6}Z(-\d+)?$", quarantined);
        Assert.Equal(badBytes, File.ReadAllBytes(quarantined));
        Assert.Equal(SchemaBootstrap.CurrentSaveSchemaVersion, SaveTestSupport.UserVersion(dir.SaveFile));
    }

    private static void WriteProfiles(string path) => WriteProfiles(new SqliteSaveRepository(path));

    /// <summary>Three full profiles, so the file spans many pages.</summary>
    private static void WriteProfiles(SqliteSaveRepository repo)
    {
        for (int slot = 1; slot <= 3; slot++)
        {
            if (repo.SlotExists(slot))
                repo.SaveSnapshot(SaveTestSupport.FullSnapshot(slot));
            else
                repo.CreateProfile(SaveTestSupport.FullSnapshot(slot));
        }
    }

    /// <summary>Fills the last page (a table or index b-tree page, never the header page) with garbage.</summary>
    private static byte[] CorruptLastPage(byte[] file)
    {
        Assert.True(file.Length >= 3 * SqlitePageBytes, "the test file is too small to corrupt a data page");
        var damaged = (byte[])file.Clone();
        new Random(11).NextBytes(damaged.AsSpan(damaged.Length - SqlitePageBytes, SqlitePageBytes));
        return damaged;
    }

    /// <summary>Replaces the "SQLite format 3" magic: SQLite then reports "file is not a database".</summary>
    private static void OverwriteHeader(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write);
        stream.Write("this is no sqlite"u8);
    }
}
