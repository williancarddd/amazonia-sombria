using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation;

/// <summary>Per-frame motion snapshot an <see cref="ActorView"/> reads from the simulation (it never writes back).</summary>
public readonly record struct ActorMotionState(
    float YawRadians,
    float HorizontalSpeed,
    float RunReferenceSpeed,
    bool IsDodging,
    float DodgeDurationSeconds,
    bool IsAlive,
    bool IsJumping = false,
    float JumpDurationSeconds = 0f);

/// <summary>Base (locomotion/hurt/death) and action (attack/cast) spritesheet pair for one paper-doll layer (ADR 0001 §5.1).</summary>
public readonly record struct SpriteSheetPair(SpriteSheet? Base, SpriteSheet? Action);

/// <summary>
/// One visible layer emitted by <see cref="ActorView"/> in fixed draw order: body → outfit → talisman → weapon.
/// <see cref="GroundOffsetPixels"/> is the sheet's feet-to-cell-bottom distance, for 2D draws anchored on the feet.
/// </summary>
public readonly record struct ActorRenderLayer(
    Texture2D Texture,
    Rectangle SourceRectangle,
    float WidthMeters,
    float HeightMeters,
    string Layer,
    int GroundOffsetPixels = 0);

/// <summary>
/// HD-2D layered paper-doll presentation of one actor (§8.22, D31, ADR 0001): the body animator is the single
/// animation clock deciding clip and frame index; equipped outfit, talisman and weapon layers sample the exact
/// same clip and frame from their own sheets and are omitted when a sheet lacks that clip. Purely visual: the
/// simulation decides when hits happen (I-18) and this view only follows its events.
/// </summary>
public sealed class ActorView : IDisposable
{
    private const float RunSpeedThreshold = 0.35f;
    private const float MinRunRate = 0.6f;
    private const float MaxRunRate = 1.8f;
    private const float RitualPlaybackRate = 0.45f;
    private const float CombatActionPlaybackRate = 0.70f;
    private const string UnarmedAttackClip = "attack_thrust";

    // Ranged attack styles with their own aiming pose on the body sheets (ADR 0001 §3, D40).
    private static readonly HashSet<string> RangedPoseStyles = new(StringComparer.OrdinalIgnoreCase) { "blowgun", "point" };

    private enum PlayingAction
    {
        None,
        Attack,
        Cast,
        Ritual,
        Hurt,
    }

    private ActorId _actorId;
    private SpriteAnimator _baseAnimator;
    private SpriteAnimator? _actionAnimator;
    private readonly DirectionResolver _direction = new();
    private readonly List<IDisposable> _subscriptions = [];
    private readonly List<ActorRenderLayer> _visibleLayers = new(4);
    private SpriteSheetPair _outfit;
    private SpriteSheetPair _talisman;
    private SpriteSheetPair _weapon;
    private SpriteAnimator? _actionPlayer; // body animator playing the current attack/cast
    private SpriteAnimator _active;
    private PlayingAction _action;
    private string _currentAttackBaseName = UnarmedAttackClip;
    private float _facingYaw;

    public Texture2D Texture => _active.Sheet.Texture;
    public Rectangle SourceRectangle => _active.GetCurrentSourceRectangle();
    public bool FlipX { get; private set; }
    public float WidthMeters => _active.Sheet.CellWorldWidth;
    public float HeightMeters => _active.Sheet.CellWorldHeight;
    public string? CurrentClipName => _active.CurrentClipName;
    public int CurrentFrame => _active.CurrentFrame;
    public bool IsPlayingAction => _action != PlayingAction.None;
    public IReadOnlyList<ActorRenderLayer> VisibleLayers => _visibleLayers;

