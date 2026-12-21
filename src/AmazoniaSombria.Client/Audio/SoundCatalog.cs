namespace AmazoniaSombria.Client.Audio;

public static class Cues
{
    public const string StepForest = "step.forest";
    public const string StepGrass = "step.grass";
    public const string StepDirt = "step.dirt";
    public const string StepMud = "step.mud";
    public const string StepStone = "step.stone";
    public const string StepWood = "step.wood";
    public const string StepRiverbed = "step.riverbed";
    public const string StepShallowWater = "step.shallow_water";
    public const string StepAsh = "step.ash";
    public const string Splash = "water.splash";
    public const string Dodge = "movement.dodge";
    public const string Crouch = "movement.crouch";

    public const string MeleeSwing = "combat.melee.swing";
    public const string MeleeSlash = "combat.melee.slash";
    public const string HitImpact = "combat.hit.impact";
    public const string HitChop = "combat.hit.chop";
    public const string PlayerDeath = "combat.death.player";
    public const string EnemyDeath = "combat.death.enemy";

    /// <summary>The Eco-Faminto's mimicked voice, thrown from its lure point (V70).</summary>
    public const string EchoVoiceLure = "enemy.echo.voice_lure";

    public const string RitualMolt = "ritual.molt";

    public const string StoneAbilityCrack = "ability.stone.crack";
    public const string StoneAbilityImpact = "ability.stone.impact";
    public const string StoneAbilityShards = "ability.stone.shards";
    public const string SeasonsAbilityCast = "ability.seasons.cast";
    public const string SeasonsAbilityImpact = "ability.seasons.impact";
    public const string SeasonsAbilityZone = "ability.seasons.zone";
    public const string FloraAbilityCast = "ability.flora.cast";
    public const string FloraAbilityImpact = "ability.flora.impact";
    public const string FloraAbilityZone = "ability.flora.zone";
    public const string DeadAbilityCast = "ability.dead.cast";
    public const string DeadAbilityImpact = "ability.dead.impact";
    public const string DeadAbilityZone = "ability.dead.zone";
    public const string AnimalsAbilityCast = "ability.animals.cast";
    public const string AnimalsAbilityImpact = "ability.animals.impact";
    public const string AnimalsAbilityZone = "ability.animals.zone";
    public const string ItemDrink = "item.drink";
    public const string ItemTrade = "item.trade";
    public const string ItemRepair = "item.repair";
    public const string ItemDegrade = "item.degrade";
    public const string ToolCampfire = "tool.campfire";
    public const string ToolSmokeGourd = "tool.smoke_gourd";
    public const string ToolCanopyLantern = "tool.canopy_lantern";
    public const string RootSealOpen = "root_seal.open";
    public const string EnemyAlert = "enemy.alert";
    public const string EnemyAttack = "enemy.attack";
    public const string VoiceFemale = "voice.female";
    public const string VoiceMale = "voice.male";
    public const string VoiceProtagonist = "voice.protagonist";
    public const string VoiceMonster = "voice.monster";

    public const string UiClick = "ui.click";
    public const string UiSelect = "ui.select";
    public const string UiConfirm = "ui.confirm";
    public const string UiBack = "ui.back";
    public const string UiError = "ui.error";
    public const string UiToggle = "ui.toggle";
    public const string UiAlert = "ui.alert";

    // Non-directional beds (§8.24.2): they sound the same wherever the player stands, and these are the
    // only ids an atmosphere preset may use as bed_day_cue / bed_night_cue (§8.20.11).
    public const string AmbForestDay = "amb.forest";
    public const string AmbWind = "amb.wind";
    public const string AmbCrickets = "amb.crickets";

    // Positional ambience: placed in the world and mixed by distance, direction and occlusion.
    // An id never serves both roles — a bed is heard everywhere, an emitter has a place.
    public const string AmbBirdsRoost = "amb.birds.roost";
    public const string AmbWaterBank = "amb.water.bank";
    public const string AmbCricketPatch = "amb.crickets.patch";
    public const string AmbCampfire = "amb.campfire";
    public const string AmbWaterfall = "amb.waterfall";
    public const string AmbStream = "amb.stream";
    public const string AmbFrogChorus = "amb.frogs";
    public const string AmbRootSeal = "amb.root.seal";
    public const string AmbDuskSilence = "amb.dusk.silence";
    public const string AmbJungleStorm = "amb.jungle.storm";
    public const string AmbCraterDrone = "amb.crater.drone";
}

