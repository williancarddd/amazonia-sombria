using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Core.AI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation;

/// <summary>
/// HD-2D presentation of an enemy from its spritesheet (docs/prompts/03_enemies.md: idle, patrol, alert, attack,
/// hurt, death; 8 directions). Follows the AI state only — the simulation owns timing (I-18): the attack cadence is
/// driven by the AI windup and releases the "impact" frame when the simulation triggers the attack.
/// After death the body stays <c>enemy_corpse_s</c> (the simulation's <see cref="EnemyAiTuning.CorpseSeconds"/>, which
/// also retires the enemy) and fades out over the end of that time.
/// </summary>
public sealed class EnemyView
{
    private const float ChaseRate = 1.6f;
    private const float CorpseFadeSeconds = 0.8f;

    private SpriteAnimator _animator;
    private readonly DirectionResolver _direction = new();
    // A boss that changes body (V106) owns one animator per sheet and plays short clips between bodies.
    private readonly BossFormSheets? _formSheets;
    private readonly SpriteAnimator?[] _bodyAnimators = new SpriteAnimator?[4];
    private readonly Queue<BossBodyClip> _bodySequence = new();
    private readonly Dictionary<string, string> _formClips = new(StringComparer.Ordinal);
    private string? _stage;
    private string? _form;
    private string? _seenStage;
    private string? _seenForm;
    private bool _bodySeen;
    private bool _bodySequencePlaying;
    private EnemyStateId? _lastState;
    private int _attackSequence;
    private int _impactSequence;
    private float _hurtRemaining;
    private float _recoilRemaining;
    private float _attackLungeRemaining;
    private float _motionElapsed;
    private float _specialWindupElapsed;
    private bool _facingLeft;
    private float _deadSeconds = -1f;
    private float _corpseSeconds = float.PositiveInfinity; // known from the brain's tuning on the first update
    private float _statusElapsed;
    private float _slowRatio;
    private bool _isShocked;
    private bool _isStunned;
    private bool _wasBossSpecialWindup;
    private float _bossSpecialRecoveryRemaining;
    private float _bossSpecialPlaybackRate = 1f;

    public EnemyView(SpriteSheet sheet, BossFormSheets? formSheets = null)
    {
        _formSheets = formSheets;
        _animator = new SpriteAnimator(sheet);
        _bodyAnimators[(int)BossBodySheet.Mass] = _animator;
    }

    /// <summary>The sheet being drawn now (a boss that changes body swaps it with the phase).</summary>
    public SpriteSheet Sheet => _animator.Sheet;
    public Texture2D Texture => Sheet.Texture;
    public Rectangle SourceRectangle => _animator.GetCurrentSourceRectangle();
    public bool FlipX { get; private set; }
    public float WidthMeters => Sheet.CellWorldWidth;
    public float HeightMeters => Sheet.CellWorldHeight;
    public bool HasFrame => _animator.CurrentClipName is not null;

    /// <summary>High-frequency status-driven and procedural motion offset in world meters.</summary>
    public Vector3 VisualOffsetMeters { get; private set; }

    /// <summary>Procedural horizontal squash/stretch multiplier applied around the sprite baseline.</summary>
    public float ScaleX { get; private set; } = 1f;

    /// <summary>Procedural vertical squash/stretch multiplier applied around the sprite baseline.</summary>
    public float ScaleY { get; private set; } = 1f;

    /// <summary>Palette swap of an elite that reuses its archetype's sheet (V107); white for any other enemy.</summary>
    public Color PaletteTint { get; set; } = Color.White;

    /// <summary>A boss body that stays in the world (V102): it does not fade out.</summary>
    public bool KeepsCorpse { get; set; }

    /// <summary>False once the corpse has finished fading out.</summary>
    public bool IsVisible => KeepsCorpse || _deadSeconds < _corpseSeconds;

