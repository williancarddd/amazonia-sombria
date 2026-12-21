using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Events;

/// <summary>
/// What the ground underfoot is made of: drives footstep audio, movement speed, footprints and the
/// minimap palette. The names line up with the <c>ground_material</c> layer of §8.20.5, which the Tiled
/// reader will author directly in Phase 1; new values are appended so existing ordinals stay stable.
/// </summary>
public enum SurfaceMaterial
{
    /// <summary>Damp leaf litter of the shaded terra firme understory: the default forest ground.</summary>
    ForestFloor,

    /// <summary>Bare earth of a worn trail, packed hard by traffic.</summary>
    Dirt,

    /// <summary>Igapó bank or a track churned wet: soft, slow and loud.</summary>
    Mud,

    /// <summary>Rock outcrop and quarry stone.</summary>
    Stone,

    /// <summary>Boards, decking and felled logs.</summary>
    Wood,

    /// <summary>Open water deep enough to wade through.</summary>
    Water,

    /// <summary>Open growth of a clearing, where light reaches the floor (§8.20.5 <c>grass</c>).</summary>
    Grass,

    /// <summary>Ankle-deep margin where the creek meets its bank.</summary>
    ShallowWater,

    /// <summary>Sand and gravel of the creek margin (§8.20.5 <c>riverbed</c>).</summary>
    Riverbed,

    /// <summary>Powdery fall around the crater (§8.20.5 <c>crater_ash</c>), authored per region in Phase 3.</summary>
    Ash,
}

public enum UiSound
{
    Click,
    Select,
    Confirm,
    Back,
    Error,
    Toggle,
    Alert,
}

/// <summary>
/// One foot coming down. Carries what presentation needs so the feedback side never has to reach into
/// gameplay state: <paramref name="YawRadians"/> orients the print and <paramref name="MudLoad"/> says
/// how dirty the boot was when it pressed down.
/// </summary>
public readonly record struct ActorFootstep(
    Vector3 Position,
    SurfaceMaterial Surface,
    bool Sprinting,
    float YawRadians = 0f,
    float MudLoad = 0f);
public readonly record struct ActorDodged(Vector3 Position, Vector3 Direction);
public readonly record struct ActorJumped(Vector3 Position, Vector3 Direction);
public readonly record struct ActorLanded(Vector3 Position, SurfaceMaterial Surface, float PeakHeightMeters);
public readonly record struct ActorEnteredWater(Vector3 Position, float SpeedMetersPerSecond);
public readonly record struct ActorHurt(int ActorId, Vector3 Position, float Damage, bool IsCritical);
public readonly record struct ActorKilled(int ActorId, Vector3 Position, string? DefinitionId = null, Faction Faction = Faction.Hostile);
/// <summary>
/// A hit resolved (<c>CombatResolver</c> step 8): <paramref name="Amount"/> is the health it actually took.
/// <paramref name="HeldByHealthGate"/> is true when a boss's health gate (V62) kept part or all of it, so a hit that
/// took nothing there reads as "the form resists" rather than as a shield absorbing it (Q-20).
/// </summary>
public readonly record struct DamageApplied(ActorId Source, ActorId Target, string? SkillId, float Amount, bool IsCritical, Vector3 HitPoint, Vector3 Knockback, bool HeldByHealthGate = false);
/// <summary>
/// A hit pushed <paramref name="Target"/> through the movement owner (collision respected, V12):
/// <paramref name="Position"/> is where it ended and <paramref name="Displacement"/> the distance actually travelled
/// (shorter than the requested push when a blocker stopped it; zero when pinned against one).
/// </summary>
public readonly record struct KnockbackApplied(ActorId Target, Vector3 Position, Vector3 Displacement);
public readonly record struct AbilityCast(ActorId Caster, string SkillId, Vector3 Origin, Vector3 Direction, Vector3? TargetPoint = null);
public readonly record struct EnemyStateEntered(ActorId Enemy, string EnemyDefinitionId, string StateId, Vector3 Position);
/// <summary>A basic attack swing began; its hit resolves after <paramref name="WindupSeconds"/> of simulated time (I-18).</summary>
public readonly record struct BasicAttackStarted(
    ActorId Attacker,
    Vector3 Origin,
    Vector3 Direction,
    float WindupSeconds,
    string? WeaponItemId = null,
    string? CombatRange = null,
    string? VfxProfile = null,
    int VariationSeed = 0);

