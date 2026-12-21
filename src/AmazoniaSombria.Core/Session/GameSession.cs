using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Session;

/// <summary>
/// The bookkeeping of one play session that has no view, controller or MonoGame graphics dependency (§4.4, §6.2, PI-1):
/// the save slot, the profile, the difficulty, played and simulated time, where the player is (zone, last campfire,
/// respawn point), which campfires were visited, when the Rito das Cinzas was last used, the death count and the
/// death-sequence countdown. The <c>RpgSessionController</c> owns one instance and forwards to it; the world systems
/// (enemies, missions, inventory, abilities) stay with the controller until they leave the Client.
/// </summary>
/// <remarks>
/// Pure state and transitions: no time source of its own (the fixed step hands it Δ), no I/O, no randomness. A save is
/// written from it and restored into it through <see cref="SessionSnapshot"/> (<see cref="RestoreFrom"/>).
/// </remarks>
public sealed class GameSession
{
    /// <summary>First valid save slot (the profile screen shows slots 1 to <see cref="MaxSlotIndex"/>).</summary>
    public const int MinSlotIndex = 1;

    /// <summary>Last valid save slot.</summary>
    public const int MaxSlotIndex = 3;

    private readonly HashSet<string> _discoveredCampfires = new(StringComparer.Ordinal);
    private float _deathSequenceRemainingSeconds;

    /// <param name="slotIndex">Save slot; values outside the valid range are clamped into it.</param>
    /// <param name="difficulty">The difficulty preset chosen for the profile.</param>
    /// <param name="startZoneId">Zone the journey starts in (replaced by a loaded save).</param>
    /// <param name="startCampfireId">Campfire the journey starts at (replaced by a loaded save).</param>
    /// <param name="spawnPosition">Where the player first appears; also the first respawn point.</param>
    public GameSession(
        int slotIndex,
        DifficultyPresetDefinition difficulty,
        string startZoneId,
        string startCampfireId,
        Vector3 spawnPosition)
    {
        SlotIndex = Math.Clamp(slotIndex, MinSlotIndex, MaxSlotIndex);
        Difficulty = difficulty ?? throw new ArgumentNullException(nameof(difficulty));
        CurrentZoneId = startZoneId ?? throw new ArgumentNullException(nameof(startZoneId));
        ActiveCampfireId = startCampfireId ?? throw new ArgumentNullException(nameof(startCampfireId));
        InitialPlayerPosition = spawnPosition;
        RespawnPosition = spawnPosition;
    }

    public int SlotIndex { get; }

    public DifficultyPresetDefinition Difficulty { get; }

    public string ProfileName { get; set; } = string.Empty;

    /// <summary>Zone the player is in; <see cref="EnterZone"/> only changes it when the position lies in a region.</summary>
    public string CurrentZoneId { get; private set; }

    /// <summary>The respawn and saved Fogueira de Pedra; changes only when the player rests or uses the Rito das Cinzas.</summary>
    public string ActiveCampfireId { get; private set; }

    /// <summary>Where the player stood when the session started or the save was loaded.</summary>
    public Vector3 InitialPlayerPosition { get; private set; }

    /// <summary>Where a death sends the player back to (beside the last campfire).</summary>
    public Vector3 RespawnPosition { get; private set; }

    /// <summary>Playtime of the profile in seconds (continues across saves; the clock of the save and the cooldowns).</summary>
    public double PlayedSeconds { get; private set; }

    /// <summary>Simulated seconds of this session only (the combat clock: invulnerability windows, ability times).</summary>
    public double SimulatedSeconds { get; private set; }

    public int DeathCount { get; private set; }

    /// <summary>
    /// <see cref="PlayedSeconds"/> when the Rito das Cinzas was last used; negative infinity when never (so the cooldown
    /// is already over). Survives a reload through <see cref="SessionSnapshot.LastAshRitePlayedSec"/>.
    /// </summary>
    public double LastAshRitePlayedSeconds { get; private set; } = double.NegativeInfinity;

    /// <summary>True during the death sequence: the player lies dead until <see cref="TickDeathSequence"/> elapses.</summary>
    public bool IsDying { get; private set; }