    public ActorView(ActorId actorId, SpriteSheet baseSheet, EventBus events, SpriteSheet? actionSheet = null)
    {
        ArgumentNullException.ThrowIfNull(baseSheet);
        _actorId = actorId;
        _baseAnimator = new SpriteAnimator(baseSheet);
        _actionAnimator = actionSheet is null ? null : new SpriteAnimator(actionSheet);
        _active = _baseAnimator;

        _subscriptions.Add(events.Subscribe<BasicAttackStarted>(e =>
        {
            // I-18: the windup is known up front, so the cadence is scaled to land the impact frame on the hit.
            if (e.Attacker == _actorId)
                StartAction(PlayingAction.Attack, e.Direction, syncImpactAtSeconds: e.WindupSeconds, combatRange: e.CombatRange);
        }));
        _subscriptions.Add(events.Subscribe<BasicAttackAimChanged>(e =>
        {
            if (e.Attacker == _actorId)
                UpdateAttackDirection(e.Direction);
        }));
        _subscriptions.Add(events.Subscribe<AbilityCast>(e =>
        {
            // I-18: ability windups live in effect_json, so the pose holds before impact until the Active phase event.
            if (e.Caster == _actorId)
                StartAction(PlayingAction.Cast, e.Direction, syncImpactAtSeconds: null);
        }));
        _subscriptions.Add(events.Subscribe<AbilityPhaseChanged>(e =>
        {
            if (e.Caster != _actorId)
                return;

            // An interrupted cast never reaches its impact: drop the pose instead of playing the hit.
            if (string.Equals(e.Phase, nameof(AbilityPhase.Interrupted), StringComparison.Ordinal))
            {
                if (_action == PlayingAction.Cast)
                {
                    _action = PlayingAction.None;
                    RefreshVisibleLayers();
                }
            }
            // I-18: the cast pose waits before its "impact" frame until the ability leaves Windup.
            else if (!string.Equals(e.Phase, nameof(AbilityPhase.Windup), StringComparison.Ordinal))
            {
                _actionPlayer?.ReleaseImpact();
                RefreshVisibleLayers();
            }
        }));
        _subscriptions.Add(events.Subscribe<DamageApplied>(e =>
        {
            if (e.Target == _actorId && CombatFeel.HurtsTarget(e))
                StartHurt();
        }));
        _subscriptions.Add(events.Subscribe<RespecPerformed>(e =>
        {
            if (e.ActorId == _actorId)
                StartRitual(e.CampfirePosition - e.PlayerPosition);
        }));
    }

    /// <summary>Keeps the view bound if the underlying actor slot is re-registered (e.g., on class selection).</summary>
    public void SetActorId(ActorId actorId) => _actorId = actorId;

    /// <summary>Sets the body base and action sheets (e.g., neutral or current path paint variant).</summary>
    public void SetBody(SpriteSheet baseSheet, SpriteSheet? actionSheet)
    {
        ArgumentNullException.ThrowIfNull(baseSheet);
        bool baseUnchanged = ReferenceEquals(_baseAnimator.Sheet, baseSheet);
        bool actionUnchanged = ReferenceEquals(_actionAnimator?.Sheet, actionSheet);
        if (baseUnchanged && actionUnchanged)
            return;

        string? previousClip = _active.CurrentClipName;
        bool wasAction = ReferenceEquals(_active, _actionAnimator);

        if (!baseUnchanged)
            _baseAnimator = new SpriteAnimator(baseSheet);

        if (!actionUnchanged)
        {
            _actionAnimator = actionSheet is null ? null : new SpriteAnimator(actionSheet);
            if (_action is PlayingAction.Attack or PlayingAction.Cast or PlayingAction.Ritual)
            {
                _action = PlayingAction.None;
                _actionPlayer = null;
            }
        }

        if (_action is PlayingAction.Attack or PlayingAction.Cast or PlayingAction.Ritual && _actionAnimator is not null)
        {
            _active = _actionAnimator;
        }
        else
        {
            _active = _baseAnimator;
            if (!wasAction && previousClip is not null && _baseAnimator.Sheet.HasClip(previousClip))
                _baseAnimator.Play(previousClip);
        }

        RefreshVisibleLayers();
    }

    /// <summary>Sets equipped item layers drawn over the body in fixed order: outfit → talisman → weapon.</summary>
    public void SetLayers(SpriteSheetPair outfit, SpriteSheetPair talisman, SpriteSheetPair weapon)
    {
        if (ReferenceEquals(_outfit.Base, outfit.Base) && ReferenceEquals(_outfit.Action, outfit.Action)
            && ReferenceEquals(_talisman.Base, talisman.Base) && ReferenceEquals(_talisman.Action, talisman.Action)
            && ReferenceEquals(_weapon.Base, weapon.Base) && ReferenceEquals(_weapon.Action, weapon.Action))
            return;

        _outfit = outfit;
        _talisman = talisman;
        _weapon = weapon;
        RefreshVisibleLayers();
    }

