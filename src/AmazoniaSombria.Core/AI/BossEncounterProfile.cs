using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.AI;

/// <summary>Numbers of the <c>mist_pulse</c> special (M4 O Eco da Voz) from <c>behavior_json.mist_pulse</c>.</summary>
public sealed record MistPulseProfile(
    float DamageMult,
    float PushMeters,
    float BoltDamageMult,
    float BoltRangeMeters,
    float BoltSpeedMult,
    float BoltSpreadRadians,
    float InitialCooldownMult);

/// <summary>Poison patch trail left by a walking metamorphic boss form (§8.13).</summary>
public sealed record PoisonTrailProfile(
    float EmitSpacingMeters,
    float PatchRadiusMeters,
    float PatchLifetimeSeconds,
    float PoisonDurationSeconds,
    float PoisonTickIntervalSeconds,
    float PoisonDamagePerTick);

/// <summary>
/// Extra spritesheets of a boss that changes body (<c>behavior_json.sprite_sheets</c>, V106): file stems next to the
/// catalogued sheet. <see cref="Forms"/> holds the 2A forms of fear, <see cref="Transition"/> the shell opening and
/// <see cref="Core"/> the 2B true form. The catalogued sheet itself is the shapeless mass.
/// </summary>
public sealed record BossSpriteSheets(string Forms, string Transition, string Core);

/// <summary>Telegraphed radial thorn attack, configured per boss encounter.</summary>
public sealed record ThornBurstProfile(float RadiusMeters, float WindupSeconds, float DamageMultiplier, float PushMeters);

/// <summary>Telegraphed high-speed lunge across the arena (e.g. jaguar shadow form).</summary>
public sealed record ShadowLungeProfile(
    float WindupSeconds,
    float DashDistanceMeters,
    float DashDurationSeconds,
    float HitRadiusMeters,
    float DamageMultiplier,
    float PushMeters);

/// <summary>Telegraphed blink behind the target followed by a radial fear pulse (e.g. faceless mother form).</summary>
public sealed record FearBlinkProfile(
    float WindupSeconds,
    float BlinkBehindDistanceMeters,
    float PulseRadiusMeters,
    float DamageMultiplier,
    float PushMeters);

/// <summary>Telegraphed radial volley of glowing orbs (e.g. 2B Dead Lights core).</summary>
public sealed record DeadLightsOrbsProfile(
    float WindupSeconds,
    int OrbCount,
    float OrbRangeMeters,
    float OrbSpeedMetersPerSecond,
    float DamageMultiplier);

/// <summary>Telegraphed piercing lane beam (e.g. 2B Dead Lights core).</summary>
public sealed record DeadLightsBeamProfile(
    float WindupSeconds,
    float RangeMeters,
    float WidthMeters,
    float DamageMultiplier,
    float PushMeters);

