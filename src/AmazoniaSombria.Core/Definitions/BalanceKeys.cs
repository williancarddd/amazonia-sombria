namespace AmazoniaSombria.Core.Definitions;

/// <summary>
/// Names of every <c>balance_constants</c> row read by the code, so a renamed or deleted seed row breaks
/// a content test instead of silently running on a C# literal (§11.4 item 7, R3-05). Read them with the
/// fail-fast <see cref="GameDataSet.GetConstant"/>.
/// </summary>
public static class BalanceKeys
{
    // D11 vitals and Sap (GDD Bloco 4)
    public const string HealthPerVitality = "hp_per_vitality";
    public const string HealthPerLevel = "hp_per_level";
    public const string SapPerSpirit = "sap_per_spirit";
    public const string SapRegenBase = "sap_regen_base";
    public const string SapRegenPerSpirit = "sap_regen_per_spirit";
    public const string SapRegenDelaySeconds = "sap_regen_delay_s";
    public const string CampfireRecoveryDelaySeconds = "campfire_recovery_delay_s";
    public const string CampfireRecoveryDurationSeconds = "campfire_recovery_duration_s";
    public const string CampfireRecoveryRadiusMeters = "campfire_recovery_radius_m";
    public const string CombatMusicExitDelaySeconds = "combat_music_exit_delay_s";

    // D11 damage pipeline (§8.12)
    public const string PowerDivisor = "power_divisor";
    public const string CritBase = "crit_base";
    public const string CritPerDexterity = "crit_per_dexterity";
    public const string CritMax = "crit_max";
    public const string CritMultiplier = "crit_multiplier";
    public const string DefensePerVitality = "defense_per_vitality";
    public const string AttackPowerPerStrength = "attack_power_per_strength";
    public const string ShieldPerVitality = "shield_per_vitality";
    public const string DefenseConstant = "defense_constant";
    public const string MarkedDamageBonusMult = "marked_damage_bonus_mult";
    public const string WeakenedDamageMult = "weakened_damage_mult";
    public const string SlowMoveSpeedFloor = "slow_move_speed_floor";
    public const string BossStunDurationMult = "boss_stun_duration_mult";
    public const string BossSlowMaxRatio = "boss_slow_max_ratio";
    public const string EnemyReturnHealRatePerSecond = "enemy_return_heal_rate_per_s";
    public const string ConsumableHealthPercent = "consumable_health_percent";
    public const string ConsumableSapPercent = "consumable_sap_percent";
    public const string RangedAttackMoveSpeedMult = "ranged_attack_move_speed_mult";

    // Movement (D11, D32)
    public const string DodgeDistanceMeters = "dodge_distance_m";
    public const string DodgeDurationSeconds = "dodge_duration_s";
    public const string DodgeIFramesSeconds = "dodge_iframes_s";
    public const string DodgeCooldownSeconds = "dodge_cooldown_s";
    public const string JumpDistanceMeters = "jump_distance_m";
    public const string JumpHeightMeters = "jump_height_m";
    public const string JumpDurationSeconds = "jump_duration_s";
    public const string JumpCooldownSeconds = "jump_cooldown_s";
    public const string PlayerMoveSpeedMps = "player_move_speed_mps";

    // Basic attack, weapons and player projectiles (D34/D35)
    public const string BasicAttackDamage = "basic_attack_damage";
    public const string BasicAttackRangeMeters = "basic_attack_range_m";
    public const string BasicAttackArcCos = "basic_attack_arc_cos";
    public const string BasicAttackKnockbackMeters = "basic_attack_knockback_m";
    public const string BasicAttackRangedKnockbackMult = "basic_attack_ranged_knockback_mult";
    public const string BasicAttackWindupSeconds = "basic_attack_windup_s";
    public const string BasicAttackCooldownSeconds = "basic_attack_cooldown_s";
    public const string AttackSpeedPerDexterity = "attack_speed_per_dexterity";
    public const string MaxAttackSpeedMult = "max_attack_speed_mult";
    public const string PlayerProjectileHitRadiusMeters = "player_projectile_hit_radius_m";
    public const string HitStopSeconds = "hit_stop_s";
    public const string HitStopLightMult = "hit_stop_light_mult";
    public const string HitStopHeavyMult = "hit_stop_heavy_mult";
    public const string HitStopRangedBasicMult = "hit_stop_ranged_basic_mult";
    public const string HitStopMediumMult = "hit_stop_medium_mult";
    public const string HitStopCriticalMult = "hit_stop_critical_mult";
    public const string HitStopLineStrikeMult = "hit_stop_line_strike_mult";
    public const string HitStopConductionMult = "hit_stop_conduction_mult";

    // Abilities (§8.11) and elemental combos
    public const string SkillMinLineRangeMeters = "skill_min_line_range_m";
    public const string SkillMinDashDistanceMeters = "skill_min_dash_distance_m";
    public const string SkillProjectileHitRadiusMeters = "skill_projectile_hit_radius_m";
    public const string GroundZoneRefreshIntervalSeconds = "ground_zone_refresh_interval_s";
    public const string GroundZoneSlowLingerSeconds = "ground_zone_slow_linger_s";
    public const string GroundZoneInitialSlowSeconds = "ground_zone_initial_slow_s";
    public const string StormConductDamageMult = "storm_conduct_damage_mult";
    public const string StormConductStunSeconds = "storm_conduct_stun_s";
    public const string StormConductShockSeconds = "storm_conduct_shock_s";

