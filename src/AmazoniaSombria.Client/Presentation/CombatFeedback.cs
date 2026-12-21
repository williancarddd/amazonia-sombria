using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Balance;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation;

/// <summary>
/// World-anchored combat overlay (P45): enemy and escort health bars and the enemy attack windup telegraph, plus the
/// floating combat numbers that <see cref="FeedbackDirector"/> spawns. Event → feedback decisions (numbers, flash,
/// shake, hit-stop, skill areas) belong to the director (V37); this class only draws.
/// </summary>
public sealed class CombatFeedback
{
    private readonly FloatingCombatText _combatText;

    public CombatFeedback(FloatingCombatText combatText) =>
        _combatText = combatText ?? throw new ArgumentNullException(nameof(combatText));

    /// <summary>"[I]".."[V]" badge above each enemy bar, built once: the bars are drawn every frame (R7-15).</summary>
    private static readonly string[] TierTags = Enumerable
        .Range(TierMapping.MinTier, TierMapping.MaxTier - TierMapping.MinTier + 1)
        .Select(tier => $"[{TierMapping.ToRoman(tier)}]")
        .ToArray();

    /// <summary>Lowest height of an enemy's name and health bar above its feet.</summary>
    public const float MinEnemyBarHeightMeters = 2.15f;

    /// <summary>The hand cursor art, shown bobbing over a body with loot (V102); null until the scene loads it.</summary>
    public (Texture2D Texture, Rectangle Source)? LootHand { get; set; }

    /// <summary>Set by the scene: the countdown text of a boss's return.</summary>
    public Func<float, string>? BossRespawnLabel { get; set; }

    /// <summary>Set by the scene: localized tag shown on enemies with frontal armor.</summary>
    public string? ArmoredTagLabel { get; set; }

    private const float BodyMarkerHeightMeters = 1.9f;

    /// <summary>Countdown over each fallen boss and the hand over each body that still holds loot.</summary>
    private void DrawBossBodies(SpriteBatch sb, BitmapFont font, TopDownCamera cam, Viewport viewport, DisplayService display,
        RpgSessionController rpg)
    {
        float bob = MathF.Sin((float)rpg.PlayedSeconds * 4f) * 5f;
        for (int i = 0; i < rpg.Enemies.Count; i++)
        {
            var body = rpg.Enemies[i].Actor;
            if (!rpg.IsBossBody(body.Id) ||
                !cam.TryWorldToScreen(body.Position + Vector3.Up * BodyMarkerHeightMeters, viewport, out var screen))
                continue;
            Vector2 at = display.ScreenToVirtual(new Point((int)screen.X, (int)screen.Y));

            foreach (var arena in rpg.BossArenas)
            {
                if (arena.Corpse != body.Id || arena.RespawnSeconds <= 0f || BossRespawnLabel is not { } label)
                    continue;
                string text = label(arena.RespawnSeconds);
                var size = font.Measure(text, 0.52f);
                var pos = new Vector2(at.X - size.X * 0.5f, at.Y);
                font.Draw(sb, text, pos + new Vector2(1.5f, 1.5f), new Color(4, 6, 5), 0.52f);
                font.Draw(sb, text, pos, AmazoniaUiTheme.AmberBright, 0.52f);
            }

            if (rpg.HasBossLoot(body.Id) && LootHand is { } hand)
                sb.Draw(hand.Texture, new Rectangle((int)at.X - 22, (int)(at.Y - 52f + bob), 44, 44), hand.Source, Color.White);
        }
    }

    /// <summary>Set by the scene: where an enemy's bar goes, so a tall sprite (O Eco da Voz) is not cut by it.</summary>
    public Func<ActorId, float>? EnemyBarHeightMeters { get; set; }