/// <summary>
/// Boss encounter data from the enemy's <c>behavior_json</c> (§8.13): when it spawns, its phases (health threshold
/// or scripted, aggression, attack pattern, adds, toast, M8 stage/form), its special-attack numbers and how much a
/// carried light hastens each phase change (V56), and the optional <c>boss_phase</c> dialogues the encounter plays: an
/// intro when the boss enters the world and a defeat scene when its fight is won. Malformed or incomplete data fails fast with
/// <see cref="ContentValidationException"/>.
/// </summary>
public sealed record BossEncounterProfile(
    bool SpawnOnObjective,
    string? SpawnToastKey,
    IReadOnlyList<BossPhaseDefinition> Phases,
    MistPulseProfile? MistPulse,
    string? SucceededById,
    float LightPhaseLeadRatio,
    float PatternCooldownSeconds,
    PoisonTrailProfile? PoisonTrail,
    ThornBurstProfile? ThornBurst,
    BossSpriteSheets? SpriteSheets = null,
    string? IntroDialogueId = null,
    string? DefeatDialogueId = null,
    ShadowLungeProfile? ShadowLunge = null,
    FearBlinkProfile? FearBlink = null,
    DeadLightsOrbsProfile? DeadLightsOrbs = null,
    DeadLightsBeamProfile? DeadLightsBeam = null)
{
    public const string MistPulseAttackId = "mist_pulse";
    public const string ThornBurstAttackId = "thorn_burst";
    public const string ShadowLungeAttackId = "shadow_lunge";
    public const string FearBlinkAttackId = "fear_blink";
    public const string DeadLightsOrbsAttackId = "dead_lights_orbs";
    public const string DeadLightsBeamAttackId = "dead_lights_beam";

    /// <summary>Largest share of health a carried light may bring a phase change forward.</summary>
    public const float MaxLightPhaseLeadRatio = 0.5f;

    private static readonly HashSet<string> KnownAttacks = new(StringComparer.Ordinal)
    {
        MistPulseAttackId,
        ThornBurstAttackId,
        ShadowLungeAttackId,
        FearBlinkAttackId,
        DeadLightsOrbsAttackId,
        DeadLightsBeamAttackId,
    };

    public bool UsesMistPulse => Phases.Any(p => p.AttackPattern.Contains(MistPulseAttackId));
    public bool UsesThornBurst => Phases.Any(p => p.AttackPattern.Contains(ThornBurstAttackId));
    public bool UsesShadowLunge => Phases.Any(p => p.AttackPattern.Contains(ShadowLungeAttackId));
    public bool UsesFearBlink => Phases.Any(p => p.AttackPattern.Contains(FearBlinkAttackId));
    public bool UsesDeadLightsOrbs => Phases.Any(p => p.AttackPattern.Contains(DeadLightsOrbsAttackId));
    public bool UsesDeadLightsBeam => Phases.Any(p => p.AttackPattern.Contains(DeadLightsBeamAttackId));

    /// <summary>True when a carried light (the Lanterna de Copaíba) near the boss hastens its phase changes.</summary>
    public bool ReactsToLight => LightPhaseLeadRatio > 0f;

    /// <summary>Every enemy id a phase summons (validated against the bestiary at session start).</summary>
    public IEnumerable<string> ReinforcementIds => Phases.Where(p => p.Adds is not null).Select(p => p.Adds!.EnemyId);

    public BossPhaseMachine CreatePhaseMachine() => new(Phases);

    /// <summary>Strict parse of a boss row (see <see cref="EnemyBehaviorCatalog.Parse"/>).</summary>
    public static BossEncounterProfile From(EnemyDefinition enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        if (!enemy.IsBoss)
            throw new ArgumentException($"Enemy '{enemy.Id}' is not a boss.", nameof(enemy));
        return EnemyBehaviorCatalog.Parse(enemy, ContentValidationMode.Strict).Boss!;
    }

    internal static BossEncounterProfile Read(EnemyDefinition enemy, BehaviorJsonReader json)
    {
        var phases = ReadPhases(json);
        var mistElement = json.OptionalObject("mist_pulse");
        MistPulseProfile? mist = mistElement is null ? null : ReadMistPulse(mistElement);
        var thornElement = json.OptionalObject("thorn_burst");
        ThornBurstProfile? thorn = thornElement is null ? null : ReadThornBurst(thornElement);
        var lungeElement = json.OptionalObject("shadow_lunge");
        ShadowLungeProfile? lunge = lungeElement is null ? null : ReadShadowLunge(lungeElement);
        var blinkElement = json.OptionalObject("fear_blink");
        FearBlinkProfile? blink = blinkElement is null ? null : ReadFearBlink(blinkElement);
        var orbsElement = json.OptionalObject("dead_lights_orbs");
        DeadLightsOrbsProfile? orbs = orbsElement is null ? null : ReadDeadLightsOrbs(orbsElement);
        var beamElement = json.OptionalObject("dead_lights_beam");
        DeadLightsBeamProfile? beam = beamElement is null ? null : ReadDeadLightsBeam(beamElement);
        var trailElement = json.OptionalObject("poison_trail");
        PoisonTrailProfile? trail = trailElement is null ? null : ReadPoisonTrail(trailElement);
        if (mist is null && phases.Any(p => p.AttackPattern.Contains(MistPulseAttackId)))
            throw json.Error("a phase uses mist_pulse but there is no 'mist_pulse' object.");
        if (mist is not null && !phases.Any(p => p.AttackPattern.Contains(MistPulseAttackId)))
            throw json.Error("'mist_pulse' is set but no phase uses it.");
        if (thorn is null && phases.Any(p => p.AttackPattern.Contains(ThornBurstAttackId)))
            throw json.Error("a phase uses thorn_burst but there is no 'thorn_burst' object.");
        if (thorn is not null && !phases.Any(p => p.AttackPattern.Contains(ThornBurstAttackId)))
            throw json.Error("'thorn_burst' is set but no phase uses it.");
        if (lunge is null && phases.Any(p => p.AttackPattern.Contains(ShadowLungeAttackId)))
            throw json.Error("a phase uses shadow_lunge but there is no 'shadow_lunge' object.");
        if (lunge is not null && !phases.Any(p => p.AttackPattern.Contains(ShadowLungeAttackId)))
            throw json.Error("'shadow_lunge' is set but no phase uses it.");
        if (blink is null && phases.Any(p => p.AttackPattern.Contains(FearBlinkAttackId)))
            throw json.Error("a phase uses fear_blink but there is no 'fear_blink' object.");
        if (blink is not null && !phases.Any(p => p.AttackPattern.Contains(FearBlinkAttackId)))
            throw json.Error("'fear_blink' is set but no phase uses it.");
        if (orbs is null && phases.Any(p => p.AttackPattern.Contains(DeadLightsOrbsAttackId)))
            throw json.Error("a phase uses dead_lights_orbs but there is no 'dead_lights_orbs' object.");
        if (orbs is not null && !phases.Any(p => p.AttackPattern.Contains(DeadLightsOrbsAttackId)))
            throw json.Error("'dead_lights_orbs' is set but no phase uses it.");
        if (beam is null && phases.Any(p => p.AttackPattern.Contains(DeadLightsBeamAttackId)))
            throw json.Error("a phase uses dead_lights_beam but there is no 'dead_lights_beam' object.");
        if (beam is not null && !phases.Any(p => p.AttackPattern.Contains(DeadLightsBeamAttackId)))
            throw json.Error("'dead_lights_beam' is set but no phase uses it.");
        if (trail is not null && !phases.Any(p => p.Stage == "2A"))
            throw json.Error("'poison_trail' requires at least one stage '2A' phase.");
        float patternCooldown = json.OptionalFloat("pattern_cooldown_s", 0.1f) ?? 0f;
        bool usesTelegraphedSpecial = phases.Any(p =>
            p.AttackPattern.Contains(ThornBurstAttackId) ||
            p.AttackPattern.Contains(ShadowLungeAttackId) ||
            p.AttackPattern.Contains(FearBlinkAttackId) ||
            p.AttackPattern.Contains(DeadLightsOrbsAttackId) ||
            p.AttackPattern.Contains(DeadLightsBeamAttackId));
        if (usesTelegraphedSpecial && patternCooldown <= 0f)
            throw json.Error("a telegraphed boss special encounter needs 'pattern_cooldown_s'.");

        float lead = json.OptionalFloat("light_phase_lead_ratio", 0f, MaxLightPhaseLeadRatio) ?? 0f;
        if (lead > 0f && phases.Length < 2)
            throw json.Error("'light_phase_lead_ratio' needs a later phase to hasten.");
        // The lead must never push a later phase to full health, or the light would skip the first form (R2-B review).
        for (int i = 1; i < phases.Length; i++)
        {
            if (phases[i].EnterBelowHealthRatio is { } threshold && threshold + lead >= 1f)
                throw json.Error($"phase '{phases[i].Name}' threshold {threshold} plus 'light_phase_lead_ratio' {lead} reaches full health.");
        }

        // Consecutive health thresholds must be further apart than the lead, or after a phase entry the next gate
        // (threshold + lead) could sit above current health and stall the boss (R4-A review N3).
        float? previous = null;
        for (int i = 0; i < phases.Length; i++)
        {
            if (phases[i].EnterBelowHealthRatio is not { } threshold)
                continue;
            if (previous is { } above && i > 0 && above - threshold <= lead)
                throw json.Error($"phase '{phases[i].Name}' threshold {threshold} is not more than 'light_phase_lead_ratio' {lead} below the previous one ({above}).");
            previous = threshold;
        }

        var sheetsElement = json.OptionalObject("sprite_sheets");
        BossSpriteSheets? sheets = sheetsElement is null ? null : ReadSpriteSheets(sheetsElement);
        if (sheets is not null && !phases.Any(p => p.Stage == "2A") && !phases.Any(p => p.Stage == "2B"))
            throw json.Error("'sprite_sheets' needs a phase with stage '2A' or '2B'.");
        if (sheets is not null && phases.Any(p => p.Stage == "2A" && string.IsNullOrWhiteSpace(p.Form)))
            throw json.Error("with 'sprite_sheets', every stage '2A' phase needs a 'form'.");

        string? successor = json.OptionalString("succeeded_by");
        if (string.Equals(successor, enemy.Id, StringComparison.Ordinal))
            throw json.Error("'succeeded_by' names the boss itself.");

        return new BossEncounterProfile(
            json.OptionalFlag("spawn_on_objective"),
            json.OptionalString("spawn_toast_key"),
            phases,
            mist,
            successor,
            lead,
            patternCooldown,
            trail,
            thorn,
            sheets,
            json.OptionalString("intro_dialogue_id"),
            json.OptionalString("defeat_dialogue_id"),
            lunge,
            blink,
            orbs,
            beam);
    }

    private static BossSpriteSheets ReadSpriteSheets(BehaviorJsonReader sheets) =>
        new(sheets.RequireString("forms"), sheets.RequireString("transition"), sheets.RequireString("core"));

    private static BossPhaseDefinition[] ReadPhases(BehaviorJsonReader json)
    {
        var phases = new List<BossPhaseDefinition>();
        float? previousThreshold = null;
        int index = 0;
        foreach (var phase in json.RequireObjectArray("phases"))
        {
            index++;
            string id = phase.RequireString("id");
            float? threshold = phase.OptionalFloat("enter_below_health_ratio", 0.01f, 1f);
            if (index == 1 && threshold is not 1f)
                throw phase.Error("the first phase must enter at health ratio 1.0.");
            if (index > 1 && threshold is 1f)
                throw phase.Error("only the first phase may enter at health ratio 1.0.");
            if (threshold is { } t)
            {
                if (previousThreshold is { } prev && t >= prev)
                    throw phase.Error("health thresholds must decrease from phase to phase.");
                previousThreshold = t;
            }

            var pattern = phase.OptionalStringArray("pattern");
            foreach (string attack in pattern)
            {
                if (!KnownAttacks.Contains(attack))
                    throw phase.Error($"unknown attack '{attack}'.");
            }

            bool firesMist = pattern.Contains(MistPulseAttackId);
            int? bolts = phase.OptionalPositiveInt("mist_bolts");
            if (firesMist && bolts is null)
                throw phase.Error("a mist_pulse phase needs 'mist_bolts'.");
            if (!firesMist && bolts is not null)
                throw phase.Error("'mist_bolts' is set but the phase does not fire mist_pulse.");

            var adds = phase.OptionalObject("adds");
            phases.Add(new BossPhaseDefinition(
                PhaseIndex: index,
                Name: id,
                EnterBelowHealthRatio: threshold,
                AttackPattern: pattern,
                AggressionMultiplier: phase.OptionalFloat("aggression_mult", 1f) ?? 1f,
                Stage: phase.OptionalString("stage"),
                Form: phase.OptionalString("form"),
                MistBolts: bolts ?? 0,
                Adds: adds is null ? null : ReadAdds(adds),
                ToastKey: phase.OptionalString("toast_key")));
        }
        return phases.ToArray();
    }

    private static BossAddWave ReadAdds(BehaviorJsonReader adds) =>
        new(
            adds.RequireString("enemy_id"),
            adds.RequirePositiveInt("count"),
            adds.RequireFloat("spread_m", 0f),
            adds.RequireFloat("offset_z_m"),
            adds.RequireFloat("patrol_radius_m", 0f));

    private static MistPulseProfile ReadMistPulse(BehaviorJsonReader mist) =>
        new(
            mist.RequireFloat("damage_mult", 0f),
            mist.RequireFloat("push_m", 0f),
            mist.RequireFloat("bolt_damage_mult", 0f),
            mist.RequireFloat("bolt_range_m", 0.1f),
            mist.RequireFloat("bolt_speed_mult", 0.01f),
            mist.RequireFloat("bolt_spread_rad", 0f, MathF.PI),
            mist.RequireFloat("initial_cooldown_mult", 0f));

    private static PoisonTrailProfile ReadPoisonTrail(BehaviorJsonReader trail) =>
        new(
            trail.RequireFloat("emit_spacing_m", 0.1f),
            trail.RequireFloat("patch_radius_m", 0.1f),
            trail.RequireFloat("patch_lifetime_s", 0.1f),
            trail.RequireFloat("poison_duration_s", 0.01f),
            trail.RequireFloat("poison_tick_interval_s", 0.01f),
            trail.RequireFloat("poison_damage_per_tick", 0.01f));

    private static ThornBurstProfile ReadThornBurst(BehaviorJsonReader thorn) =>
        new(
            thorn.RequireFloat("radius_m", 0.1f),
            thorn.RequireFloat("windup_s", 0.01f),
            thorn.RequireFloat("damage_mult", 0f),
            thorn.RequireFloat("push_m", 0f));

    private static ShadowLungeProfile ReadShadowLunge(BehaviorJsonReader lunge) =>
        new(
            lunge.RequireFloat("windup_s", 0.01f),
            lunge.RequireFloat("dash_distance_m", 0.5f),
            lunge.RequireFloat("dash_duration_s", 0.05f),
            lunge.RequireFloat("hit_radius_m", 0.2f),
            lunge.RequireFloat("damage_mult", 0f),
            lunge.RequireFloat("push_m", 0f));

    private static FearBlinkProfile ReadFearBlink(BehaviorJsonReader blink) =>
        new(
            blink.RequireFloat("windup_s", 0.01f),
            blink.RequireFloat("blink_behind_m", 0.5f),
            blink.RequireFloat("pulse_radius_m", 0.5f),
            blink.RequireFloat("damage_mult", 0f),
            blink.RequireFloat("push_m", 0f));

    private static DeadLightsOrbsProfile ReadDeadLightsOrbs(BehaviorJsonReader orbs) =>
        new(
            orbs.RequireFloat("windup_s", 0.01f),
            orbs.RequirePositiveInt("orb_count"),
            orbs.RequireFloat("orb_range_m", 1f),
            orbs.RequireFloat("orb_speed_mps", 0.5f),
            orbs.RequireFloat("damage_mult", 0f));

    private static DeadLightsBeamProfile ReadDeadLightsBeam(BehaviorJsonReader beam) =>
        new(
            beam.RequireFloat("windup_s", 0.01f),
            beam.RequireFloat("range_m", 1f),
            beam.RequireFloat("width_m", 0.3f),
            beam.RequireFloat("damage_mult", 0f),
            beam.RequireFloat("push_m", 0f));
}