    /// <summary>
    /// Turns the standing facing without movement (the Bornal/Totem turntable preview); the next <see cref="Update"/>
    /// resolves the matching direction row. Movement still overrides it, as in the world.
    /// </summary>
    public void FaceYaw(float yawRadians) => _facingYaw = yawRadians;

    /// <summary>
    /// Triggers a weapon attack or elemental cast clip on a standalone UI preview view (Totem showcase),
    /// playing straight through to completion without waiting for combat phase events.
    /// </summary>
    public void PlayPreviewAction(bool isCast, string? combatRange = null) =>
        StartAction(
            isCast ? PlayingAction.Cast : PlayingAction.Attack,
            Vector3.Zero,
            syncImpactAtSeconds: null,
            combatRange: combatRange,
            holdUntilImpact: false);

    /// <summary>Clears any in-flight preview action so the view immediately returns to idle/run.</summary>
    public void ClearPreviewAction()
    {
        if (_action == PlayingAction.None)
            return;
        _action = PlayingAction.None;
        _actionPlayer = null;
        _active = _baseAnimator;
        RefreshVisibleLayers();
    }

    /// <summary>Advances on simulated time, so hit-stop freezes the pose (§8.22).</summary>
    public void Update(float simulatedDeltaSeconds, in ActorMotionState state)
    {
        bool moving = state.IsDodging || state.IsJumping || state.HorizontalSpeed > RunSpeedThreshold;
        // Keep facing the combat aim direction during attack/cast clips (e.g. ranged kiting a marked target).
        if (moving && _action is not (PlayingAction.Attack or PlayingAction.Cast))
            _facingYaw = state.YawRadians;

        if (!state.IsAlive || state.IsDodging || state.IsJumping)
            _action = PlayingAction.None; // death, dodge and leap override any pose
        else if (moving && _action == PlayingAction.Ritual)
            _action = PlayingAction.None; // walking away ends the ceremonial pose cleanly
        else if (moving && _action == PlayingAction.Cast && _actionPlayer is { HasReachedImpact: true })
            _action = PlayingAction.None; // the cast lock is over (V104): run again instead of sliding in the pose
        else if (_action != PlayingAction.None && _active.IsFinished)
            _action = PlayingAction.None;
        else if (_action is PlayingAction.Attack or PlayingAction.Cast or PlayingAction.Ritual && _actionPlayer is null)
            _action = PlayingAction.None;

        (string baseName, SpriteAnimator animator) = (state, _action) switch
        {
            ({ IsAlive: false }, _) => ("death", _baseAnimator),
            ({ IsJumping: true }, _) => (HasJumpClip(_baseAnimator.Sheet) ? "jump" : "dodge", _baseAnimator),
            ({ IsDodging: true }, _) => ("dodge", _baseAnimator),
            (_, PlayingAction.Attack) => (_currentAttackBaseName, _actionPlayer!),
            (_, PlayingAction.Cast) => ("cast", _actionPlayer!),
            (_, PlayingAction.Ritual) => ("cast", _actionPlayer!),
            (_, PlayingAction.Hurt) => ("hurt", _baseAnimator),
            _ => (moving ? "run" : "idle", _baseAnimator),
        };

        var (row, flip) = _direction.Resolve(_facingYaw, animator.Sheet.Directions);
        string clip = ClipName(baseName, row, animator.Sheet.Directions);
        bool samePose = ReferenceEquals(animator, _active) && IsSameBase(animator.CurrentClipName, baseName);

        if (animator.Play(clip, preserveTime: samePose))
        {
            animator.PlaybackRate = baseName switch
            {
                "run" when state.RunReferenceSpeed > 0f =>
                    Math.Clamp(state.HorizontalSpeed / state.RunReferenceSpeed, MinRunRate, MaxRunRate),
                _ when state.IsJumping && state.JumpDurationSeconds > 0f =>
                    ClipSeconds(animator.Sheet, clip) / state.JumpDurationSeconds,
                "dodge" when state.DodgeDurationSeconds > 0f => ClipSeconds(animator.Sheet, clip) / state.DodgeDurationSeconds,
                "cast" when _action == PlayingAction.Ritual => RitualPlaybackRate,
                _ when (_action is PlayingAction.Attack or PlayingAction.Cast) &&
                       (baseName == "cast" || baseName.StartsWith("attack_", StringComparison.Ordinal)) =>
                    // I-18: the synced wind-up keeps its pace so the impact frame lands on the hit (V87 slows the rest).
                    animator.IsSyncingImpact ? 1f : CombatActionPlaybackRate,
                _ => 1f,
            };
            _active = animator;
            FlipX = flip;
        }

        _active.Update(simulatedDeltaSeconds);
        RefreshVisibleLayers();
    }

