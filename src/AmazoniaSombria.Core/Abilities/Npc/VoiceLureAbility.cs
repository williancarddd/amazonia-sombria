using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Npc;

/// <summary>Parameters of <c>voice_lure</c> (V70); every number comes from the ability entry of <c>behavior_json</c>.</summary>
/// <param name="IntervalSeconds"><c>interval_s</c>: unaware time in the Breu from one lure's start to the next.</param>
/// <param name="LureDurationSeconds"><c>lure_duration_s</c>: how long the voice lasts (shorter than the interval).</param>
/// <param name="LureOffsetMeters"><c>lure_offset_m</c>: how far from the enemy, toward the player, the voice comes from.</param>
/// <param name="HearingRadiusMeters"><c>hearing_radius_m</c>: the enemy only lures a player within this distance.</param>
/// <param name="TriggerRadiusMeters"><c>trigger_radius_m</c>: a player this close to the voice springs the lure.</param>
/// <param name="AmbushWindowSeconds"><c>ambush_window_s</c>: how long after the lure is sprung the ambush strike stays armed.</param>
/// <param name="AmbushDamageMult"><c>ambush_damage_mult</c>: damage multiplier of that one strike (at least 1).</param>
public sealed record VoiceLureParameters(
    float IntervalSeconds,
    float LureDurationSeconds,
    float LureOffsetMeters,
    float HearingRadiusMeters,
    float TriggerRadiusMeters,
    float AmbushWindowSeconds,
    float AmbushDamageMult) : INpcAbilityParameters;

/// <summary>
/// <c>voice_lure</c>, "Isca de voz" (V70, owner 2026-11-29): the Eco-Faminto imitates human voices to draw the player
/// (GDD_DICIONARIO). In the Breu, while the enemy has not found anyone (idle or patrolling with no known target,
/// <see cref="NpcAbilitySituation.IsUnaware"/>) and the player is within <c>hearing_radius_m</c>, every <c>interval_s</c>
/// it throws its voice for <c>lure_duration_s</c> from a point <c>lure_offset_m</c> toward the player, which keeps that
/// offset from the enemy while it moves (<see cref="VoiceLureStarted"/>). The point is kept on walkable ground in a clear
/// line from the enemy, at start and again every step while the enemy patrols; a lure whose point collapses onto the
/// enemy (a wall right ahead) is not thrown, nor one whose ring already holds the player. A player who comes within
/// <c>trigger_radius_m</c> of the voice, on the same side of any wall and not on a ledge above it
/// (<see cref="INpcAbilityWorld.IsWithinReach"/>), springs it: the enemy notices them at once
/// (<see cref="NpcAbilitySignals.RevealsPrey"/>) and its next strike within <c>ambush_window_s</c> deals
/// <c>ambush_damage_mult</c> times its damage (<see cref="StatusEffectKind.Ambush"/>, spent by
/// <see cref="NpcAbilityDirector.SpendStrikeMultiplier"/>). An aware enemy, a provoked one, the end of the Breu or a
/// reset (the enemy woke from dormancy) silences the voice at once; the clock pauses until the enemy is unaware in the
/// Breu again.
/// </summary>
public sealed class VoiceLureAbility : INpcAbilityArchetype
{
    public const string AbilityId = "voice_lure";

    /// <summary>A walkable offset shorter than this means the voice would come from the enemy itself: no lure, in metres.</summary>
    public const float MinVoiceOffsetMeters = 0.25f;

    public string Id => AbilityId;

    public INpcAbilityParameters Parse(EnemyDefinition enemy, EffectJsonReader json)
    {
        ArgumentNullException.ThrowIfNull(json);
        float interval = json.RequireFloat("interval_s", min: 0.1f, max: 600f);
        float duration = json.RequireFloat("lure_duration_s", min: 0.1f, max: 60f);
        float offset = json.RequireFloat("lure_offset_m", min: MinVoiceOffsetMeters, max: 20f);
        float hearing = json.RequireFloat("hearing_radius_m", min: 0.1f, max: 60f);
        float trigger = json.RequireFloat("trigger_radius_m", min: 0.1f, max: 10f);
        float window = json.RequireFloat("ambush_window_s", min: 0.1f, max: 10f);
        float mult = json.RequireFloat("ambush_damage_mult", min: 1f, max: 5f);
        if (duration >= interval)
            throw json.Error("voice_lure needs lure_duration_s shorter than interval_s.");
        if (hearing <= offset + trigger)
            throw json.Error("voice_lure needs hearing_radius_m beyond lure_offset_m + trigger_radius_m, or no player could be lured.");
        return new VoiceLureParameters(interval, duration, offset, hearing, trigger, window, mult);
    }