    /// <summary>
    /// Enemy attack windup telegraphs (R8-02, V20) drawn from <see cref="RpgSessionController.GetAttackThreat"/>, the
    /// same numbers the hit test uses: a melee strike shows a crisp ring at its true reach (range + pad, + lunge for
    /// fast enemies) with an inner ring closing in as the windup completes; a ranged shot shows the projectile lane
    /// from the enemy toward its target, as wide as the projectile's hit body. The shape follows the enemy where it is
    /// drawn (<paramref name="interpolationAlpha"/>, the scene's draw alpha, §6.1): see <see cref="ToDrawnThreat"/>.
    /// </summary>
    public void QueueEnemyAttackTelegraphs(
        BillboardBatch batch,
        Texture2D ringTex,
        Texture2D laneTex,
        TopDownCamera cam,
        RpgSessionController? rpg,
        Func<float, float, float> sampleGroundHeight,
        float interpolationAlpha)
    {
        if (rpg is null)
            return;

        var edge = new Color(236, 48, 48);
        var closing = new Color(255, 112, 84);
        for (int i = 0; i < rpg.Enemies.Count; i++)
        {
            var unit = rpg.Enemies[i];
            var threat = ToDrawnThreat(rpg.GetAttackThreat(unit), unit.Actor, interpolationAlpha);
            float progress = threat.Progress;
            switch (threat.Kind)
            {
                case EnemyThreatKind.Disc:
                {
                    float r = threat.RadiusMeters;
                    batch.AddTerrainGroundDecal(ringTex, threat.Origin, r, r, edge * (0.7f + 0.3f * progress), cam,
                        sampleGroundHeight, liftY: 0.13f, gridCols: 8, gridRows: 8);
                    float inner = r * progress;
                    if (inner > 0.05f)
                        batch.AddTerrainGroundDecal(ringTex, threat.Origin, inner, inner, closing * (0.35f + 0.5f * progress), cam,
                            sampleGroundHeight, liftY: 0.12f, gridCols: 6, gridRows: 6);
                    break;
                }
                case EnemyThreatKind.Lane:
                {
                    Vector3 delta = threat.LaneEnd - threat.Origin;
                    delta.Y = 0f;
                    float length = delta.Length();
                    if (length < 0.1f)
                        break;
                    Vector3 dir = delta / length;
                    Vector3 mid = threat.Origin + dir * (length * 0.5f);
                    float rotation = MathF.Atan2(-dir.X, dir.Z);
                    batch.AddTerrainGroundDecal(laneTex, mid, threat.LaneHalfWidthMeters, length * 0.5f, edge * (0.6f + 0.4f * progress),
                        cam, sampleGroundHeight, liftY: 0.13f, rotation: rotation, gridCols: 3, gridRows: 12);
                    break;
                }
            }
        }
    }

    /// <summary>Green ground traces show where a walking 2A boss leaves its poisonous roots.</summary>
    public void QueueBossPoisonTrails(
        BillboardBatch batch,
        Texture2D softDisc,
        TopDownCamera camera,
        RpgSessionController? rpg,
        Func<float, float, float> sampleGroundHeight)
    {
        if (rpg is null)
            return;
        foreach (var patch in rpg.BossPoisonTrailPatches)
        {
            float fade = Math.Clamp(patch.RemainingSeconds / patch.LifetimeSeconds, 0f, 1f);
            float pulse = 0.78f + 0.22f * MathF.Sin((patch.LifetimeSeconds - patch.RemainingSeconds) * 8f);
            var color = new Color(83, 139, 40) * (0.54f * fade * pulse);
            batch.AddTerrainGroundDecal(
                softDisc, patch.Position, patch.RadiusMeters, patch.RadiusMeters * 0.78f,
                color, camera, sampleGroundHeight, liftY: 0.12f, gridCols: 4, gridRows: 4);
        }
    }

    /// <summary>
    /// The threat shape moved with its enemy from the step position to the drawn one (presentation only: the hit test
    /// keeps the raw shape). Radius, lane length, direction and progress are unchanged.
    /// </summary>
    internal static EnemyThreatShape ToDrawnThreat(in EnemyThreatShape threat, Actor self, float interpolationAlpha)
    {
        ArgumentNullException.ThrowIfNull(self);
        if (threat.Kind == EnemyThreatKind.None)
            return threat;
        Vector3 offset = self.GetInterpolatedPosition(interpolationAlpha) - self.Position;
        return threat with { Origin = threat.Origin + offset, LaneEnd = threat.LaneEnd + offset };
    }