    private static bool HasJumpClip(SpriteSheet sheet) =>
        sheet.HasClip("jump_s") || sheet.HasClip("jump");

    public void Dispose()
    {
        foreach (var sub in _subscriptions)
            sub.Dispose();
        _subscriptions.Clear();
    }

    private string ResolveAttackBaseName(string? combatRange)
    {
        string? style = _weapon.Action?.AttackStyle ?? _weapon.Base?.AttackStyle;
        if (string.Equals(combatRange, "ranged", StringComparison.OrdinalIgnoreCase))
        {
            // Ranged weapons with their own aiming pose (blowgun, point: storm_staff, D40) play attack_<style>;
            // any other ranged weapon, or one whose pose the sheets lack, reuses the cast clip (D35, frame 3 = release).
            if (style is not null && RangedPoseStyles.Contains(style) && HasActionClip($"attack_{style}"))
                return $"attack_{style}";
            if (HasActionClip("cast"))
                return "cast";
        }

        return string.IsNullOrWhiteSpace(style) ? UnarmedAttackClip : $"attack_{style}";
    }

    private bool HasActionClip(string baseName) =>
        (_actionAnimator is not null && HasAnimation(_actionAnimator, baseName)) || HasAnimation(_baseAnimator, baseName);

    private void StartAction(
        PlayingAction action,
        Vector3 direction,
        float? syncImpactAtSeconds,
        string? combatRange = null,
        bool? holdUntilImpact = null)
    {
        string baseName = action == PlayingAction.Attack ? ResolveAttackBaseName(combatRange) : "cast";

        // Action poses live in the body's action sheet; fall back to the base sheet only if it defines the clip.
        var player = _actionAnimator is not null && HasAnimation(_actionAnimator, baseName) ? _actionAnimator
            : HasAnimation(_baseAnimator, baseName) ? _baseAnimator
            : null;
        if (player is null)
            return; // no art for this action: the swing still happens in the simulation, the pose stays in locomotion

        if (direction.X * direction.X + direction.Z * direction.Z > 1e-4f)
            _facingYaw = MathF.Atan2(direction.X, direction.Z);

        var (row, flip) = _direction.Resolve(_facingYaw, player.Sheet.Directions);
        string clip = ClipName(baseName, row, player.Sheet.Directions);
        bool hold = holdUntilImpact ?? (syncImpactAtSeconds is null);
        if (!player.Play(clip, syncImpactAtSeconds, restart: true, holdUntilImpact: hold))
            return;

        if (action == PlayingAction.Attack)
            _currentAttackBaseName = baseName;

        player.PlaybackRate = 1f;
        _actionPlayer = player;
        _action = action;
        _active = player;
        FlipX = flip;
        RefreshVisibleLayers();
    }

    private void UpdateAttackDirection(Vector3 direction)
    {
        if (_action != PlayingAction.Attack || _actionPlayer is null ||
            direction.X * direction.X + direction.Z * direction.Z <= 1e-4f)
            return;

        _facingYaw = MathF.Atan2(direction.X, direction.Z);
        var (row, flip) = _direction.Resolve(_facingYaw, _actionPlayer.Sheet.Directions);
        string clip = ClipName(_currentAttackBaseName, row, _actionPlayer.Sheet.Directions);
        if (!_actionPlayer.Play(clip, preserveTime: true))
            return;

        _active = _actionPlayer;
        FlipX = flip;
        RefreshVisibleLayers();
    }