/// <summary>Updates the facing direction of an in-progress basic attack without restarting its animation.</summary>
public readonly record struct BasicAttackAimChanged(ActorId Attacker, Vector3 Direction);

/// <summary>A melee basic attack reached its impact frame (I-18) after windup.</summary>
public readonly record struct BasicAttackResolved(
    ActorId Attacker,
    Vector3 Origin,
    Vector3 Direction,
    string? WeaponItemId,
    string? CombatRange,
    string? VfxProfile,
    string? HitWeight,
    bool HitAny,
    int VariationSeed);

/// <summary>A ranged basic attack launched a physical projectile at the impact frame (I-18).</summary>
public readonly record struct PlayerProjectileLaunched(
    ActorId Attacker,
    int ProjectileId,
    string? WeaponItemId,
    string? VfxProfile,
    Vector3 Origin,
    Vector3 Direction,
    float SpeedMetersPerSecond,
    float MaxRangeMeters);

/// <summary>A player basic-attack projectile impacted a target, obstacle, or expired at max range.</summary>
public readonly record struct PlayerProjectileImpacted(
    ActorId Attacker,
    int ProjectileId,
    string? WeaponItemId,
    string? VfxProfile,
    Vector3 Position,
    Vector3 Direction,
    bool HitTarget,
    bool HitObstacle);
public readonly record struct AbilityPhaseChanged(ActorId Caster, string SkillId, string Phase);
public readonly record struct AbilityTelegraphStarted(
    ActorId Caster,
    string SkillId,
    string ElementId,
    Vector3 Origin,
    Vector3 TargetPoint,
    Vector3 Direction,
    float RadiusMeters,
    float RangeMeters,
    float HalfWidthMeters,
    float WindupSeconds);
public readonly record struct AbilityZoneSpawned(
    int ZoneId,
    ActorId Caster,
    string SkillId,
    string ElementId,
    Vector3 Center,
    float RadiusMeters,
    float DurationSeconds,
    string ZoneTag);
public readonly record struct AbilityZoneExpired(
    int ZoneId,
    string SkillId,
    Vector3 Center,
    float RadiusMeters);
public readonly record struct AbilityLineStruck(
    ActorId Caster,
    string SkillId,
    string ElementId,
    Vector3 Origin,
    Vector3 Direction,
    float RangeMeters,
    float HalfWidthMeters,
    Vector3[] HitPoints);
public readonly record struct AbilityDashStruck(
    ActorId Caster,
    string SkillId,
    string ElementId,
    Vector3 Origin,
    Vector3 LandingPoint,
    Vector3 Direction,
    float RadiusMeters,
    Vector3[] HitPoints);
public readonly record struct AbilityZoneConducted(
    int ZoneId,
    ActorId Caster,
    string TriggerSkillId,
    string ZoneSkillId,
    Vector3 ZoneCenter,
    float ZoneRadiusMeters,
    Vector3 EntryPoint,
    Vector3[] ConductedTargets);
public readonly record struct ItemCollected(string ItemId, int Quantity);
/// <summary>A tool was granted directly to the player (without occupying a Bornal slot).</summary>
public readonly record struct ToolGranted(string ToolItemId);
public readonly record struct ItemConsumed(string ItemId);
public readonly record struct ItemRepaired(string ItemId, int RestoredDurability);
public readonly record struct EquipmentDegraded(int AffectedItemCount, int DeathCount);
public readonly record struct LevelUp(int NewLevel, int AttributePointsGained, int SkillPointsGained);
public readonly record struct SkillUnlocked(string SkillId, string GrantSource);
/// <summary>Rito da Muda (respec) completed at an eligible campfire (R-7).</summary>
public readonly record struct RespecPerformed(
    ActorId ActorId,
    string CampfireId,
    Vector3 CampfirePosition,
    Vector3 PlayerPosition,
    string ElementId,
    int RefundedAttributePoints,
    int RefundedSkillPoints);
