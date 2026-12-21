using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Unit tests for the layered paper-doll protagonist runtime (ADR 0001 §5–§6):
/// col-aware source rectangles, AssetCatalog resolution, weapon attack_style clip selection,
/// fixed draw order (body → outfit → talisman → weapon), missing-clip omission, and single-clock frame sync.
/// </summary>
public sealed class ProtagonistActorViewTests
{
    private static readonly ActorId PlayerId = new(1, 1);

    [Fact]
    public void AssetScope_Release_DisposesOnlyThatResourceAndNotAgainAtScopeEnd()
    {
        var scope = new AssetScope("test");
        var unequipped = scope.Track(new CountingDisposable());
        var equipped = scope.Track(new CountingDisposable());

        scope.Release(unequipped);
        Assert.Equal(1, unequipped.Disposals);
        Assert.Equal(0, equipped.Disposals);

        scope.Release(unequipped);          // releasing twice is a no-op
        scope.Dispose();
        Assert.Equal(1, unequipped.Disposals);
        Assert.Equal(1, equipped.Disposals);
    }

    private sealed class CountingDisposable : IDisposable
    {
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
    }

    [Fact]
    public void SpriteSheet_ReadsColAndPaperDollMetadata_AndKeepsLegacyCompatibility()
    {
        string root = FindRepoRoot();
        string dir = Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist");

        var bodyBase = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "body_neutral_base.json"));
        Assert.Equal("body", bodyBase.Layer);
        Assert.Equal("neutral", bodyBase.Variant);
        Assert.Null(bodyBase.ItemId);
        Assert.Null(bodyBase.AttackStyle);
        Assert.Equal(14, bodyBase.GroundOffsetPixels);

        // idle_se starts at row 0, col 4 (128x128 cell); frame 2 must land on col 6 -> x = 768.
        var idleSe = bodyBase.GetClip("idle_se");
        Assert.Equal(4, idleSe.Column);
        Assert.Equal(new Rectangle(6 * 128, 0, 128, 128), bodyBase.GetSourceRectangle(idleSe, 2));

        var weaponAction = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "item_itauba_club_action.json"));
        Assert.Equal("weapon", weaponAction.Layer);
        Assert.Equal("itauba_club", weaponAction.ItemId);
        Assert.Equal("swing", weaponAction.AttackStyle);
        Assert.Equal(14, weaponAction.GroundOffsetPixels);

        // Legacy sheet without col or paper-doll fields must default cleanly.
        var legacy = SpriteSheetLoader.ParseMetadataJson("""
            {
              "cell_width": 64,
              "cell_height": 64,
              "world_height_m": 1.5,
              "directions": 4,
              "view_pitch_deg": 40,
              "animations": [
                { "name": "idle_s", "row": 2, "frames": 3, "fps": 6, "loop": true, "flip_x": false, "events": [] }
              ]
            }
            """);
        Assert.Null(legacy.Layer);
        Assert.Null(legacy.Variant);
        Assert.Null(legacy.ItemId);
        Assert.Null(legacy.AttackStyle);
        Assert.Equal(0, legacy.GroundOffsetPixels);
        var legacyClip = legacy.GetClip("idle_s");
        Assert.Equal(0, legacyClip.Column);
        Assert.Equal(new Rectangle(2 * 64, 2 * 64, 64, 64), legacy.GetSourceRectangle(legacyClip, 2));
    }

    [Fact]
    public void AssetCatalog_ResolvesProtagonistBodyAndItemPaths()
    {
        string root = FindRepoRoot();
        var catalog = new AssetCatalog(Path.Combine(root, "docs", "GDD_ASSETS.json"), Path.Combine(root, "Content"));

        Assert.True(catalog.IsFolder("char_protagonist_base"));
        Assert.Equal(
            Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist", "body_neutral_base.png"),
            catalog.ResolveProtagonistBody("char_protagonist_base", "neutral", action: false));
        Assert.Equal(
            Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist", "body_stone_ochre_action.png"),
            catalog.ResolveProtagonistBody("char_protagonist_base", "stone_ochre", action: true));
        Assert.Equal(
            Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist", "item_itauba_club_action.png"),
            catalog.ResolveProtagonistItem("char_protagonist_base", "itauba_club", action: true));
    }

    [Theory]
    [InlineData(null, "attack_thrust_s")]
    [InlineData("swing", "attack_swing_s")]
    [InlineData("thrust", "attack_thrust_s")]
    [InlineData("claws", "attack_claws_s")]
    [InlineData("blowgun", "attack_blowgun_s")]
    [InlineData("point", "attack_point_s")]
    public void ActorView_AttackClipSelection_FollowsEquippedWeaponStyleOrUnarmedThrust(
        string? weaponStyle,
        string expectedClip)
    {
        var events = new EventBus();
        var bodyBase = BuildBodyBaseSheet("neutral");
        var bodyAction = BuildBodyActionSheet("neutral");
        using var view = new ActorView(PlayerId, bodyBase, events, bodyAction);

        if (weaponStyle is not null)
        {
            var weaponAction = BuildActionLayerSheet("weapon", $"test_{weaponStyle}", weaponStyle, $"attack_{weaponStyle}", "cast");
            view.SetLayers(default, default, new SpriteSheetPair(null, weaponAction));
        }

        // Facing south (+Z): yaw = 0 -> suffix "_s".
        events.Publish(new BasicAttackStarted(PlayerId, Vector3.Zero, Vector3.UnitZ, WindupSeconds: 0.25f));

        Assert.Equal(expectedClip, view.CurrentClipName);

        // I-18: windup cadence scales so frame 3 ("impact") lands right at WindupSeconds.
        view.Update(0.25f, IdleState());
        Assert.Equal(3, view.CurrentFrame);

        // V87: after the hit the follow-through is slower, so one wind-up frame of time no longer advances a frame.
        view.Update(0.25f / 3f, IdleState());
        Assert.Equal(3, view.CurrentFrame);
    }

    [Fact]
    public void ActorView_RangedStaffBasicAttack_UsesPointClipAndLandsFrame3AtWindup()
    {
        var events = new EventBus();
        var bodyBase = BuildBodyBaseSheet("seasons_blue");
        var bodyAction = BuildBodyActionSheet("seasons_blue");
        var staffAction = BuildActionLayerSheet("weapon", "storm_staff", "point", "attack_point", "cast");
        using var view = new ActorView(PlayerId, bodyBase, events, bodyAction);
        view.SetLayers(default, default, new SpriteSheetPair(null, staffAction));

        // Ranged staff basic attack (D40) aims the staff at the target; frame 3 matches the storm bolt launch.
        events.Publish(new BasicAttackStarted(
            PlayerId, Vector3.Zero, Vector3.UnitZ, WindupSeconds: 0.20f,
            WeaponItemId: "storm_staff", CombatRange: "ranged", VfxProfile: "storm_bolt"));

        Assert.Equal("attack_point_s", view.CurrentClipName);
        view.Update(0.20f, IdleState());
        Assert.Equal(3, view.CurrentFrame);

        // Body sheets without the aiming pose fall back to the cast clip (D35).
        using var oldView = new ActorView(PlayerId, bodyBase, events, BuildBodyActionSheet("seasons_blue", withPoint: false));
        oldView.SetLayers(default, default, new SpriteSheetPair(null, staffAction));
        events.Publish(new BasicAttackStarted(
            PlayerId, Vector3.Zero, Vector3.UnitZ, WindupSeconds: 0.20f,
            WeaponItemId: "storm_staff", CombatRange: "ranged", VfxProfile: "storm_bolt"));
        Assert.Equal("cast_s", oldView.CurrentClipName);

        // Blowgun keeps attack_blowgun even though it is ranged.
        var blowgunAction = BuildActionLayerSheet("weapon", "tucum_blowgun", "blowgun", "attack_blowgun", "cast");
        view.SetLayers(default, default, new SpriteSheetPair(null, blowgunAction));
        events.Publish(new BasicAttackStarted(
            PlayerId, Vector3.Zero, Vector3.UnitZ, WindupSeconds: 0.20f,
            WeaponItemId: "tucum_blowgun", CombatRange: "ranged", VfxProfile: "thorn_dart"));

        Assert.Equal("attack_blowgun_s", view.CurrentClipName);
    }

    [Fact]
    public void ActorView_VisibleLayers_MaintainFixedOrderAndOmitMissingClips()
    {
        var events = new EventBus();
        var bodyBase = BuildBodyBaseSheet("stone_ochre");
        var bodyAction = BuildBodyActionSheet("stone_ochre");
        var outfitBase = BuildBaseLayerSheet("outfit", "fiber_cloak", rowOffset: 1);
        var outfitAction = BuildActionLayerSheet("outfit", "fiber_cloak", attackStyle: null, "attack_swing", "attack_thrust", "cast");
        var talismanBase = BuildBaseLayerSheet("talisman", "jaguar_tooth", rowOffset: 2);
        var talismanAction = BuildActionLayerSheet("talisman", "jaguar_tooth", attackStyle: null, "attack_swing", "attack_thrust", "cast");
        var weaponBase = BuildBaseLayerSheet("weapon", "itauba_club", rowOffset: 3, attackStyle: "swing");
        // Weapon action sheet only has attack_swing and cast (not attack_thrust).
        var weaponAction = BuildActionLayerSheet("weapon", "itauba_club", attackStyle: "swing", "attack_swing", "cast");

        using var view = new ActorView(PlayerId, bodyBase, events, bodyAction);
        view.SetLayers(
            new SpriteSheetPair(outfitBase, outfitAction),
            new SpriteSheetPair(talismanBase, talismanAction),
            new SpriteSheetPair(weaponBase, weaponAction));

        view.Update(0.016f, IdleState());
        Assert.Equal(["body", "outfit", "talisman", "weapon"], view.VisibleLayers.Select(l => l.Layer).ToArray());

        // Unequip outfit and talisman -> only body and weapon remain in order.
        view.SetLayers(default, default, new SpriteSheetPair(weaponBase, weaponAction));
        Assert.Equal(["body", "weapon"], view.VisibleLayers.Select(l => l.Layer).ToArray());

        // Restore outfit/talisman, equip a weapon whose action sheet only has attack_swing (no cast):
        // during AbilityCast the weapon layer must be omitted while body/outfit/talisman stay visible.
        var swingOnlyWeaponAction = BuildActionLayerSheet("weapon", "partial_club", attackStyle: "swing", "attack_swing");
        view.SetLayers(
            new SpriteSheetPair(outfitBase, outfitAction),
            new SpriteSheetPair(talismanBase, talismanAction),
            new SpriteSheetPair(weaponBase, swingOnlyWeaponAction));

        events.Publish(new AbilityCast(PlayerId, "test_skill", Vector3.Zero, Vector3.UnitZ));
        Assert.Equal("cast_s", view.CurrentClipName);
        Assert.Equal(["body", "outfit", "talisman"], view.VisibleLayers.Select(l => l.Layer).ToArray());
    }

    [Fact]
    public void ActorView_SingleClock_SynchronizesFrameIndexAndFlipAcrossAllLayers()
    {
        var events = new EventBus();
        string root = FindRepoRoot();
        string dir = Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist");

        // Exercise against the real sample pack JSONs plus a synthetic outfit/talisman with distinct col offsets.
        var bodyBase = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "body_neutral_base.json"));
        var bodyAction = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "body_neutral_action.json"));
        var clubBase = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "item_itauba_club_base.json"));
        var clubAction = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "item_itauba_club_action.json"));
        var outfitBase = BuildBaseLayerSheet("outfit", "fiber_cloak", rowOffset: 1);
        var outfitAction = BuildActionLayerSheet("outfit", "fiber_cloak", attackStyle: null, "attack_swing", "cast");

        using var view = new ActorView(PlayerId, bodyBase, events, bodyAction);
        view.SetLayers(
            new SpriteSheetPair(outfitBase, outfitAction),
            default,
            new SpriteSheetPair(clubBase, clubAction));

        // Run west (-X): yaw = -PI/2 -> sector maps to "e" with FlipX = true.
        var runWest = new ActorMotionState(
            YawRadians: -MathF.PI * 0.5f,
            HorizontalSpeed: 6f,
            RunReferenceSpeed: 6f,
            IsDodging: false,
            DodgeDurationSeconds: 0.3f,
            IsAlive: true);

        // Advance 2.5 frames at 10 fps -> frame index 2 of run_e.
        view.Update(0.25f, runWest);
        Assert.Equal("run_e", view.CurrentClipName);
        Assert.Equal(2, view.CurrentFrame);
        Assert.True(view.FlipX);
        Assert.Equal(3, view.VisibleLayers.Count);
        Assert.Equal(bodyBase.GetSourceRectangle(bodyBase.GetClip("run_e"), 2), view.VisibleLayers[0].SourceRectangle);
        Assert.Equal(outfitBase.GetSourceRectangle(outfitBase.GetClip("run_e"), 2), view.VisibleLayers[1].SourceRectangle);
        Assert.Equal(clubBase.GetSourceRectangle(clubBase.GetClip("run_e"), 2), view.VisibleLayers[2].SourceRectangle);

        // Cast: holds before frame 3 until AbilityPhaseChanged leaves Windup (I-18), then jumps all layers to frame 3.
        events.Publish(new AbilityCast(PlayerId, "test_skill", Vector3.Zero, Vector3.UnitZ));
        view.Update(0.4f, IdleState());
        Assert.Equal("cast_s", view.CurrentClipName);
        Assert.Equal(2, view.CurrentFrame);
        Assert.Equal(clubAction.GetSourceRectangle(clubAction.GetClip("cast_s"), 2), view.VisibleLayers[2].SourceRectangle);

        events.Publish(new AbilityPhaseChanged(PlayerId, "test_skill", nameof(AbilityPhase.Active)));
        Assert.Equal(3, view.CurrentFrame);
        Assert.Equal(bodyAction.GetSourceRectangle(bodyAction.GetClip("cast_s"), 3), view.VisibleLayers[0].SourceRectangle);
        Assert.Equal(outfitAction.GetSourceRectangle(outfitAction.GetClip("cast_s"), 3), view.VisibleLayers[1].SourceRectangle);
        Assert.Equal(clubAction.GetSourceRectangle(clubAction.GetClip("cast_s"), 3), view.VisibleLayers[2].SourceRectangle);
    }

    [Fact]
    public void ActorView_FaceYaw_TurnsTheStandingPreviewAndLayersCarryTheGroundOffset()
    {
        var events = new EventBus();
        string root = FindRepoRoot();
        string dir = Path.Combine(root, "Content", "Sprites", "Characters", "Protagonist");
        var bodyBase = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "body_neutral_base.json"));
        var bodyAction = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "body_neutral_action.json"));
        var bladeBase = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "item_obsidian_blade_base.json"));
        var bladeAction = SpriteSheetLoader.LoadMetadataOnly(Path.Combine(dir, "item_obsidian_blade_action.json"));

        // The Bornal preview is bound to no actor and never moves: only FaceYaw turns it.
        using var view = new ActorView(ActorId.Invalid, bodyBase, events, bodyAction);
        view.SetLayers(default, default, new SpriteSheetPair(bladeBase, bladeAction));

        view.Update(0.016f, IdleState());
        Assert.Equal("idle_s", view.CurrentClipName);
        Assert.False(view.FlipX);

        view.FaceYaw(MathF.PI * 0.5f);
        view.Update(0.016f, IdleState());
        Assert.Equal("idle_e", view.CurrentClipName);
        Assert.False(view.FlipX);

        view.FaceYaw(-MathF.PI * 0.75f); // north-west = mirrored north-east
        view.Update(0.016f, IdleState());
        Assert.Equal("idle_ne", view.CurrentClipName);
        Assert.True(view.FlipX);

        Assert.Equal(["body", "weapon"], view.VisibleLayers.Select(l => l.Layer).ToArray());
        Assert.All(view.VisibleLayers, l => Assert.Equal(bodyBase.GroundOffsetPixels, l.GroundOffsetPixels));

        // Combat events for real actors never pose the preview.
        events.Publish(new AbilityCast(PlayerId, "test_skill", Vector3.Zero, Vector3.UnitZ));
        Assert.Equal("idle_ne", view.CurrentClipName);
    }

    [Fact]
    public void ActorView_Cast_KeepsPoseUntilImpact_ThenMovementReturnsToRun()
    {
        var events = new EventBus();
        using var view = new ActorView(PlayerId, BuildBodyBaseSheet("neutral"), events, BuildBodyActionSheet("neutral"));
        var moving = new ActorMotionState(0f, 6f, 6f, false, 0f, IsAlive: true);

        events.Publish(new AbilityCast(PlayerId, "test_skill", Vector3.Zero, Vector3.UnitZ));
        view.Update(0.1f, in moving); // stale speed on the cast frame must not drop the wind-up
        Assert.Equal("cast_s", view.CurrentClipName);

        events.Publish(new AbilityPhaseChanged(PlayerId, "test_skill", nameof(AbilityPhase.Active)));
        view.Update(0.01f, in moving);
        Assert.Equal("run_s", view.CurrentClipName);
    }

    private static ActorMotionState IdleState() => new(
        YawRadians: 0f,
        HorizontalSpeed: 0f,
        RunReferenceSpeed: 6f,
        IsDodging: false,
        DodgeDurationSeconds: 0.3f,
        IsAlive: true);

    private static SpriteSheet BuildBodyBaseSheet(string variant) =>
        BuildSheet(cellSize: 128, layer: "body", variant: variant, itemId: null, attackStyle: null, rowOffset: 0,
            ("idle", 4, 6f, true, false),
            ("run", 6, 10f, true, false),
            ("dodge", 4, 12f, false, false),
            ("hurt", 2, 8f, false, false),
            ("death", 6, 8f, false, false));

    private static readonly string[] BodyActionClipsWithoutPoint =
        ["attack_swing", "attack_thrust", "attack_claws", "attack_blowgun", "cast"];

    private static SpriteSheet BuildBodyActionSheet(string variant, bool withPoint = true) =>
        BuildSheet(cellSize: 192, layer: "body", variant: variant, itemId: null, attackStyle: null, rowOffset: 0,
            BodyActionClipsWithoutPoint
                .Concat(withPoint ? ["attack_point"] : Array.Empty<string>())
                .Select(a => (a, 6, 12f, false, true))
                .ToArray());

    private static SpriteSheet BuildBaseLayerSheet(string layer, string itemId, int rowOffset, string? attackStyle = null) =>
        BuildSheet(cellSize: 128, layer: layer, variant: null, itemId: itemId, attackStyle: attackStyle, rowOffset: rowOffset,
            ("idle", 4, 6f, true, false),
            ("run", 6, 10f, true, false),
            ("dodge", 4, 12f, false, false),
            ("hurt", 2, 8f, false, false),
            ("death", 6, 8f, false, false));

    private static SpriteSheet BuildActionLayerSheet(string layer, string itemId, string? attackStyle, params string[] anims) =>
        BuildSheet(cellSize: 192, layer: layer, variant: null, itemId: itemId, attackStyle: attackStyle, rowOffset: 1,
            anims.Select(a => (a, 6, 12f, false, true)).ToArray());

    private static SpriteSheet BuildSheet(
        int cellSize,
        string layer,
        string? variant,
        string? itemId,
        string? attackStyle,
        int rowOffset,
        params (string BaseName, int Frames, float Fps, bool Loop, bool ImpactAt3)[] anims)
    {
        string[] dirs = ["s", "se", "e", "ne", "n"];
        var clips = new Dictionary<string, SpriteAnimationClip>(StringComparer.OrdinalIgnoreCase);
        int row = rowOffset;
        int col = 0;
        foreach (var (baseName, frames, fps, loop, impactAt3) in anims)
        {
            IReadOnlyList<SpriteFrameEvent> ev = impactAt3 ? [new SpriteFrameEvent(3, "impact")] : [];
            foreach (string d in dirs)
            {
                if (col + frames > 12)
                {
                    row++;
                    col = 0;
                }
                string name = $"{baseName}_{d}";
                clips[name] = new SpriteAnimationClip(name, row, frames, fps, loop, false, ev, col);
                col += frames;
            }
        }

        return new SpriteSheet(
            texture: null!,
            cellWidth: cellSize,
            cellHeight: cellSize,
            worldHeightMeters: 1.75f,
            directions: 8,
            viewPitchDegrees: 35f,
            clips: clips,
            layer: layer,
            variant: variant,
            itemId: itemId,
            attackStyle: attackStyle,
            groundOffsetPixels: 14);
    }

    [Theory]
    [InlineData(false, "point", "ranged", "attack_point_s")]
    [InlineData(false, "swing", "melee", "attack_swing_s")]
    [InlineData(true, "swing", null, "cast_s")]
    public void ActorView_PlayPreviewAction_PlaysWithoutHoldingAndReturnsToIdle(
        bool isCast,
        string weaponStyle,
        string? combatRange,
        string expectedClip)
    {
        var events = new EventBus();
        var bodyBase = BuildBodyBaseSheet("stone_ochre");
        var bodyAction = BuildBodyActionSheet("stone_ochre");
        var weaponBase = BuildBaseLayerSheet("weapon", "preview_weapon", rowOffset: 0, attackStyle: weaponStyle);
        var weaponAction = BuildActionLayerSheet("weapon", "preview_weapon", weaponStyle, $"attack_{weaponStyle}", "cast");

        using var view = new ActorView(ActorId.Invalid, bodyBase, events, bodyAction);
        view.SetLayers(default, default, new SpriteSheetPair(weaponBase, weaponAction));
        view.FaceYaw(0f);

        view.PlayPreviewAction(isCast, combatRange);
        Assert.True(view.IsPlayingAction);
        Assert.Equal(expectedClip, view.CurrentClipName);

        // Advancing past the full 6-frame @ 12 fps (0.5 s) clip must finish without waiting for ReleaseImpact().
        var idleMotion = new ActorMotionState(0f, 0f, 6f, false, 0f, IsAlive: true);
        for (int step = 0; step < 12; step++)
            view.Update(0.08f, in idleMotion);

        Assert.False(view.IsPlayingAction);
        Assert.Equal("idle_s", view.CurrentClipName);
    }
}
