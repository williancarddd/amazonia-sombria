using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Session;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class SaveServiceTests
{
    [Fact]
    public void Save_CreatesTheSlotOnFirstWriteAndUpdatesItAfterwards()
    {
        var repo = new FakeSaveRepository();
        var saves = new SaveService(repo, () => Snapshot(slot: 2));

        Assert.Equal(SaveResult.Created, saves.Save(SaveTrigger.Campfire));
        Assert.Equal(SaveResult.Updated, saves.Save(SaveTrigger.SessionEnd));
        Assert.Equal(1, repo.Creates);
        Assert.Equal(1, repo.Updates);
        Assert.Equal(SaveResult.Updated, saves.LastResult);
    }

    [Fact]
    public void Save_SkipsWhenThereIsNothingToSaveOrNoStorage()
    {
        var repo = new FakeSaveRepository();
        Assert.Equal(SaveResult.Skipped, new SaveService(repo, () => null).Save(SaveTrigger.SessionEnd));
        Assert.Equal(SaveResult.Skipped, new SaveService(null, () => Snapshot(1)).Save(SaveTrigger.Campfire));
        Assert.Equal(0, repo.Creates + repo.Updates);
    }

    [Fact]
    public void Save_SessionEndIsSkippedForThrowawaySessionsButCampfireStillWrites()
    {
        var repo = new FakeSaveRepository();
        var saves = new SaveService(repo, () => Snapshot(3), automaticSaves: false, autosaveIntervalSeconds: 60f);

        Assert.Equal(SaveResult.Skipped, saves.Save(SaveTrigger.SessionEnd));
        saves.Tick(120f);
        Assert.False(saves.IsWriting);
        Assert.Equal(0, repo.Creates);
        Assert.Equal(SaveResult.Created, saves.Save(SaveTrigger.Campfire));
    }

    [Fact]
    public void Tick_AutosavesInTheBackgroundOnlyOnceTheIntervalHasPassed()
    {
        var repo = new FakeSaveRepository();
        var saves = new SaveService(repo, () => Snapshot(1), autosaveIntervalSeconds: 60f);

        saves.Tick(59f);
        saves.WaitForPendingWrite();
        Assert.Equal(0, repo.Creates);

        saves.Tick(1f);
        saves.WaitForPendingWrite();
        Assert.Equal(1, repo.Creates);
        Assert.Equal(SaveResult.Created, saves.LastResult);

        // The interval restarts after each autosave.
        saves.Tick(30f);
        saves.WaitForPendingWrite();
        Assert.Equal(0, repo.Updates);
        saves.Tick(30f);
        saves.WaitForPendingWrite();
        Assert.Equal(1, repo.Updates);
    }

    [Fact]
    public void Tick_WaitsWhileSavingIsNotAllowedAndAManualSaveRestartsTheInterval()
    {
        var repo = new FakeSaveRepository();
        var saves = new SaveService(repo, () => Snapshot(1), autosaveIntervalSeconds: 60f);

        saves.Tick(70f, canSaveNow: false); // mid-death: held back
        saves.WaitForPendingWrite();
        Assert.Equal(0, repo.Creates);
        saves.Tick(0.1f, canSaveNow: true); // right after the respawn
        saves.WaitForPendingWrite();
        Assert.Equal(1, repo.Creates);

        saves.Tick(50f);
        Assert.Equal(SaveResult.Updated, saves.Save(SaveTrigger.Campfire));
        saves.Tick(50f); // only 50 s since the campfire save
        saves.WaitForPendingWrite();
        Assert.Equal(1, repo.Updates);
    }

    [Fact]
    public async Task Save_WaitsForAnAutosaveStillBeingWrittenInsteadOfRacingIt()
    {
        using var gate = new ManualResetEventSlim(false);
        var repo = new FakeSaveRepository { BlockWritesOn = gate };
        var saves = new SaveService(repo, () => Snapshot(1), autosaveIntervalSeconds: 60f);

        saves.Tick(60f); // background autosave starts and blocks inside the repository
        Assert.True(SpinWait.SpinUntil(() => repo.WritesStarted == 1, TimeSpan.FromSeconds(5)));
        Assert.True(saves.IsWriting);

        var closing = Task.Run(() => saves.Save(SaveTrigger.SessionEnd));
        await Task.WhenAny(closing, Task.Delay(TimeSpan.FromMilliseconds(150)));
        Assert.False(closing.IsCompleted); // serialized behind the autosave
        Assert.Equal(1, repo.WritesStarted);

        gate.Set();
        Assert.Equal(SaveResult.Updated, await closing.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, repo.Creates);
        Assert.Equal(1, repo.Updates);
    }

    [Fact]
    public void Save_StorageOrCaptureFailureIsLoggedAndNeverThrows()
    {
        var log = new ListLog();
        var broken = new SaveService(new FakeSaveRepository { ThrowOnWrite = true }, () => Snapshot(1), log);
        Assert.Equal(SaveResult.Failed, broken.Save(SaveTrigger.SessionEnd));

        var badCapture = new SaveService(new FakeSaveRepository(), () => throw new InvalidOperationException("boom"), log);
        Assert.Equal(SaveResult.Failed, badCapture.Save(SaveTrigger.SessionEnd));

        Assert.Equal(2, log.Errors);
    }

    [Fact]
    public void SaveInBackground_WritesTheFullSnapshotAfterARespawnAndRestartsTheInterval()
    {
        // V30: a death is persisted as one full snapshot right after the respawn, never as a partial write.
        var repo = new FakeSaveRepository();
        var saves = new SaveService(repo, () => Snapshot(1) with { DeathCount = 3 }, autosaveIntervalSeconds: 60f);

        saves.Tick(50f);
        Assert.True(saves.SaveInBackground(SaveTrigger.Respawn));
        saves.WaitForPendingWrite();
        Assert.Equal(1, repo.Creates);
        Assert.Equal(3, repo.LastWritten!.DeathCount);
        Assert.Equal(SaveResult.Created, saves.LastResult);

        saves.Tick(50f); // only 50 s since the respawn save
        saves.WaitForPendingWrite();
        Assert.Equal(0, repo.Updates);
    }

    [Fact]
    public void SaveInBackground_RespawnIsSkippedForThrowawaySessionsAndWhenThereIsNothingToSave()
    {
        // R6-07: a debug capture session must never write the profile in its slot when the player dies.
        var repo = new FakeSaveRepository();
        Assert.False(new SaveService(repo, () => Snapshot(3), automaticSaves: false).SaveInBackground(SaveTrigger.Respawn));
        Assert.False(new SaveService(repo, () => null).SaveInBackground(SaveTrigger.Respawn));
        Assert.False(new SaveService(null, () => Snapshot(1)).SaveInBackground(SaveTrigger.Respawn));
        Assert.Equal(0, repo.WritesStarted);
    }

    private static SessionSnapshot Snapshot(int slot) => new(
        SlotIndex: slot, ProfileName: "Tainã", ClassId: "stone_warden", DifficultyId: "normal",
        Level: 2, CurrentXp: 10, UnspentAttributePts: 0, UnspentSkillPts: 0, CurrentHealth: 100f, CurrentSap: 60f,
        AmberBalance: 5, CurrentZoneId: "master_clearing", LastCampfireId: "campfire_master_clearing",
        WorldX: 10f, WorldY: 0f, WorldZ: 20f, TimeOfDayHours: 18f, PlayedSeconds: 60, LastRespecPlayedSec: 0,
        DeathCount: 0, GameVersion: "0.1.0", Attributes: new AttributeBlock(5, 5, 5, 5),
        Inventory: [], Equipment: [], UnlockedZones: ["master_clearing"], DiscoveredCampfires: ["campfire_master_clearing"]);

    private sealed class FakeSaveRepository : ISaveRepository
    {
        private readonly HashSet<int> _slots = [];
        private int _writesStarted;
        public bool ThrowOnWrite { get; init; }
        public ManualResetEventSlim? BlockWritesOn { get; init; }
        public int WritesStarted => Volatile.Read(ref _writesStarted);
        public int Creates { get; private set; }
        public int Updates { get; private set; }
        public SessionSnapshot? LastWritten { get; private set; }
        public bool RecoveredFromCorruptFile => false;

        public bool SlotExists(int slotIndex) => _slots.Contains(slotIndex);
        public IReadOnlyList<SaveSlotSummary> ListSlots() => [];

        public void CreateProfile(SessionSnapshot snapshot)
        {
            Interlocked.Increment(ref _writesStarted);
            BlockWritesOn?.Wait();
            if (ThrowOnWrite) throw new IOException("disk full");
            _slots.Add(snapshot.SlotIndex);
            LastWritten = snapshot;
            Creates++;
        }

        public void SaveSnapshot(SessionSnapshot snapshot)
        {
            Interlocked.Increment(ref _writesStarted);
            if (ThrowOnWrite) throw new IOException("disk full");
            LastWritten = snapshot;
            Updates++;
        }

        public SessionSnapshot? Load(int slotIndex) => null;
        public void DeleteSlot(int slotIndex) => _slots.Remove(slotIndex);
    }

    private sealed class ListLog : ILog
    {
        public int Errors { get; private set; }

        public void Write(LogLevel level, string category, string message)
        {
            if (level == LogLevel.Error)
                Errors++;
        }
    }
}
