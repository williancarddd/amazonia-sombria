using System.Globalization;
using System.Text.Json;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgSessionController
{
    /// <summary>
    /// Death starts here: the durability penalty is applied at once (P34/D12). Respawn happens after
    /// player_death_sequence_s and is followed by a full save (V30). Quitting during the death animation still keeps the
    /// penalty: the session-end save writes the player as already respawned (CaptureSnapshot).
    /// </summary>
    private void BeginDeathSequence()
    {
        Session.BeginDeathSequence(_deathSequenceSeconds);
        _pendingAttackRemaining = -1f;
        _movementLockRemaining = 0f;
        MarkedTargetId = null;
        _autoAttackEngaged = false;
        ActiveModal = RpgModalKind.None;
        StopEscortForPlayerDeath();
        ApplyDeathPenalty();
        ShowToast(_text.Get("ui.toast.death"), MathF.Max(4.0f, _deathSequenceSeconds + 1.5f));
    }

    private void RespawnPlayer()
    {
        Session.EndDeathSequence();
        // Every mission encounter restarts after a lost fight (V02, V13), and a held mission period is re-applied.
        ResetDefenseWave();
        ResetEscortAfterPlayerDeath();
        ResetEncountersAfterPlayerDeath();
        _missionClock.RequestReapply();
        if (PlayerActor.ClassDef is not null)
            RefreshPlayerVitals(fill: true);
        else
        {
            PlayerActor.Health?.ResetFull();
            PlayerActor.Sap?.Restore(PlayerActor.Sap.Max);
        }

        // The full snapshot (death count and degraded durability included) is written right after the respawn, in the
        // background (V30). The actor is placed at the respawn point, and in its zone, first so the save does not record
        // where it fell; the scene teleports the body there this same frame. Throwaway sessions skip it
        // (SaveService.AutomaticSaves).
        PlayerActor.Position = RespawnPosition;
        Session.EnterZone(RespawnZoneId());
        Saves.SaveInBackground(SaveTrigger.Respawn);
    }

    private void ApplyDeathPenalty()
    {
        Session.RecordDeath();
        DurabilityRules.DegradeAllOnDeath(Equipment, Bag, _data, Difficulty, _events, DeathCount);
    }
}