    /// <summary>Every Fogueira de Pedra the player has rested at (V31): grows on rest, restored on load.</summary>
    public IReadOnlyCollection<string> DiscoveredCampfireIds => _discoveredCampfires;

    /// <summary>Advances played and simulated time by one fixed step.</summary>
    public void AdvanceTime(float deltaSeconds)
    {
        SimulatedSeconds += deltaSeconds;
        PlayedSeconds += deltaSeconds;
    }

    /// <summary>
    /// Sets the zone the player is standing in, keeping the previous one when the point is in no region
    /// (<paramref name="zoneAtPlayer"/> is null).
    /// </summary>
    public void EnterZone(string? zoneAtPlayer) => CurrentZoneId = zoneAtPlayer ?? CurrentZoneId;

    /// <summary>The player rested at a Fogueira de Pedra: it becomes the respawn fire and is remembered as visited.</summary>
    public void RestAtCampfire(string campfireId, Vector3 respawnPosition)
    {
        ActiveCampfireId = campfireId;
        _discoveredCampfires.Add(campfireId);
        RespawnPosition = respawnPosition;
    }

    /// <summary>
    /// The Rito das Cinzas took the player to a village's campfire: that fire becomes the respawn fire and the zone
    /// follows, and the cooldown starts at the current <see cref="PlayedSeconds"/>. The fire is not marked as visited.
    /// </summary>
    public void CompleteAshRite(string campfireId, string zoneId, Vector3 arrivalPosition)
    {
        LastAshRitePlayedSeconds = PlayedSeconds;
        ActiveCampfireId = campfireId;
        RespawnPosition = arrivalPosition;
        CurrentZoneId = zoneId;
    }

    /// <summary>The death sequence starts: <see cref="IsDying"/> turns on and the respawn countdown begins.</summary>
    public void BeginDeathSequence(float durationSeconds)
    {
        IsDying = true;
        _deathSequenceRemainingSeconds = durationSeconds;
    }

    /// <summary>Counts one fixed step of the death sequence down; true once it has elapsed (the player is to respawn).</summary>
    public bool TickDeathSequence(float deltaSeconds)
    {
        _deathSequenceRemainingSeconds -= deltaSeconds;
        return _deathSequenceRemainingSeconds <= 0f;
    }

    /// <summary>The death sequence is over: the player stands again (the caller then places them at <see cref="RespawnPosition"/>).</summary>
    public void EndDeathSequence()
    {
        IsDying = false;
        _deathSequenceRemainingSeconds = 0f;
    }

    /// <summary>Counts one death (the durability penalty and the difficulty rules read the new total).</summary>
    public void RecordDeath() => DeathCount++;

    /// <summary>
    /// Restores everything a save carries about the session itself. Positions are resolved by the caller (they depend
    /// on the terrain and the map), which then calls <see cref="SetPlayerPositions"/>.
    /// </summary>
    public void RestoreFrom(SessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        ProfileName = snapshot.ProfileName;
        CurrentZoneId = snapshot.CurrentZoneId;
        ActiveCampfireId = snapshot.LastCampfireId;
        PlayedSeconds = snapshot.PlayedSeconds;
        DeathCount = snapshot.DeathCount;
        _discoveredCampfires.Clear();
        _discoveredCampfires.UnionWith(snapshot.DiscoveredCampfires);
        LastAshRitePlayedSeconds = snapshot.LastAshRitePlayedSec is { } lastRite ? lastRite : double.NegativeInfinity;
    }

    /// <summary>Sets where the player starts (a loaded save resumes there) and where a death sends them back to.</summary>
    public void SetPlayerPositions(Vector3 initialPosition, Vector3 respawnPosition)
    {
        InitialPlayerPosition = initialPosition;
        RespawnPosition = respawnPosition;
    }

    /// <summary><see cref="LastAshRitePlayedSeconds"/> as the save stores it: whole seconds, null when never used.</summary>
    public int? LastAshRiteSaveSeconds =>
        double.IsNegativeInfinity(LastAshRitePlayedSeconds) ? null : (int)LastAshRitePlayedSeconds;
}
