using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Core.Session;

/// <summary>What asked for a save. Logged with every write; new automatic triggers are added here.</summary>
public enum SaveTrigger
{
    /// <summary>The player rested at a Fogueira de Pedra (manual save, P41).</summary>
    Campfire,

    /// <summary>The session ended: the game window closed or the player went back to the main menu (D38).</summary>
    SessionEnd,

    /// <summary>Periodic autosave every <c>autosave_interval_s</c> of play (D39).</summary>
    Interval,

    /// <summary>
    /// The player just respawned after a death (V30): the full snapshot, death penalty included, is written right away
    /// instead of waiting for the next autosave.
    /// </summary>
    Respawn,
}

public enum SaveResult
{
    /// <summary>First write of the slot: the profile row was created.</summary>
    Created,

    /// <summary>The existing slot was overwritten with the new snapshot.</summary>
    Updated,

    /// <summary>Nothing was written (no repository, nothing to save yet, or the trigger is disabled).</summary>
    Skipped,

    /// <summary>The storage failed; the error was logged and the game keeps running.</summary>
    Failed,
}

/// <summary>
/// Single entry point for writing the player's profile (§8.19, D38, D39). Every trigger calls <see cref="Save"/>,
/// <see cref="SaveInBackground"/> or, for the periodic autosave, <see cref="Tick"/>. The service captures the session
/// through one callback, creates the slot on its first write or overwrites it afterwards, and turns storage failures
/// into a logged <see cref="SaveResult.Failed"/>, so closing the game never crashes on a locked or full disk. A death
/// is persisted as a full snapshot right after the respawn (<see cref="SaveTrigger.Respawn"/>, V30), never as a
/// partial write.
/// </summary>
/// <remarks>
/// Threading (§6.4): the snapshot is always captured on the caller's (game) thread. The periodic autosave then writes
/// it on a background task, so the ~40 ms SQLite transaction never stalls a frame; the snapshot is an immutable
/// Memento, so nothing is shared with the simulation. Every write, background or not, is serialized by one gate, so a
/// campfire save or the save on closing waits for an autosave still in flight instead of racing it.
/// </remarks>
public sealed class SaveService
{
    private const string LogCategory = "Save";

    private readonly ISaveRepository? _repository;
    private readonly Func<SessionSnapshot?> _capture;
    private readonly ILog? _log;
    private readonly object _writeGate = new();
    private Task? _pendingWrite;
    private SaveResult? _lastResult;
    private float _secondsSinceLastSave;

    /// <param name="repository">Save storage; null disables every write (e.g. no save file available).</param>
    /// <param name="capture">
    /// Builds the snapshot of the live session, or returns null when there is nothing worth saving yet
    /// (e.g. before the class is chosen).
    /// </param>
    /// <param name="log">Optional log for written and failed saves.</param>
    /// <param name="automaticSaves">
    /// False for throwaway sessions (debug captures): no save on closing, after a respawn or by time; the campfire still
    /// saves.
    /// </param>
    /// <param name="autosaveIntervalSeconds">Play time between periodic autosaves; 0 or less turns them off.</param>
    public SaveService(
        ISaveRepository? repository,
        Func<SessionSnapshot?> capture,
        ILog? log = null,
        bool automaticSaves = true,
        float autosaveIntervalSeconds = 0f)
    {
        _repository = repository;
        _capture = capture ?? throw new ArgumentNullException(nameof(capture));
        _log = log;
        AutomaticSaves = automaticSaves;
        AutosaveIntervalSeconds = autosaveIntervalSeconds;
    }

    public bool AutomaticSaves { get; }
    public float AutosaveIntervalSeconds { get; }

    /// <summary>True while a periodic autosave is still being written in the background.</summary>
    public bool IsWriting => _pendingWrite is { IsCompleted: false };

    /// <summary>Result of the last write attempt (null before the first one).</summary>
    public SaveResult? LastResult
    {
        get { lock (_writeGate) return _lastResult; }
    }