    public INpcAbility CreateInstance(INpcAbilityParameters parameters) =>
        new Instance((VoiceLureParameters)parameters);

    private sealed class Instance : INpcAbility
    {
        private readonly VoiceLureParameters _p;
        private float _readySeconds;
        private bool _luring;
        private float _lureRemaining;
        private Vector3 _offset;

        public Instance(VoiceLureParameters p) => _p = p;

        public string Id => AbilityId;

        public NpcAbilitySignals Tick(float dt, in NpcAbilityContext context)
        {
            var situation = context.Situation;
            if (!situation.IsBreu || !situation.IsUnaware)
            {
                if (_luring)
                    End(context.Self, context.Events, VoiceLureEnd.Interrupted);
                return NpcAbilitySignals.None;
            }

            // Start-to-start cadence; a lure that is due waits for a player within hearing.
            _readySeconds = MathF.Min(_readySeconds + dt, _p.IntervalSeconds);
            if (_luring)
                return TickLure(dt, in context);

            if (_readySeconds >= _p.IntervalSeconds && situation.Prey is { } prey)
                TryStart(prey, in context);
            return NpcAbilitySignals.None;
        }

        public void Reset(Actor self, IEventBus events)
        {
            if (_luring)
                End(self, events, VoiceLureEnd.Interrupted);
            _readySeconds = 0f;
            _lureRemaining = 0f;
            _offset = Vector3.Zero;
        }

        private NpcAbilitySignals TickLure(float dt, in NpcAbilityContext context)
        {
            var self = context.Self;
            // The enemy keeps patrolling: the voice is re-kept on walkable ground in a clear line from it every step.
            var voice = VoicePoint(self, self.Position + _offset, context.World);
            if (context.Situation.Prey is { } prey &&
                HorizontalDistance(prey.Position, voice) <= _p.TriggerRadiusMeters &&
                (context.World?.IsWithinReach(voice, prey.Position) ?? true))
            {
                End(self, context.Events, VoiceLureEnd.Sprung);
                self.StatusEffects.RefreshOrAdd(
                    new ActiveStatusEffect(StatusEffectKind.Ambush, _p.AmbushWindowSeconds, _p.AmbushDamageMult, AbilityId));
                return NpcAbilitySignals.RevealsPrey;
            }

            _lureRemaining -= dt;
            if (_lureRemaining <= 0f)
                End(self, context.Events, VoiceLureEnd.Expired);
            return NpcAbilitySignals.None;
        }

        private void TryStart(Actor prey, in NpcAbilityContext context)
        {
            var self = context.Self;
            var toPrey = new Vector3(prey.Position.X - self.Position.X, 0f, prey.Position.Z - self.Position.Z);
            float distance = toPrey.Length();
            if (distance > _p.HearingRadiusMeters || distance <= 1e-4f)
                return;

            // Toward the player, never past them.
            var desired = self.Position + toPrey * (MathF.Min(_p.LureOffsetMeters, distance) / distance);
            var point = VoicePoint(self, desired, context.World);
            var offset = new Vector3(point.X - self.Position.X, 0f, point.Z - self.Position.Z);

            // A wall right ahead leaves no place to throw the voice from; a player already standing on the trap was
            // never lured: no voice until they are outside its ring.
            if (offset.Length() < MinVoiceOffsetMeters ||
                HorizontalDistance(prey.Position, self.Position + offset) <= _p.TriggerRadiusMeters)
                return;

            _luring = true;
            _offset = offset;
            _lureRemaining = _p.LureDurationSeconds;
            _readySeconds = 0f;
            context.Events.Publish(new VoiceLureStarted(self.Id, point, offset, _p.LureDurationSeconds));
        }

        private static Vector3 VoicePoint(Actor self, Vector3 desired, INpcAbilityWorld? world) =>
            world?.FurthestWalkablePoint(self.Position, desired) ?? desired;

        private void End(Actor self, IEventBus events, VoiceLureEnd reason)
        {
            _luring = false;
            events.Publish(new VoiceLureEnded(self.Id, reason));
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return MathF.Sqrt(dx * dx + dz * dz);
        }
    }
}