    // Enemies and encounters
    public const string EnemyAttackKnockbackMeters = "enemy_attack_knockback_m";
    public const string EnemyProjectileSpeedMps = "enemy_projectile_speed_mps";
    public const string EnemyProjectileHitRadiusMeters = "enemy_projectile_hit_radius_m";
    public const string EnemyProvokedMemorySeconds = "enemy_provoked_memory_s";
    public const string TrainingPostMaxHealth = "training_post_max_health";
    public const string BossVoiceEchoScreamCooldownSeconds = "boss_voice_echo_scream_cd_s";
    public const string BossVoiceEchoScreamRadiusMeters = "boss_voice_echo_scream_radius_m";
    public const string ObjectiveEncounterActivationRadiusMeters = "objective_encounter_activation_radius_m";
    public const string ObjectiveEncounterSpawnRadiusMeters = "objective_encounter_spawn_radius_m";

    // Mission objective goals (Core/Missions/ObjectiveGoals)
    public const string ObjectiveReachRadiusMeters = "objective_reach_radius_m";
    public const string ObjectiveStealthGoalRadiusMeters = "objective_stealth_goal_radius_m";
    public const string ObjectiveEscortArrivalRadiusMeters = "objective_escort_arrival_radius_m";
    public const string ObjectivePuzzleAlignRadiusMeters = "objective_puzzle_align_radius_m";

    // Stealth (Marco 2)
    public const string StealthAwarenessFillRate = "stealth_awareness_fill_rate";
    public const string StealthAwarenessDecayRate = "stealth_awareness_decay_rate";
    public const string StealthCoverRevealDistanceMeters = "stealth_cover_reveal_dist_m";
    public const string CoverRevealAfterActionSeconds = "cover_reveal_after_action_s";
    public const string BossRespawnSeconds = "boss_respawn_s";
    public const string BossLootChance = "boss_loot_chance";
    public const string BossLootMaxStacks = "boss_loot_max_stacks";
    public const string BossLootMaxQuantity = "boss_loot_max_quantity";

    // Epilogue (O Nascer de Kuaracy)
    public const string EpilogueDelaySeconds = "epilogue_delay_s";

    // Escort (M3)
    public const string EscortMaxHealth = "escort_max_health";
    public const string EscortFollowSpeedMps = "escort_follow_speed_mps";
    public const string EscortWaveIntervalSeconds = "escort_wave_interval_s";
    public const string EscortWaveMaxAlive = "escort_wave_max_alive";
    public const string EscortWaveMinRadiusMeters = "escort_wave_min_radius_m";
    public const string EscortWaveMaxRadiusMeters = "escort_wave_max_radius_m";
    public const string EscortDeathAnimationSeconds = "escort_death_animation_s";
    public const string EscortHurtAnimationSeconds = "escort_hurt_animation_s";

    // Items, progression and session
    public const string ConsumableHealDurationSeconds = "consumable_heal_duration_s";
    public const string ExtractCooldownSeconds = "extract_cooldown_s";
    public const string RespecCooldownSeconds = "respec_cooldown_seconds";
    public const string PlayerDeathSequenceSeconds = "player_death_sequence_s";
    public const string AutosaveIntervalSeconds = "autosave_interval_s";

    /// <summary>Clock hours per real second the view travels to a mission period (V103).</summary>
    public const string TimeOfDayLocalBlendHoursPerSecond = "time_of_day_local_blend_hours_per_s";
    public const string PickupRespawnSeconds = "pickup_respawn_s";
    public const string PickupCollectMinSeconds = "pickup_collect_min_s";
    public const string PickupCollectMaxSeconds = "pickup_collect_max_s";
    public const string ActorActivityRadiusMeters = "actor_activity_radius_m";
    public const string ActorActivityHysteresisMeters = "actor_activity_hysteresis_m";

    // Dialogue presentation (V63)
    public const string DialogueAdvanceGraceSeconds = "dialogue_advance_grace_s";

    // The player's body before a path is chosen at the Totem (PI-12)
    public const string PreClassHealth = "pre_class_health";
    public const string PreClassSap = "pre_class_sap";
    public const string PreClassAttributePoints = "pre_class_attribute_points";

    // Melee basic attack reach floor (PI-2)
    public const string MeleeMinReachMeters = "melee_min_reach_m";

    // Ambient fauna (Core/World/AmbientFauna, V110)
    public const string FaunaSpawnIntervalSeconds = "fauna_spawn_interval_s";
    public const string FaunaFlyoverAltitudeMeters = "fauna_flyover_altitude_m";
    public const string FaunaFlyoverSpeedMps = "fauna_flyover_speed_mps";
    public const string FaunaGroundSpawnRadiusMeters = "fauna_ground_spawn_radius_m";
    public const string FaunaDespawnRadiusMeters = "fauna_despawn_radius_m";
    public const string FaunaJaguarFleeRadiusMeters = "fauna_jaguar_flee_radius_m";
    public const string FaunaJaguarFleeSpeedMps = "fauna_jaguar_flee_speed_mps";
    public const string FaunaOwlWatchRadiusMeters = "fauna_owl_watch_radius_m";
    public const string FaunaOwlFlyAwayRadiusMeters = "fauna_owl_flyaway_radius_m";
}