    /// <summary>1 while alive; fades to 0 over the end of the corpse time (draw translucent below 1).</summary>
    public float Opacity => _deadSeconds < 0f || KeepsCorpse ? 1f : Math.Clamp((_corpseSeconds - _deadSeconds) / CorpseFadeSeconds, 0f, 1f);

    /// <summary>Computes the final billboard tint combining world lighting, hit flash, active statuses, and corpse fade.</summary>
    public Color ComputeTint(Color baseLightTint, bool hitFlashing)
    {
        float opacity = Opacity;
        if (PaletteTint != Color.White)
        {
            baseLightTint = new Color(
                baseLightTint.R * PaletteTint.R / 255,
                baseLightTint.G * PaletteTint.G / 255,
                baseLightTint.B * PaletteTint.B / 255,
                (int)baseLightTint.A);
        }

        if (_deadSeconds >= 0f)
            return baseLightTint * opacity;

        if (hitFlashing)
            return (_isShocked ? new Color(210, 252, 255) : Color.White) * opacity;

        if (_isShocked)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_statusElapsed * MathF.Tau * 26f);
            float strength = 0.38f + 0.30f * pulse;
            return Color.Lerp(baseLightTint, new Color(145, 245, 255), strength) * opacity;
        }

        if (_slowRatio > 0.01f)
            return Color.Lerp(baseLightTint, new Color(86, 178, 192), Math.Clamp(_slowRatio * 0.72f, 0.18f, 0.48f)) * opacity;

        if (_isStunned)
            return Color.Lerp(baseLightTint, new Color(255, 224, 138), 0.28f) * opacity;

        return baseLightTint * opacity;
    }

    /// <summary>A hit landed: play the recoil unless the enemy is mid-attack or dead (the swing keeps running).</summary>
    public void NotifyHurt()
    {
        if (_deadSeconds < 0f)
        {
            _recoilRemaining = 0.18f;
            if (_lastState != EnemyStateId.Attack)
                _hurtRemaining = ClipSeconds("hurt");
        }
    }

    public void Update(
        float simulatedDeltaSeconds,
        EnemyStateId state,
        float yawRadians,
        EnemyBrainContext brain,
        float slowRatio,
        bool shocked,
        bool stunned,
        bool bossSpecialWindup = false,
        float bossSpecialWindupSeconds = 0f,
        string? bossStage = null,
        string? bossForm = null,
        bool bossSpecialBeamCharge = false,
        bool bossLunging = false)
    {
        _corpseSeconds = brain.Tuning.CorpseSeconds;
        _stage = bossStage;
        _form = bossForm;
        bool dead = state == EnemyStateId.Dead;
        if (dead)
        {
            _deadSeconds = MathF.Max(0f, _deadSeconds) + simulatedDeltaSeconds;
            _slowRatio = 0f;
            _isShocked = false;
            _isStunned = false;
            _statusElapsed = 0f;
            _recoilRemaining = 0f;
            _attackLungeRemaining = 0f;
            _specialWindupElapsed = 0f;
            VisualOffsetMeters = Vector3.Zero;
            ScaleX = 1f;
            ScaleY = 1f;
        }
        else
        {
            _motionElapsed += simulatedDeltaSeconds;
            _recoilRemaining = MathF.Max(0f, _recoilRemaining - simulatedDeltaSeconds);
            _attackLungeRemaining = MathF.Max(0f, _attackLungeRemaining - simulatedDeltaSeconds);
            _slowRatio = Math.Clamp(slowRatio, 0f, 1f);
            _isShocked = shocked;
            _isStunned = stunned;

            if (_isShocked || _isStunned || _slowRatio > 0.01f)
                _statusElapsed += simulatedDeltaSeconds;
            else
                _statusElapsed = 0f;

            if (bossSpecialWindup)
                _specialWindupElapsed += simulatedDeltaSeconds;
            else
                _specialWindupElapsed = 0f;

            UpdateProceduralMotion(state, yawRadians, bossSpecialWindup, bossSpecialWindupSeconds, bossLunging);
        }

        if (_formSheets is not null && PlayBodySequence(dead, simulatedDeltaSeconds, state, brain, bossSpecialWindup))
            return;

        bool impact = !dead && brain.AttackImpactSequence != _impactSequence;
        if (impact)
            _attackLungeRemaining = 0.20f;
        bool windup = state == EnemyStateId.Attack;
        bool specialWindup = !dead && bossSpecialWindup;
        bool specialStarted = specialWindup && !_wasBossSpecialWindup;
        string specialClip = bossSpecialBeamCharge && SheetFor("attack_beam_charge").HasClip("attack_beam_charge")
            ? "attack_beam_charge"
            : "attack";
        if (specialStarted)
        {
            SelectBodyAnimator(specialClip);
            float impactSeconds = ClipImpactSeconds(specialClip);
            _bossSpecialPlaybackRate = bossSpecialWindupSeconds > 0f && impactSeconds > 0f
                ? impactSeconds / bossSpecialWindupSeconds
                : 1f;
            _bossSpecialRecoveryRemaining = 0f;
        }
        else if (!specialWindup && _wasBossSpecialWindup)
        {
            float clipTail = MathF.Max(0f, ClipSeconds("attack") - ClipImpactSeconds("attack"));
            _bossSpecialRecoveryRemaining = clipTail / MathF.Max(0.01f, _bossSpecialPlaybackRate);
        }
        else if (!specialWindup)
        {
            _bossSpecialRecoveryRemaining = MathF.Max(0f, _bossSpecialRecoveryRemaining - simulatedDeltaSeconds);
        }
        _wasBossSpecialWindup = specialWindup;
        bool specialRecovery = !dead && !specialWindup && _bossSpecialRecoveryRemaining > 0f;
        bool finishingSwing = state == EnemyStateId.Recover && IsPlaying(BodyClipName("attack")) && !_animator.IsFinished;
        bool attacking = windup || specialWindup || specialRecovery || impact || finishingSwing;
        int displayedAttack = impact ? brain.AttackImpactSequence : brain.AttackSequence;
        string activeAttackBase = specialWindup ? specialClip : "attack";
        bool restart = attacking && (displayedAttack != _attackSequence || !IsPlaying(BodyClipName(activeAttackBase)) || specialStarted);
        _attackSequence = displayedAttack;
        _impactSequence = brain.AttackImpactSequence;

        (string baseName, float rate) = state switch
        {
            EnemyStateId.Dead => ("death", 1f),
            _ when attacking => (activeAttackBase, 1f),
            _ when bossLunging => ("patrol", 2.0f),
            _ when _hurtRemaining > 0f => ("hurt", 1f),
            EnemyStateId.Alert => ("alert", 1f),
            EnemyStateId.Chase => ("patrol", ChaseRate),
            EnemyStateId.Patrol or EnemyStateId.Return => ("patrol", 1f),
            _ => ("idle", 1f),
        };

        SelectBodyAnimator(baseName);
        baseName = BodyClipName(baseName);
        var (row, flip) = _direction.Resolve(yawRadians, Sheet.Directions);
        if (Sheet.Directions == 1)
        {
            float sinYaw = MathF.Sin(yawRadians);
            if (sinYaw < -0.18f)
                _facingLeft = true;
            else if (sinYaw > 0.18f)
                _facingLeft = false;
            flip = _facingLeft;
        }
        string clip = ClipName(baseName, row);
        bool samePose = IsPlaying(baseName);
        bool poseAvailable = _animator.Play(clip, restart: restart, preserveTime: samePose && !restart,
            holdUntilImpact: !specialWindup && (windup || impact));
        if (poseAvailable)
        {
            _animator.PlaybackRate = specialWindup ? _bossSpecialPlaybackRate : rate;
            FlipX = flip;
        }

        float animDt = simulatedDeltaSeconds;
        if (!dead && !attacking)
        {
            if (_slowRatio > 0.01f)
                animDt *= Math.Clamp(1f - _slowRatio * 0.70f, 0.30f, 1f);
            if (_isStunned)
                animDt *= 0.15f;
        }

        if (impact && poseAvailable)
            _animator.ReleaseImpact();
        else if (!windup || !poseAvailable || !_animator.TrySeekWindup(brain.StateElapsedSeconds, brain.AttackWindupSeconds))
            _animator.Update(animDt);

        _hurtRemaining = MathF.Max(0f, _hurtRemaining - simulatedDeltaSeconds);
        _lastState = state;
    }

    /// <summary>The current clip is <paramref name="baseName"/> or one of its directional variants (no allocation).</summary>
    private bool IsPlaying(string baseName) =>
        _animator.CurrentClipName is { } c
        && c.StartsWith(baseName, StringComparison.OrdinalIgnoreCase)
        && (c.Length == baseName.Length || c[baseName.Length] == '_');

    private string ClipName(string baseName, int rowSector) => _direction.ClipName(baseName, rowSector, Sheet.Directions);

    /// <summary>The sheet that plays <paramref name="baseName"/> now, without touching the animator being shown.</summary>
    private SpriteSheet SheetFor(string baseName) =>
        _formSheets is null ? _animator.Sheet : _formSheets.Get(BodySheetFor(baseName));

    private float ClipSeconds(string baseName)
    {
        var sheet = SheetFor(baseName);
        string clip = _direction.ClipName(BodyClipName(baseName), 0, sheet.Directions);
        if (!sheet.HasClip(clip))
            return 0f;
        var c = sheet.GetClip(clip);
        return c.Fps > 0f ? c.FrameCount / c.Fps : 0f;
    }

    private float ClipImpactSeconds(string baseName)
    {
        var sheet = SheetFor(baseName);
        string clip = _direction.ClipName(BodyClipName(baseName), 0, sheet.Directions);
        if (!sheet.HasClip(clip))
            return 0f;
        var c = sheet.GetClip(clip);
        for (int i = 0; i < c.Events.Count; i++)
        {
            if (string.Equals(c.Events[i].Name, "impact", StringComparison.OrdinalIgnoreCase))
                return c.Fps > 0f ? c.Events[i].Frame / c.Fps : 0f;
        }
        return 0f;
    }

    // --- A boss that changes body (V106): the mass, the forms of fear, the shell opening and the light core ---------

    private const string StageForms = "2A";
    private const string StageCore = "2B";

    private SpriteAnimator BodyAnimator(BossBodySheet sheet) =>
        _bodyAnimators[(int)sheet] ??= new SpriteAnimator(_formSheets!.Get(sheet));

    /// <summary>The body sheet that plays <paramref name="baseName"/> in the boss's current stage and form.</summary>
    private BossBodySheet BodySheetFor(string baseName)
    {
        if (string.Equals(_stage, StageCore, StringComparison.Ordinal))
            return BossBodySheet.Core;
        if (string.Equals(_stage, StageForms, StringComparison.Ordinal) && _form is not null
            && !string.Equals(baseName, "death", StringComparison.Ordinal))
            return BossBodySheet.Forms;
        return BossBodySheet.Mass;
    }

    private void SelectBodyAnimator(string baseName)
    {
        if (_formSheets is not null)
            _animator = BodyAnimator(BodySheetFor(baseName));
    }

    /// <summary>The clip name the engine animation maps to on the active body sheet (forms prefix their clips).</summary>
    private string BodyClipName(string baseName)
    {
        if (_formSheets is null || BodySheetFor(baseName) != BossBodySheet.Forms)
            return baseName;
        if (!_formClips.TryGetValue(baseName, out string? clip))
        {
            var formsSheet = _formSheets.Get(BossBodySheet.Forms);
            clip = BossFormSheets.FormClip(_form!, baseName);
            // A form has idle, patrol and attack clips only: its alert and hurt states hold the idle pose.
            if (!formsSheet.HasClip(_direction.ClipName(clip, 0, formsSheet.Directions)))
                clip = BossFormSheets.FormClip(_form!, "idle");
            _formClips[baseName] = clip;
        }
        return clip;
    }

    /// <summary>
    /// Queues the clips between two bodies when the phase changes: a form appears out of the mass, a form breaks back
    /// into the mass before the next one, and the last form breaks before the shell opens. Plays them one after
    /// another and returns true while one is running, so the normal animation waits (the simulation keeps going).
    /// </summary>
    private bool PlayBodySequence(bool dead, float dt, EnemyStateId state, EnemyBrainContext brain, bool bossSpecialWindup)
    {
        if (dead)
        {
            _bodySequence.Clear();
            _bodySequencePlaying = false;
            return false;
        }

        ObserveBodyChange();
        if (!_bodySequencePlaying)
        {
            if (_bodySequence.Count == 0)
                return false;
            var next = _bodySequence.Dequeue();
            _animator = BodyAnimator(next.Sheet);
            _bodySequencePlaying = _animator.Play(next.Clip, restart: true);
            _animator.PlaybackRate = 1f;
            FlipX = false;
            if (!_bodySequencePlaying)
                return PlayBodySequence(dead, dt, state, brain, bossSpecialWindup);
        }

        // The attack the simulation resolved meanwhile must not replay when the normal animation resumes.
        _attackSequence = brain.AttackSequence;
        _impactSequence = brain.AttackImpactSequence;
        _wasBossSpecialWindup = false; // a burst still charging when the sequence ends starts cleanly, with no phantom recovery
        _bossSpecialRecoveryRemaining = 0f;
        _hurtRemaining = 0f;
        _lastState = state;
        _animator.Update(dt);
        if (_animator.IsFinished)
            _bodySequencePlaying = false;
        return true;
    }

    private void ObserveBodyChange()
    {
        if (string.Equals(_stage, _seenStage, StringComparison.Ordinal) && string.Equals(_form, _seenForm, StringComparison.Ordinal))
            return;

        string? previousStage = _seenStage;
        bool first = !_bodySeen;
        _seenStage = _stage;
        _seenForm = _form;
        _bodySeen = true;
        _formClips.Clear();

        if (string.Equals(_stage, StageForms, StringComparison.Ordinal) && _form is not null)
        {
            if (!first && string.Equals(previousStage, StageForms, StringComparison.Ordinal))
                QueueBodyClip(BossBodySheet.Mass, BossFormSheets.FormBreakClip);
            QueueBodyClip(BossBodySheet.Mass, BossFormSheets.MorphClip(_form));
        }
        else if (string.Equals(_stage, StageCore, StringComparison.Ordinal)
                 && string.Equals(previousStage, StageForms, StringComparison.Ordinal))
        {
            QueueBodyClip(BossBodySheet.Mass, BossFormSheets.FormBreakClip);
            QueueBodyClip(BossBodySheet.Transition, BossFormSheets.TransitionClip);
        }
    }

    private void QueueBodyClip(BossBodySheet sheet, string clip)
    {
        var source = _formSheets!.Get(sheet);
        if (source.HasClip(clip) && !source.GetClip(clip).Loop) // a looping clip would never finish
            _bodySequence.Enqueue(new BossBodyClip(sheet, clip));
    }

    private void UpdateProceduralMotion(
        EnemyStateId state,
        float yawRadians,
        bool bossSpecialWindup,
        float bossSpecialWindupSeconds,
        bool bossLunging)
    {
        Vector3 offset = Vector3.Zero;
        float sx = 1f;
        float sy = 1f;

        if (_formSheets is not null)
        {
            bool isCore = string.Equals(_stage, StageCore, StringComparison.Ordinal);
            bool isMother = string.Equals(_form, "faceless_mother", StringComparison.Ordinal);
            bool moving = state is EnemyStateId.Chase or EnemyStateId.Patrol or EnemyStateId.Return || bossLunging;

            if (isCore)
            {
                float hover = MathF.Sin(_motionElapsed * 2.8f);
                offset.Y += 0.22f + hover * 0.16f;
                offset.X += MathF.Sin(_motionElapsed * 1.45f) * 0.11f;
                sx += MathF.Cos(_motionElapsed * 2.8f) * 0.035f;
                sy += hover * 0.035f;
            }
            else if (isMother)
            {
                float glide = MathF.Sin(_motionElapsed * 2.4f);
                offset.Y += 0.12f + glide * 0.10f;
                offset.X += MathF.Sin(_motionElapsed * 1.7f) * 0.07f;
                sy += glide * 0.025f;
                sx -= glide * 0.018f;
            }
            else if (moving)
            {
                float freq = bossLunging ? 14f : state == EnemyStateId.Chase ? 8.2f : 5.4f;
                float stride = MathF.Abs(MathF.Sin(_motionElapsed * freq));
                offset.Y += stride * (bossLunging ? 0.18f : 0.11f);
                sx += (1f - stride) * 0.035f;
                sy += stride * 0.035f - 0.015f;
            }
            else
            {
                float breath = MathF.Sin(_motionElapsed * 2.6f);
                sy += breath * 0.025f;
                sx -= breath * 0.020f;
            }
        }

        if (bossSpecialWindup)
        {
            float charge = bossSpecialWindupSeconds > 0.01f
                ? Math.Clamp(_specialWindupElapsed / bossSpecialWindupSeconds, 0f, 1f)
                : 0.5f;
            float tremor = 0.025f + charge * 0.085f;
            float phase = _motionElapsed * MathF.Tau * 24f;
            offset.X += MathF.Sin(phase) * tremor;
            offset.Z += MathF.Cos(phase * 1.13f) * tremor * 0.5f;
            float pulse = MathF.Sin(_motionElapsed * 18f) * 0.03f * charge;
            sx += 0.05f * charge + pulse;
            sy -= 0.05f * charge - pulse;
        }

        if (bossLunging || _attackLungeRemaining > 0f)
        {
            float t = bossLunging ? 1f : _attackLungeRemaining / 0.20f;
            float sinYaw = MathF.Sin(yawRadians);
            float cosYaw = MathF.Cos(yawRadians);
            float reach = bossLunging ? 0.42f : 0.28f * t;
            offset.X += sinYaw * reach;
            offset.Z += cosYaw * reach;
            sx += 0.09f * t;
            sy -= 0.06f * t;
        }

        if (_recoilRemaining > 0f)
        {
            float t = _recoilRemaining / 0.18f;
            sx += 0.11f * t;
            sy -= 0.09f * t;
            offset.X += MathF.Sin(_motionElapsed * MathF.Tau * 32f) * 0.05f * t;
        }

        if (_isShocked)
        {
            float phase = _statusElapsed * MathF.Tau * 38f;
            offset += new Vector3(
                MathF.Sin(phase) * 0.06f,
                MathF.Sin(phase * 1.37f) * 0.015f,
                MathF.Cos(phase * 0.89f) * 0.025f);
        }
        else if (_isStunned)
        {
            float phase = _statusElapsed * MathF.Tau * 14f;
            offset += new Vector3(
                MathF.Sin(phase) * 0.03f,
                0f,
                MathF.Cos(phase * 0.75f) * 0.015f);
        }

        VisualOffsetMeters = offset;
        ScaleX = Math.Clamp(sx, 0.82f, 1.24f);
        ScaleY = Math.Clamp(sy, 0.82f, 1.24f);
    }
}