/// <summary>Rito das Cinzas completed: player traveled through the campfire ashes to an unlocked village base.</summary>
public readonly record struct AshRitePerformed(
    string TargetZoneId,
    string TargetCampfireId,
    Vector3 FromPosition,
    Vector3 DestinationPosition);
public readonly record struct MissionStarted(string MissionId);
/// <summary>A failed mission was taken up again (V97).</summary>
public readonly record struct MissionRetried(string MissionId);
public readonly record struct ObjectiveUpdated(string MissionId, string ObjectiveId, int CurrentCount, int RequiredCount, bool Completed);
public readonly record struct MissionCompleted(string MissionId, int RewardXp, int RewardAmber, string? UnlockedZoneId);
public readonly record struct DialogueFinished(string DialogueId, string? MissionId);
public readonly record struct DialogueLinePresented(string DialogueId, string? SpeakerNpcId, string? VoiceCueId);
public readonly record struct ClueDiscovered(string DialogueId, string JournalEntryText);
public readonly record struct ShopTransactionCompleted(string ShopId, string ItemId, int Quantity, int AmberDelta, bool IsPurchase);
public readonly record struct RootSealOpened(string ZoneId, Vector3 Position);
public readonly record struct CampfireSaved(string CampfireId, Vector3 Position);
/// <summary>A tool was used; <paramref name="HidesUser"/> when its typed effect grants invisibility (smoke burst).</summary>
/// <summary>The player vanished into cover (V98), as with the spore cloud.</summary>
public readonly record struct PlayerConcealed(Vector3 Position);
public readonly record struct ToolUsed(ActorId ActorId, string ToolItemId, Vector3 Position, bool HidesUser);
public readonly record struct SealStoneAligned(string StoneId, int AlignedCount, int TotalCount, Vector3 Position);
public readonly record struct BossPhaseChanged(string BossId, int PhaseIndex, string PhaseName, Vector3 Position);

/// <summary>
/// An Eco-Faminto throws its mimicked voice (NPC ability <c>voice_lure</c>, V70): for <paramref name="DurationSeconds"/>
/// the voice comes from <paramref name="Position"/> (on the ground, where it began), a point that keeps the horizontal
/// <paramref name="Offset"/> from the enemy's feet while it moves. Presentation draws the ripple there and plays the voice.
/// </summary>
public readonly record struct VoiceLureStarted(ActorId Actor, Vector3 Position, Vector3 Offset, float DurationSeconds);

/// <summary>Why a voice lure stopped before or at the end of its duration (V70).</summary>
public enum VoiceLureEnd
{
    /// <summary>It played its whole duration and nobody came.</summary>
    Expired,

    /// <summary>The player came within its trigger radius: the enemy saw them and holds an ambush strike.</summary>
    Sprung,

    /// <summary>The enemy became aware of a target, or the Breu ended, before it was sprung.</summary>
    Interrupted,
}

/// <summary>The voice lure of <paramref name="Actor"/> stopped; presentation removes its ripple.</summary>
public readonly record struct VoiceLureEnded(ActorId Actor, VoiceLureEnd Reason);

/// <summary>
/// <paramref name="Attacker"/> throws the ambush strike its voice lure armed (V70), with its damage multiplied by
/// <paramref name="DamageMultiplier"/>; <paramref name="Position"/> is where the attacker stands. Published once per
/// ambush, hit or miss; a hit shows the multiplied amount in its <see cref="DamageApplied"/>.
/// </summary>
public readonly record struct AmbushStruck(ActorId Attacker, ActorId Target, float DamageMultiplier, Vector3 Position);
public readonly record struct UiFeedback(UiSound Sound);