    /// <summary>Saves now, on the caller's thread (waits for a background autosave still in flight).</summary>
    public SaveResult Save(SaveTrigger trigger)
    {
        if (_repository is null)
            return SaveResult.Skipped;
        WaitForPendingWrite();
        if (!IsTriggerEnabled(trigger))
            return SaveResult.Skipped;

        _secondsSinceLastSave = 0f;
        var snapshot = Capture(trigger, out bool captureFailed);
        if (snapshot is null)
            return captureFailed ? Record(SaveResult.Failed) : SaveResult.Skipped;
        return Write(snapshot, trigger);
    }

    /// <summary>
    /// Captures the session now, on the caller's thread, and writes it on a background task like the periodic autosave,
    /// so the frame does not wait for SQLite. Returns false when nothing was queued (no storage, trigger disabled for
    /// this session, or nothing to save yet); the outcome of a queued write is reported by <see cref="LastResult"/>.
    /// </summary>
    public bool SaveInBackground(SaveTrigger trigger)
    {
        if (_repository is null)
            return false;
        WaitForPendingWrite();
        if (!IsTriggerEnabled(trigger))
            return false;

        _secondsSinceLastSave = 0f;
        return QueueWrite(trigger);
    }

    /// <summary>
    /// Advances the periodic autosave by <paramref name="deltaSeconds"/> of play. When the interval is due and
    /// <paramref name="canSaveNow"/> holds (e.g. not mid-death), captures the session and writes it in the background.
    /// When it cannot save yet, it retries on the next tick.
    /// </summary>
    public void Tick(float deltaSeconds, bool canSaveNow = true)
    {
        if (_repository is null || !AutomaticSaves || AutosaveIntervalSeconds <= 0f)
            return;

        _secondsSinceLastSave += MathF.Max(0f, deltaSeconds);
        if (_secondsSinceLastSave < AutosaveIntervalSeconds || !canSaveNow || IsWriting)
            return;

        _secondsSinceLastSave = 0f;
        QueueWrite(SaveTrigger.Interval);
    }

    /// <summary>Blocks until a background autosave in flight has finished (no-op when none is).</summary>
    public void WaitForPendingWrite() => _pendingWrite?.Wait();

    /// <summary>Throwaway sessions (<see cref="AutomaticSaves"/> false) only write when the player rests at a campfire.</summary>
    private bool IsTriggerEnabled(SaveTrigger trigger) => trigger == SaveTrigger.Campfire || AutomaticSaves;

    private bool QueueWrite(SaveTrigger trigger)
    {
        var snapshot = Capture(trigger, out bool captureFailed);
        if (snapshot is null)
        {
            if (captureFailed)
                Record(SaveResult.Failed);
            return false;
        }

        _pendingWrite = Task.Run(() => Write(snapshot, trigger));
        return true;
    }

    private SessionSnapshot? Capture(SaveTrigger trigger, out bool failed)
    {
        failed = false;
        try
        {
            return _capture();
        }
        catch (Exception ex)
        {
            failed = true;
            _log?.Error(LogCategory, $"Could not capture the session ({trigger}): {ex.Message}");
            return null;
        }
    }

    private SaveResult Write(SessionSnapshot snapshot, SaveTrigger trigger)
    {
        lock (_writeGate)
        {
            try
            {
                SaveResult result;
                if (_repository!.SlotExists(snapshot.SlotIndex))
                {
                    _repository.SaveSnapshot(snapshot);
                    result = SaveResult.Updated;
                }
                else
                {
                    _repository.CreateProfile(snapshot);
                    result = SaveResult.Created;
                }

                _log?.Info(LogCategory, $"Slot {snapshot.SlotIndex} {result.ToString().ToLowerInvariant()} ({trigger}).");
                _lastResult = result;
                return result;
            }
            catch (Exception ex)
            {
                _log?.Error(LogCategory, $"Slot {snapshot.SlotIndex} not saved ({trigger}): {ex.Message}");
                _lastResult = SaveResult.Failed;
                return SaveResult.Failed;
            }
        }
    }

    private SaveResult Record(SaveResult result)
    {
        lock (_writeGate)
            _lastResult = result;
        return result;
    }
}