    private bool HasAnimation(SpriteAnimator animator, string baseName) =>
        animator.Sheet.HasClip(ClipName(baseName, 0, animator.Sheet.Directions));

    private void StartRitual(Vector3 toCampfire)
    {
        var player = _actionAnimator is not null && HasAnimation(_actionAnimator, "cast") ? _actionAnimator
            : HasAnimation(_baseAnimator, "cast") ? _baseAnimator
            : null;
        if (player is null)
            return;

        if (toCampfire.X * toCampfire.X + toCampfire.Z * toCampfire.Z > 1e-4f)
            _facingYaw = MathF.Atan2(toCampfire.X, toCampfire.Z);

        var (row, flip) = _direction.Resolve(_facingYaw, player.Sheet.Directions);
        string clip = ClipName("cast", row, player.Sheet.Directions);
        if (!player.Play(clip, syncImpactAtSeconds: null, restart: true, holdUntilImpact: false))
            return;

        player.PlaybackRate = RitualPlaybackRate;
        _actionPlayer = player;
        _action = PlayingAction.Ritual;
        _active = player;
        FlipX = flip;
        RefreshVisibleLayers();
    }

    private void StartHurt()
    {
        // The simulated swing keeps running when hit, so the attack/cast pose is kept; the hit-flash shows the damage.
        if (_action is PlayingAction.Attack or PlayingAction.Cast)
            return;

        var (row, _) = _direction.Resolve(_facingYaw, _baseAnimator.Sheet.Directions);
        if (_baseAnimator.Play(ClipName("hurt", row, _baseAnimator.Sheet.Directions), restart: true))
        {
            _action = PlayingAction.Hurt;
            _active = _baseAnimator;
            RefreshVisibleLayers();
        }
    }

    private void RefreshVisibleLayers()
    {
        _visibleLayers.Clear();
        if (_active.CurrentClipName is not { } clipName)
            return;

        var bodySheet = _active.Sheet;
        int frame = _active.CurrentFrame;
        _visibleLayers.Add(new ActorRenderLayer(
            bodySheet.Texture,
            _active.GetCurrentSourceRectangle(),
            bodySheet.CellWorldWidth,
            bodySheet.CellWorldHeight,
            bodySheet.Layer ?? "body",
            bodySheet.GroundOffsetPixels));

        bool isAction = ReferenceEquals(_active, _actionAnimator);
        TryAppendLayer(_outfit, isAction, clipName, frame, "outfit");
        TryAppendLayer(_talisman, isAction, clipName, frame, "talisman");
        TryAppendLayer(_weapon, isAction, clipName, frame, "weapon");
    }

    private void TryAppendLayer(SpriteSheetPair pair, bool isAction, string clipName, int frame, string fallbackLayer)
    {
        SpriteSheet? sheet = isAction ? pair.Action : pair.Base;
        if (sheet is null || !sheet.HasClip(clipName))
            return;

        var clip = sheet.GetClip(clipName);
        _visibleLayers.Add(new ActorRenderLayer(
            sheet.Texture,
            sheet.GetSourceRectangle(clip, frame),
            sheet.CellWorldWidth,
            sheet.CellWorldHeight,
            sheet.Layer ?? fallbackLayer,
            sheet.GroundOffsetPixels));
    }

    private string ClipName(string baseName, int rowSector, int directions) =>
        _direction.ClipName(baseName, rowSector, directions);

    private static bool IsSameBase(string? clipName, string baseName) =>
        clipName is not null
        && clipName.StartsWith(baseName, StringComparison.OrdinalIgnoreCase)
        && (clipName.Length == baseName.Length || clipName[baseName.Length] == '_');

    private static float ClipSeconds(SpriteSheet sheet, string clip)
    {
        var c = sheet.GetClip(clip);
        return c.Fps > 0f ? c.FrameCount / c.Fps : 0f;
    }
}