/// <summary>
/// Data-driven catalog of audio cues mapped to Content/Audio/{Ambience,Sfx/{Movement,Combat,Ui}} (D17).
/// </summary>
public static class SoundCatalog
{
    public static IReadOnlyList<CueDefinition> Sfx { get; } =
    [
        // Movement
        // Ten surfaces, six recorded prefixes: the mixes below pull them apart until the surface-specific
        // recordings listed in the Etapa 3 asset request land (then only the prefixes change).
        new(Cues.StepForest, "step_grass", Volume: 0.32f, MaxVoices: 2, MaxDistance: 25f),
        new(Cues.StepGrass, "step_grass", Volume: 0.38f, PitchJitter: 0.08f, MaxVoices: 2, MaxDistance: 27f),
        new(Cues.StepDirt, "step_grass", Volume: 0.30f, PitchJitter: 0.04f, MaxVoices: 2, MaxDistance: 24f),
        new(Cues.StepMud, "step_mud", Volume: 0.28f, PitchJitter: 0.07f, MaxVoices: 2, MaxDistance: 22f),
        new(Cues.StepShallowWater, "water_splash", Volume: 0.46f, PitchJitter: 0.07f, MaxVoices: 2, MaxDistance: 28f),
        new(Cues.StepStone, "step_stone", Volume: 0.34f, MaxVoices: 2, MaxDistance: 25f),
        new(Cues.StepRiverbed, "step_stone", Volume: 0.26f, PitchJitter: 0.09f, MaxVoices: 2, MaxDistance: 23f),
        new(Cues.StepWood, "step_wood", Volume: 0.38f, MaxVoices: 2, MaxDistance: 25f),
        new(Cues.StepAsh, "step_grass", Volume: 0.22f, PitchJitter: 0.06f, MaxVoices: 2, MaxDistance: 20f),
        new(Cues.Crouch, "crouch_cloth", Volume: 0.35f, Cooldown: 0.25f),
        new(Cues.Splash, "water_splash", Volume: 0.7f, Cooldown: 0.2f),
        new(Cues.Dodge, "dash_whoosh", Volume: 0.55f),

        // Combat
        new(Cues.MeleeSwing, "melee_swing", Volume: 0.6f),
        new(Cues.MeleeSlash, "melee_slash", Volume: 0.55f),
        new(Cues.HitImpact, "hit_impact", Volume: 0.75f),
        new(Cues.HitChop, "hit_chop", Volume: 0.6f),
        new(Cues.PlayerDeath, "player_death", AudioBus.Sfx, Volume: 0.95f, PitchJitter: 0.02f, VolumeJitter: 0.02f, Cooldown: 0.5f, MaxVoices: 2, Spatial: false),
        new(Cues.EnemyDeath, "enemy_death", AudioBus.Sfx, Volume: 0.80f, PitchJitter: 0.08f, VolumeJitter: 0.06f, Cooldown: 0.05f, MaxVoices: 4, Spatial: true, MaxDistance: 36f),

        // Creatures. The Eco-Faminto's call is a distinct spatial cue, slightly beyond the lure's 18 m.
        new(Cues.EchoVoiceLure, "enemy_echo_voice_lure", AudioBus.Sfx, Volume: 0.6f, PitchJitter: 0.04f, VolumeJitter: 0.05f, Cooldown: 0.5f, MaxVoices: 2, Spatial: true, MinDistance: 3f, MaxDistance: 30f),

        // Rituals (non-spatial so ceremonial audio stays centered and crisp regardless of stance around the campfire)
        new(Cues.RitualMolt, "ritual_molt", AudioBus.Sfx, Volume: 1.0f, PitchJitter: 0.02f, VolumeJitter: 0.03f, Cooldown: 0.5f, MaxVoices: 2, Spatial: false),

        // Elemental ability cues are routed from telegraph, line-strike and zone-spawn domain events.
        new(Cues.StoneAbilityCrack, "elem_stone_crack", Volume: 0.75f, MaxDistance: 36f),
        new(Cues.StoneAbilityImpact, "elem_stone_impact", Volume: 0.82f, PitchJitter: 0.035f, MaxVoices: 3, MaxDistance: 36f),
        new(Cues.StoneAbilityShards, "elem_stone_shards", Volume: 0.72f, MaxDistance: 30f),
        new(Cues.SeasonsAbilityCast, "ability_season_cast", Volume: 0.70f, MaxDistance: 36f),
        new(Cues.SeasonsAbilityImpact, "ability_season_impact", Volume: 0.78f, MaxDistance: 36f),
        new(Cues.SeasonsAbilityZone, "ability_season_zone", Volume: 0.68f, MaxDistance: 32f),
        new(Cues.FloraAbilityCast, "ability_flora_cast", Volume: 0.68f, MaxDistance: 32f),
        new(Cues.FloraAbilityImpact, "ability_flora_impact", Volume: 0.74f, MaxDistance: 32f),
        new(Cues.FloraAbilityZone, "ability_flora_zone", Volume: 0.68f, MaxDistance: 30f),
        new(Cues.DeadAbilityCast, "ability_dead_lights_cast", Volume: 0.65f, MaxDistance: 36f),
        new(Cues.DeadAbilityImpact, "ability_dead_lights_impact", Volume: 0.75f, MaxDistance: 36f),
        new(Cues.DeadAbilityZone, "ability_dead_lights_zone", Volume: 0.72f, MaxDistance: 32f),
        new(Cues.AnimalsAbilityCast, "ability_animals_cast", Volume: 0.72f, MaxDistance: 32f),
        new(Cues.AnimalsAbilityImpact, "ability_animals_impact", Volume: 0.82f, MaxDistance: 32f),
        new(Cues.AnimalsAbilityZone, "ability_animals_zone", Volume: 0.74f, MaxDistance: 30f),
        new(Cues.ItemDrink, "item_extract_drink", AudioBus.Sfx, Volume: 0.70f, Spatial: false),
        new(Cues.ItemTrade, "item_amber_trade", AudioBus.Sfx, Volume: 0.65f, Spatial: false),
        new(Cues.ItemRepair, "item_scroll_repair", AudioBus.Sfx, Volume: 0.72f, Cooldown: 0.18f, MaxVoices: 1, Spatial: false),
        new(Cues.ItemDegrade, "item_equipment_degrade", AudioBus.Sfx, Volume: 0.72f, Spatial: false),
        new(Cues.ToolCampfire, "campfire_save", AudioBus.Sfx, Volume: 0.78f),
        new(Cues.ToolSmokeGourd, "smoke_gourd", AudioBus.Sfx, Volume: 0.72f),
        new(Cues.ToolCanopyLantern, "canopy_lantern", AudioBus.Sfx, Volume: 0.65f),
        new(Cues.RootSealOpen, "root_seal_open", AudioBus.Sfx, Volume: 0.84f, Cooldown: 0.12f, MaxVoices: 2),
        new(Cues.EnemyAlert, "enemy_alert", AudioBus.Sfx, Volume: 0.72f, Cooldown: 0.45f, MaxVoices: 4),
        new(Cues.EnemyAttack, "enemy_attack", AudioBus.Sfx, Volume: 0.78f, Cooldown: 0.25f, MaxVoices: 4),
        // UI (2D, non-spatial)
        new(Cues.UiClick, "ui_click", AudioBus.Ui, Volume: 0.6f, PitchJitter: 0f, Spatial: false),
        new(Cues.UiSelect, "ui_select", AudioBus.Ui, Volume: 0.5f, PitchJitter: 0f, Spatial: false),
        new(Cues.UiConfirm, "ui_confirm", AudioBus.Ui, Volume: 0.6f, PitchJitter: 0f, Spatial: false),
        new(Cues.UiBack, "ui_back", AudioBus.Ui, Volume: 0.55f, PitchJitter: 0f, Spatial: false),
        new(Cues.UiError, "ui_error", AudioBus.Ui, Volume: 0.5f, PitchJitter: 0f, Cooldown: 0.25f, Spatial: false),
        new(Cues.UiToggle, "ui_toggle", AudioBus.Ui, Volume: 0.5f, PitchJitter: 0f, Spatial: false),
        new(Cues.UiAlert, "ui_alert", AudioBus.Ui, Volume: 0.35f, PitchJitter: 0.03f, Cooldown: 1.2f, Spatial: false),
    ];