    /// <param name="interpolationAlpha">The scene's draw alpha (§6.1: the clock's alpha, frozen while paused or behind a
    /// modal), so bars sit over the sprites drawn between the last two steps; 1 = the current step.</param>
    public void DrawWorldOverlays(
        SpriteBatch sb,
        BitmapFont font,
        AmazoniaUiTheme ui,
        TopDownCamera cam,
        Viewport viewport,
        DisplayService display,
        RpgSessionController? rpg,
        float interpolationAlpha = 1f)
    {
        if (rpg is not null)
        {
            if (rpg.ActiveEscort is { } escort && escort.Actor.Health is { } escortHp)
            {
                Vector3 world = escort.Actor.GetInterpolatedPosition(interpolationAlpha) + Vector3.Up * 2.0f;
                if (cam.TryWorldToScreen(world, viewport, out var screen))
                {
                    Vector2 pos = display.ScreenToVirtual(new Point((int)screen.X, (int)screen.Y));
                    const int width = 76;
                    const int height = 8;
                    int x = (int)pos.X - width / 2;
                    int y = (int)pos.Y - 20;
                    sb.Draw(ui.Pixel, new Rectangle(x - 1, y - 1, width + 2, height + 2), new Color(10, 14, 12, 225));
                    float ratio = Math.Clamp(escortHp.Current / MathF.Max(1f, escortHp.Max), 0f, 1f);
                    sb.Draw(ui.Pixel, new Rectangle(x, y, (int)(width * ratio), height), new Color(72, 202, 112));
                }
            }
            for (int i = 0; i < rpg.Enemies.Count; i++)
            {
                var unit = rpg.Enemies[i];
                if (unit.Actor.Health is not { IsAlive: true } hp) continue;

                float barHeight = EnemyBarHeightMeters?.Invoke(unit.Actor.Id) ?? MinEnemyBarHeightMeters;
                Vector3 headWorld = unit.Actor.GetInterpolatedPosition(interpolationAlpha) + Vector3.Up * barHeight;
                if (!cam.TryWorldToScreen(headWorld, viewport, out var screenPos))
                    continue;

                Vector2 uiPos = display.ScreenToVirtual(new Point((int)screenPos.X, (int)screenPos.Y));
                int barW = unit.Definition.IsBoss ? 120 : 68;
                int barH = unit.Definition.IsBoss ? 9 : 7;
                int bx = (int)(uiPos.X - barW * 0.5f);
                int by = (int)(uiPos.Y - 12);

                // Enemy name + compact [I..V] Escalao badge above bar
                int playerTier = TierMapping.ExpectedTierForLevel(rpg.Progression.Level);
                int enemyTier = unit.Definition.DifficultyTier;
                string tierTag = TierTags[Math.Clamp(enemyTier, TierMapping.MinTier, TierMapping.MaxTier) - TierMapping.MinTier];
                Color tierColor = enemyTier >= playerTier + 2
                    ? new Color(248, 92, 82)
                    : enemyTier == playerTier + 1
                        ? AmazoniaUiTheme.AmberBright
                        : AmazoniaUiTheme.GetTierColor(enemyTier);
                Color nameColor = unit.Brain.CurrentStateId == EnemyStateId.Attack
                    ? new Color(255, 132, 118)
                    : AmazoniaUiTheme.TextPrimary;
                var nm = font.Measure(unit.Definition.DisplayName, 0.38f);
                var tm = font.Measure(tierTag, 0.36f);
                float totalW = nm.X + 5f + tm.X;
                float startX = uiPos.X - totalW * 0.5f;
                font.Draw(sb, unit.Definition.DisplayName, new Vector2(startX, by - 16), nameColor, 0.38f);
                font.Draw(sb, tierTag, new Vector2(startX + nm.X + 5f, by - 15), tierColor, 0.36f);

                // Bar frame & fill
                sb.Draw(ui.Pixel, new Rectangle(bx - 1, by - 1, barW + 2, barH + 2), new Color(10, 14, 12, 225));
                float ratio = Math.Clamp(hp.Current / hp.Max, 0f, 1f);
                sb.Draw(ui.Pixel, new Rectangle(bx, by, (int)(barW * ratio), barH), new Color(206, 46, 52));

                if (unit.Actor.FrontalDamageMult < 0.99f && !string.IsNullOrEmpty(ArmoredTagLabel))
                {
                    var am = font.Measure(ArmoredTagLabel, 0.32f);
                    font.Draw(sb, ArmoredTagLabel, new Vector2(uiPos.X - am.X * 0.5f, by + barH + 2), new Color(214, 196, 148), 0.32f);
                }
            }
        }

        if (rpg is not null)
            DrawBossBodies(sb, font, cam, viewport, display, rpg);

        _combatText.Draw(sb, font, cam, viewport, display);
    }
}
