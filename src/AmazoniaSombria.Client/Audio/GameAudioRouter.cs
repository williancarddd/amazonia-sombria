using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// Mediator mapping domain events from EventBus to AudioService cues (§4.4). Weapon sounds come from each weapon's
/// effect_json (<see cref="WeaponSoundBook"/>, V42), so a new weapon needs no change here.
/// </summary>
public sealed class GameAudioRouter : IDisposable
{
    // Bare-handed swing (no weapon item, so no effect_json to read): the generic whoosh.
    private const float UnarmedSwingVolume = 0.48f;
    private const float UnarmedSwingPitch = 0.20f;

    private readonly AudioService _audio;
    private readonly WeaponSoundBook _weaponSounds;
    private readonly GameDataSet? _data;
    private readonly ILog? _log;
    private readonly HashSet<string> _warnedProfiles = new(StringComparer.Ordinal);
    private readonly List<IDisposable> _subscriptions = new();

    public GameAudioRouter(EventBus bus, AudioService audio, WeaponSoundBook weaponSounds, ILog? log, GameDataSet? data = null)
    {
        _audio = audio;
        _weaponSounds = weaponSounds ?? throw new ArgumentNullException(nameof(weaponSounds));
        _data = data;
        _log = log;

        On<ActorFootstep>(bus, e => _audio.Play(StepCue(e.Surface), e.Position,
            volume: e.Sprinting ? 1.15f : 0.9f,
            pitch: e.Sprinting ? 0.05f : 0f));

        On<ActorDodged>(bus, e => _audio.Play(Cues.Dodge, e.Position));
        On<ActorJumped>(bus, e => _audio.Play(Cues.Dodge, e.Position, volume: 0.55f, pitch: 0.16f));
        On<ActorLanded>(bus, e =>
        {
            if (e.Surface is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
            {
                _audio.Play(Cues.Splash, e.Position, volume: 0.92f, pitch: -0.06f);
            }
            else
            {
                _audio.Play(StepCue(e.Surface), e.Position, volume: 1.25f, pitch: -0.18f);
                _audio.Play(Cues.HitImpact, e.Position, volume: 0.25f, pitch: -0.35f);
            }
        });
        On<ActorEnteredWater>(bus, e => _audio.Play(Cues.Splash, e.Position,
            volume: MathHelper.Clamp(0.5f + e.SpeedMetersPerSecond / 18f, 0.5f, 1f)));

        On<ActorHurt>(bus, e =>
        {
            _audio.Play(Cues.HitImpact, e.Position, volume: e.IsCritical ? 1f : 0.8f, pitch: e.IsCritical ? 0.08f : -0.05f);
            _audio.Play(Cues.MeleeSlash, e.Position, volume: 0.5f);
        });

        On<BasicAttackResolved>(bus, e =>
        {
            if (_weaponSounds.TryGet(e.VfxProfile, out var sounds))
                PlayLayers(sounds.Swing, e.Origin, e.Direction, e.VariationSeed);
            else if (e.WeaponItemId is null)
                _audio.Play(Cues.Dodge, e.Origin, volume: UnarmedSwingVolume, pitch: UnarmedSwingPitch);
            else
                WarnMissingSounds(e.VfxProfile, e.WeaponItemId);
        });

        On<PlayerProjectileLaunched>(bus, e =>
        {
            if (_weaponSounds.TryGet(e.VfxProfile, out var sounds))
                PlayLayers(sounds.Launch, e.Origin, e.Direction, variationSeed: 0);
            else
                WarnMissingSounds(e.VfxProfile, e.WeaponItemId);
        });

        On<PlayerProjectileImpacted>(bus, e =>
        {
            if (!_weaponSounds.TryGet(e.VfxProfile, out var sounds))
            {
                WarnMissingSounds(e.VfxProfile, e.WeaponItemId);
                return;
            }
            var layers = e.HitTarget ? sounds.HitTarget : e.HitObstacle ? sounds.HitObstacle : sounds.Expire;
            PlayLayers(layers, e.Position, e.Direction, variationSeed: 0);
        });

        On<ActorKilled>(bus, e =>
        {
            if (e.Faction == Faction.Player)
                _audio.Play(Cues.PlayerDeath, volume: 1.0f);
            else if (e.Faction == Faction.Hostile)
                _audio.Play(Cues.EnemyDeath, e.Position, volume: 0.90f);
            else
                _audio.Play(Cues.HitChop, e.Position, volume: 0.85f, pitch: -0.12f);
        });

        On<VoiceLureStarted>(bus, e => _audio.Play(Cues.EchoVoiceLure, e.Position + Vector3.Up * VoiceLureVfx.VoiceHeightMeters));

        On<ToolGranted>(bus, e =>
        {
            if (string.Equals(e.ToolItemId, "copaiba_lantern", StringComparison.Ordinal))
                _audio.Play(Cues.ToolCanopyLantern);
        });

        On<ItemConsumed>(bus, _ => _audio.Play(Cues.ItemDrink));
        On<ItemRepaired>(bus, _ => _audio.Play(Cues.ItemRepair));
        On<EquipmentDegraded>(bus, e =>
        {
            if (e.AffectedItemCount > 0)
                _audio.Play(Cues.ItemDegrade);
        });
        On<ShopTransactionCompleted>(bus, _ => _audio.Play(Cues.ItemTrade));
        On<ToolUsed>(bus, e =>
        {
            if (e.HidesUser)
                _audio.Play(Cues.ToolSmokeGourd, e.Position);
        });
        On<RootSealOpened>(bus, e => _audio.Play(Cues.RootSealOpen, e.Position));
        On<CampfireSaved>(bus, e => _audio.Play(Cues.ToolCampfire, e.Position));
        On<DialogueLinePresented>(bus, e =>
        {
            if (!string.IsNullOrWhiteSpace(e.VoiceCueId))
                _audio.Play(e.VoiceCueId);
        });
        On<EnemyStateEntered>(bus, e =>
        {
            if (string.Equals(e.StateId, "Alert", StringComparison.Ordinal))
                _audio.Play(Cues.EnemyAlert, e.Position);
            else if (string.Equals(e.StateId, "Attack", StringComparison.Ordinal))
                _audio.Play(Cues.EnemyAttack, e.Position);
        });
        On<AbilityTelegraphStarted>(bus, e =>
        {
            if (string.Equals(e.ElementId, "stone", StringComparison.Ordinal))
                _audio.Play(Cues.StoneAbilityCrack, e.Origin);
            else if (TryAbilityCues(e.ElementId, out var cues))
                _audio.Play(cues.Cast, e.Origin);
        });
        On<AbilityLineStruck>(bus, e =>
        {
            Vector3 position = e.HitPoints.Length > 0 ? e.HitPoints[0] : e.Origin;
            if (string.Equals(e.ElementId, "stone", StringComparison.Ordinal))
                _audio.Play(Cues.StoneAbilityImpact, position);
            else if (TryAbilityCues(e.ElementId, out var cues))
                _audio.Play(cues.Impact, position);
        });
        On<AbilityZoneSpawned>(bus, e =>
        {
            if (string.Equals(e.ElementId, "stone", StringComparison.Ordinal))
                _audio.Play(Cues.StoneAbilityShards, e.Center);
            else if (TryAbilityCues(e.ElementId, out var cues))
                _audio.Play(cues.Zone, e.Center);
        });
        On<DamageApplied>(bus, e =>
        {
            if (e.Amount > 0f && e.SkillId is { } skillId &&
                _data?.Skills.TryGetValue(skillId, out SkillDefinition? skill) == true &&
                string.Equals(skill.ElementId, "stone", StringComparison.Ordinal))
            {
                _audio.Play(Cues.StoneAbilityImpact, e.HitPoint);
            }
        });

        On<RespecPerformed>(bus, e => _audio.Play(Cues.RitualMolt, e.CampfirePosition, volume: 1f));
        On<AshRitePerformed>(bus, _ => _audio.Play(Cues.RitualMolt, volume: 0.85f, pitch: 0.08f));

        On<UiFeedback>(bus, e => _audio.Play(e.Sound switch
        {
            UiSound.Select => Cues.UiSelect,
            UiSound.Confirm => Cues.UiConfirm,
            UiSound.Back => Cues.UiBack,
            UiSound.Error => Cues.UiError,
            UiSound.Toggle => Cues.UiToggle,
            UiSound.Alert => Cues.UiAlert,
            _ => Cues.UiClick,
        }));
    }

    private static string StepCue(SurfaceMaterial surface) => surface switch
    {
        SurfaceMaterial.Stone => Cues.StepStone,
        SurfaceMaterial.Wood => Cues.StepWood,
        SurfaceMaterial.Dirt => Cues.StepDirt,
        SurfaceMaterial.Mud => Cues.StepMud,
        SurfaceMaterial.Grass => Cues.StepGrass,
        SurfaceMaterial.Riverbed => Cues.StepRiverbed,
        SurfaceMaterial.ShallowWater => Cues.StepShallowWater,
        SurfaceMaterial.Ash => Cues.StepAsh,
        SurfaceMaterial.Water => Cues.Splash,
        _ => Cues.StepForest,
    };

    private static bool TryAbilityCues(string elementId, out (string Cast, string Impact, string Zone) cues)
    {
        cues = elementId switch
        {
            "seasons" => (Cues.SeasonsAbilityCast, Cues.SeasonsAbilityImpact, Cues.SeasonsAbilityZone),
            "flora" => (Cues.FloraAbilityCast, Cues.FloraAbilityImpact, Cues.FloraAbilityZone),
            "dead" => (Cues.DeadAbilityCast, Cues.DeadAbilityImpact, Cues.DeadAbilityZone),
            "animals" => (Cues.AnimalsAbilityCast, Cues.AnimalsAbilityImpact, Cues.AnimalsAbilityZone),
            _ => default,
        };
        return cues.Cast is not null;
    }

    private void PlayLayers(IReadOnlyList<WeaponSoundLayer> layers, Vector3 origin, Vector3 direction, int variationSeed)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            if (Math.Abs(variationSeed) % 4 < layer.MinVariation)
                continue;
            _audio.Play(layer.Cue, origin + direction * layer.ForwardMeters, volume: layer.Volume, pitch: layer.Pitch);
        }
    }

    /// <summary>A weapon whose effect_json has no "sfx" block stays silent and says so once, instead of borrowing a sound.</summary>
    private void WarnMissingSounds(string? vfxProfile, string? weaponItemId)
    {
        string profile = vfxProfile ?? "(none)";
        if (_warnedProfiles.Add(profile))
            _log?.Warn("Audio", $"No weapon sounds for vfx profile '{profile}' (weapon '{weaponItemId ?? "none"}'); add an \"sfx\" block to its effect_json.");
    }

    private void On<T>(EventBus bus, Action<T> handler) where T : struct =>
        _subscriptions.Add(bus.Subscribe(handler));

    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
    }
}