    public static IReadOnlyList<CueDefinition> Voices { get; } =
    [
        new(Cues.VoiceFemale, "voice_female", AudioBus.Sfx, Volume: 0.60f, Spatial: false),
        new(Cues.VoiceMale, "voice_male", AudioBus.Sfx, Volume: 0.60f, Spatial: false),
        new(Cues.VoiceProtagonist, "voice_protagonist", AudioBus.Sfx, Volume: 0.56f, Spatial: false),
        new(Cues.VoiceMonster, "voice_monster", AudioBus.Sfx, Volume: 0.62f, PitchJitter: 0.04f, MaxVoices: 3, Spatial: true, MinDistance: 3f, MaxDistance: 26f),
    ];

    public static IReadOnlyList<CueDefinition> Ambience { get; } =
    [
        // Beds: stereo, non-spatial, driven only by the time of day (LoopMixer).
        // amb.forest temporarily shares amb_wind until a pure daytime forest recording replaces the old
        // amb_forest_day.wav (which had music baked into the track, conflicting with V89).
        new(Cues.AmbForestDay, "amb_wind", AudioBus.Ambience, Volume: 0.55f, Spatial: false),
        new(Cues.AmbWind, "amb_wind", AudioBus.Ambience, Volume: 0.55f, Spatial: false),
        new(Cues.AmbCrickets, "amb_night_crickets", AudioBus.Ambience, Volume: 0.7f, Spatial: false),

        // Positional emitters (AmbientSoundField). Spatial cues are loaded as mono — panning needs a
        // single channel — with a wide MinDistance: a grove or a river bank is a volume, not a point.
        new(Cues.AmbBirdsRoost, "amb_birds", AudioBus.Ambience, Volume: 0.9f, Spatial: true,
            MinDistance: 10f, MaxDistance: 54f, AirAbsorptionDbPerMeter: 0.03f, OcclusionStrength: 0.45f),
        new(Cues.AmbWaterBank, "amb_lake_shore", AudioBus.Ambience, Volume: 0.95f, Spatial: true,
            MinDistance: 5f, MaxDistance: 30f, OcclusionStrength: 0.5f),
        new(Cues.AmbCricketPatch, "amb_night_crickets", AudioBus.Ambience, Volume: 0.8f, Spatial: true,
            MinDistance: 7f, MaxDistance: 32f, OcclusionStrength: 0.35f),

        // Positional ambience and the transitional dusk bed from the audio asset catalog.
        new(Cues.AmbCampfire, "amb_campfire", AudioBus.Ambience, Volume: 0.8f, Spatial: true,
            MinDistance: 2f, MaxDistance: 18f, Rolloff: DistanceRolloff.InverseSquare, OcclusionStrength: 0.6f),
        new(Cues.AmbDuskSilence, "amb_dusk_silence", AudioBus.Ambience, Volume: 0.62f, Spatial: false),
        new(Cues.AmbJungleStorm, "amb_jungle_storm", AudioBus.Ambience, Volume: 0.55f, Spatial: false),
        new(Cues.AmbCraterDrone, "amb_crater_mist", AudioBus.Ambience, Volume: 0.6f, Spatial: false),
        new(Cues.AmbWaterfall, "amb_waterfall", AudioBus.Ambience, Volume: 1f, Spatial: true,
            MinDistance: 8f, MaxDistance: 60f, AirAbsorptionDbPerMeter: 0.015f, OcclusionStrength: 0.5f),
        new(Cues.AmbStream, "amb_stream", AudioBus.Ambience, Volume: 0.85f, Spatial: true,
            MinDistance: 4f, MaxDistance: 26f, OcclusionStrength: 0.4f),
        new(Cues.AmbFrogChorus, "amb_frog_chorus", AudioBus.Ambience, Volume: 0.8f, Spatial: true,
            MinDistance: 6f, MaxDistance: 30f, OcclusionStrength: 0.35f),
        // A deep hum travels: little air absorption, and stone muffles it less than it muffles birdsong.
        new(Cues.AmbRootSeal, "amb_root_seal_hum", AudioBus.Ambience, Volume: 0.75f, Spatial: true,
            MinDistance: 3f, MaxDistance: 22f, AirAbsorptionDbPerMeter: 0.01f, OcclusionStrength: 0.4f),
    ];
}
