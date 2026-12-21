using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    // Golden nameplate color for main named NPCs (toggleable in Settings)
    private static readonly Color NpcNameGold = new(255, 214, 92, 255);
    private const float NpcNameMaxDistanceMeters = 32f;

    private readonly HashSet<string> _drawnNpcIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _markerNpcIds = new(StringComparer.Ordinal);
    private InputFrame _lastHudInput;

    public void Draw(
        RenderContext ctx,
        RpgSessionController rpg,
        TimeOfDay timeOfDay,
        bool paused,
        int pauseSelectedIndex = 0,
        CombatFeedback? combatFeedback = null,
        TopDownCamera? camera = null,
        Point virtualCursor = default,
        bool showNpcNames = true,
        IReadOnlyDictionary<string, NpcView>? npcViews = null,
        ActorView? characterPreview = null,
        int aimingHotbarSlot = -1,
        InputFrame input = default,
        SeasonCycle? season = null,
        IReadOnlyDictionary<ActorId, EnemyView>? enemyViews = null,
        Vector3 aimWorldPoint = default)
    {
        _lastHudInput = input;
        var sb = ctx.SpriteBatch;
        var display = ctx.Display;
        _display = display;
        _characterPreview = characterPreview;
        _uiTransform = display.UiTransform;
        var layouts = Layouts();

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        if (camera is not null)
            DrawNpcNameplates(sb, rpg, camera, ctx.Device.Viewport, display, npcViews, showNpcNames);

        if (combatFeedback is not null && camera is not null)
            combatFeedback.DrawWorldOverlays(sb, _font, _ui, camera, ctx.Device.Viewport, display, rpg, ctx.InterpolationAlpha);

        int statusTopY = DrawTargetFrame(sb, rpg, aimWorldPoint, virtualCursor, enemyViews, display.UiWidth, display.UiHeight);
        DrawStatusBadges(sb, rpg, statusTopY);
        DrawMinimap(sb, rpg, timeOfDay, season, display.UiWidth);
        DrawObjectives(sb, rpg, display.UiWidth);
        DrawCentralDiabloHud(sb, rpg, display.UiWidth, display.UiHeight, virtualCursor, aimingHotbarSlot);
        DrawActiveEffectsStrip(sb, rpg, display.UiWidth, display.UiHeight, virtualCursor);
        DrawPromptAndToast(sb, rpg, display.UiWidth, display.UiHeight, camera, ctx.Device.Viewport, display);

        if (rpg.ActiveModal != RpgModalKind.SkillTree)
            NoteSkillTreeClosed();

        if (rpg.ActiveModal == RpgModalKind.WorldMap)
            DrawWorldMapModal(sb, rpg, layouts.WorldMap, virtualCursor, season);
        else if (rpg.ActiveModal != RpgModalKind.None)
            DrawActiveModal(sb, rpg, layouts, virtualCursor);

        if (paused)
            DrawPauseOverlay(sb, layouts, pauseSelectedIndex, virtualCursor);

        sb.End();
    }

    /// <summary>
    /// Draws resident conversation markers and optional nameplates above named NPCs.
    /// The marker remains visible when the "Nomes dos Moradores" setting hides names.
    /// </summary>
    private void DrawNpcNameplates(
        SpriteBatch sb,
        RpgSessionController rpg,
        TopDownCamera camera,
        Viewport viewport,
        Platform.DisplayService display,
        IReadOnlyDictionary<string, NpcView>? npcViews,
        bool showNames)
    {
        const float nameScale = 0.45f;
        const int markerWidth = 22;
        const int markerHeight = 26;
        float maxDistSq = NpcNameMaxDistanceMeters * NpcNameMaxDistanceMeters;
        Vector3 playerPos = rpg.PlayerActor.Position;
        _drawnNpcIds.Clear();
        CollectMissionMarkerNpcs(rpg);

        for (int i = 0; i < rpg.Interactables.Count; i++)
        {
            var item = rpg.Interactables[i];
            string? npcId = item.Kind switch
            {
                "npc" => item.Id,
                "shop" => rpg.Data.Shops.TryGetValue(item.Id, out var shop) ? shop.NpcId : null,
                _ => null,
            };
            if (npcId is null || !_drawnNpcIds.Add(npcId) || !rpg.Data.Npcs.TryGetValue(npcId, out var npc))
                continue;

            float dx = item.Position.X - playerPos.X;
            float dz = item.Position.Z - playerPos.Z;
            if (dx * dx + dz * dz > maxDistSq)
                continue;

            float spriteHeight = npcViews is not null && npcViews.TryGetValue(item.Id, out var view)
                ? view.HeightMeters
                : 1.75f;
            Vector3 headWorld = item.Position + Vector3.Up * (spriteHeight + 0.35f);
            if (!camera.TryWorldToScreen(headWorld, viewport, out var screenPos))
                continue;

            Vector2 uiPos = display.ScreenToVirtual(new Point((int)screenPos.X, (int)screenPos.Y));
            if (uiPos.X < -120f || uiPos.X > display.UiWidth + 120f || uiPos.Y < -40f || uiPos.Y > display.UiHeight + 40f)
                continue;

            Vector2 labelPos = uiPos;
            if (showNames)
            {
                string label = npc.DisplayName;
                var size = _font.Measure(label, nameScale);
                labelPos = new Vector2(uiPos.X - size.X * 0.5f, uiPos.Y - size.Y - 4f);

                // Crisp dark outline so the golden name reads cleanly against sunlit foliage and night mist.
                var outline = new Color(10, 8, 5, 225);
                _font.Draw(sb, label, labelPos + new Vector2(-1f, 0f), outline, nameScale, shadow: false);
                _font.Draw(sb, label, labelPos + new Vector2(1f, 0f), outline, nameScale, shadow: false);
                _font.Draw(sb, label, labelPos + new Vector2(0f, -1f), outline, nameScale, shadow: false);
                _font.Draw(sb, label, labelPos + new Vector2(0f, 1.5f), outline, nameScale, shadow: false);
                _font.Draw(sb, label, labelPos, NpcNameGold, nameScale, shadow: false);
            }

            if (_ui.TryGetHudArtPiece("marker_quest", out var marker))
            {
                bool hasMission = _markerNpcIds.Contains(npcId);
                Vector2 markerCenter = showNames
                    ? new Vector2(uiPos.X, labelPos.Y - markerHeight * 0.5f - 3f)
                    : new Vector2(uiPos.X, uiPos.Y - markerHeight * 0.5f - 4f);
                var markerRect = new Rectangle(
                    (int)MathF.Round(markerCenter.X - markerWidth * 0.5f),
                    (int)MathF.Round(markerCenter.Y - markerHeight * 0.5f),
                    markerWidth,
                    markerHeight);

                if (hasMission)
                    sb.Draw(_ui.Glow, new Rectangle(markerRect.X - 5, markerRect.Y - 3, markerRect.Width + 10, markerRect.Height + 6), NpcNameGold * 0.48f);

                DrawHudPiece(sb, marker, markerRect, hasMission ? Color.White : new Color(150, 154, 148, 255));
            }
        }
    }

    /// <summary>
    /// NPCs that get the golden marker this frame (§8.25): givers of available missions, the active mission's giver,
    /// and the speakers of the active "talk" objective. One pass per frame instead of one query per NPC.
    /// </summary>
    private void CollectMissionMarkerNpcs(RpgSessionController rpg)
    {
        _markerNpcIds.Clear();
        var available = rpg.Missions.GetAvailableMissions();
        for (int i = 0; i < available.Count; i++)
        {
            if (available[i].GiverNpcId is { } giver)
                _markerNpcIds.Add(giver);
        }

        if (rpg.Missions.GetActiveMission() is not { } active)
            return;
        if (active.GiverNpcId is { } activeGiver)
            _markerNpcIds.Add(activeGiver);

        if (rpg.Missions.GetCurrentObjective(active.Id) is { ObjectiveType: "talk", TargetId: { } dialogueId } &&
            rpg.Data.Dialogues.TryGetValue(dialogueId, out var dialogue))
        {
            for (int i = 0; i < dialogue.Lines.Count; i++)
            {
                if (dialogue.Lines[i].SpeakerNpcId is { } speaker)
                    _markerNpcIds.Add(speaker);
            }
        }
    }

    private void DrawPillBadge(SpriteBatch sb, Rectangle r, Color bg, Color border)
    {
        sb.Draw(_pixel, new Rectangle(r.X + 2, r.Y, r.Width - 4, r.Height), bg);
        sb.Draw(_pixel, new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 4), bg);
        sb.Draw(_pixel, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), bg);

        sb.Draw(_pixel, new Rectangle(r.X + 3, r.Y, r.Width - 6, 1), border);
        sb.Draw(_pixel, new Rectangle(r.X + 3, r.Bottom - 1, r.Width - 6, 1), border);
        sb.Draw(_pixel, new Rectangle(r.X, r.Y + 3, 1, r.Height - 6), border);
        sb.Draw(_pixel, new Rectangle(r.Right - 1, r.Y + 3, 1, r.Height - 6), border);

        sb.Draw(_pixel, new Rectangle(r.X + 1, r.Y + 1, 2, 1), border);
        sb.Draw(_pixel, new Rectangle(r.X + 1, r.Y + 2, 1, 1), border);
        sb.Draw(_pixel, new Rectangle(r.Right - 3, r.Y + 1, 2, 1), border);
        sb.Draw(_pixel, new Rectangle(r.Right - 2, r.Y + 2, 1, 1), border);
        sb.Draw(_pixel, new Rectangle(r.X + 1, r.Bottom - 2, 2, 1), border);
        sb.Draw(_pixel, new Rectangle(r.X + 1, r.Bottom - 3, 1, 1), border);
        sb.Draw(_pixel, new Rectangle(r.Right - 3, r.Bottom - 2, 2, 1), border);
        sb.Draw(_pixel, new Rectangle(r.Right - 2, r.Bottom - 3, 1, 1), border);
    }

    /// <summary>
    /// Compact top-left status badges below the Target Frame: stealth concealment/awareness and active escort vitality.
    /// </summary>
    private void DrawStatusBadges(SpriteBatch sb, RpgSessionController rpg, int startY)
    {
        int y = startY;

        if (rpg.IsConcealedByCover)
        {
            DrawMiniBadge(sb, 18, y, _text.Get("ui.hud.stealth_hidden"), new Color(116, 224, 134));
            y += 28;
        }
        else if (rpg.PlayerIsInvisible)
        {
            DrawMiniBadge(sb, 18, y, _text.Get("ui.hud.stealth_invisible"), new Color(138, 246, 208));
            y += 28;
        }
        else if (rpg.HighestEnemyAwareness > 0.05f && rpg.HighestEnemyAwareness < 1f)
        {
            int pct = (int)MathF.Round(rpg.HighestEnemyAwareness * 100f);
            DrawMiniBadge(sb, 18, y, _numbers.Template("ui.stat.value_label", _text.Get("ui.hud.stealth_alert"), _numbers.Percent(pct)), new Color(246, 196, 86));
            y += 28;
        }

        if (rpg.ActiveEscort is { IsFollowing: true, Actor.Health: { IsAlive: true } hp })
        {
            int pct = (int)MathF.Round(hp.Current / MathF.Max(1f, hp.Max) * 100f);
            DrawMiniBadge(sb, 18, y, _numbers.Template("ui.stat.label_value", _text.Get("ui.hud.escort_following"), _numbers.Percent(pct)), new Color(128, 232, 152));
            y += 28;
        }

        DrawBrokenGearIndicator(sb, rpg, 18, y);
    }

    /// <summary>
    /// Displays a broken-item icon badge on the HUD whenever any equipped or bagged equipment has 0 durability.
    /// Equipped items take priority for the displayed icon.
    /// </summary>
    private void DrawBrokenGearIndicator(SpriteBatch sb, RpgSessionController rpg, int x, int y)
    {
        int brokenCount = 0;
        Core.Definitions.ItemDefinition? representative = null;

        foreach (var (_, stack) in rpg.Equipment.EquippedItems)
        {
            if (rpg.Data.Items.TryGetValue(stack.ItemId, out var def)
                && def.MaxDurability > 0
                && stack.CurrentDurability <= 0)
            {
                representative ??= def;
                brokenCount++;
            }
        }

        for (int i = 0; i < rpg.Bag.Capacity; i++)
        {
            var stack = rpg.Bag.GetSlot(i);
            if (stack is not null
                && rpg.Data.Items.TryGetValue(stack.ItemId, out var def)
                && def.MaxDurability > 0
                && stack.CurrentDurability <= 0)
            {
                representative ??= def;
                brokenCount++;
            }
        }

        if (brokenCount == 0 || representative is null)
            return;

        string label = brokenCount == 1
            ? _text.Get("ui.hud.broken_item_one")
            : _numbers.Template("ui.hud.broken_item_many", brokenCount);

        var textSize = _font.Measure(label, 0.42f);
        const int iconBoxSize = 32;
        const int h = 36;
        int w = Math.Max(168, iconBoxSize + 18 + (int)MathF.Ceiling(textSize.X) + 12);
        Color crimson = new(238, 76, 76);

        var badgeRect = new Rectangle(x, y, w, h);
        sb.Draw(_pixel, badgeRect, new Color(24, 10, 10, 218));
        sb.Draw(_pixel, new Rectangle(x, y, 3, h), crimson);
        DrawRectOutline(sb, badgeRect, 1f, new Color(188, 56, 56, 220));

        var iconBox = new Rectangle(x + 6, y + 2, iconBoxSize, iconBoxSize);
        sb.Draw(_pixel, iconBox, new Color(36, 14, 14, 235));
        DrawRectOutline(sb, iconBox, 1f, crimson);
        DrawItemIcon(sb, representative, broken: true, new Rectangle(iconBox.X + 2, iconBox.Y + 2, iconBoxSize - 4, iconBoxSize - 4), Color.White);

        // Compact "!" warning pip on top-right of the icon box.
        var pip = new Rectangle(iconBox.Right - 10, iconBox.Y - 1, 11, 12);
        sb.Draw(_pixel, pip, crimson);
        _font.Draw(sb, "!", new Vector2(pip.X + 3, pip.Y - 1), Color.White, 0.34f, shadow: false);

        _font.Draw(sb, label, new Vector2(iconBox.Right + 10, y + (h - textSize.Y) * 0.5f - 1f),
            new Color(255, 148, 138), 0.42f, shadow: true);
    }

    private void DrawMiniBadge(SpriteBatch sb, int x, int y, string text, Color accent)
    {
        var m = _font.Measure(text, 0.42f);
        int w = Math.Max(140, (int)MathF.Ceiling(m.X) + 22);
        sb.Draw(_pixel, new Rectangle(x, y, w, 24), new Color(10, 14, 12, 185));
        sb.Draw(_pixel, new Rectangle(x, y, 3, 24), accent);
        _font.Draw(sb, text, new Vector2(x + 10, y + 4), accent, 0.42f);
    }

    /// <summary>
    /// The story quest trail, right-aligned directly below the minimap matching the mockup:
    /// bold mission title, active objective step with golden diamond bullet.
    /// </summary>
    private void DrawObjectives(SpriteBatch sb, RpgSessionController rpg, float uiWidth)
    {
        var (trackedMission, objective, _) = rpg.GetTrackedMissionForHud();
        if (trackedMission is null)
            return;

        float right = uiWidth - 29f;
        float topY = 187f;

        // Title: "O Chamado da Clareira"
        string title = trackedMission.DisplayName;
        var titleSize = _font.Measure(title, 0.44f);
        _font.Draw(sb, title, new Vector2(right - titleSize.X, topY), AmazoniaUiTheme.AmberBright, 0.44f, shadow: true);

        // Active objective: "Ouvir o Ancião Kauê  ◆"
        if (objective is not null)
        {
            float objY = 199f;
            string objText = objective.DisplayText;
            var objSize = _font.Measure(objText, 0.40f);
            float textX = right - objSize.X - 16f;
            _font.Draw(sb, objText, new Vector2(textX, objY), new Color(230, 225, 215), 0.40f, shadow: true);
            _ui.DrawStatDiamond(sb, (int)right - 4, (int)objY + 5, AmazoniaUiTheme.AmberBright);
        }
    }

    private void DrawMinimap(SpriteBatch sb, RpgSessionController rpg, TimeOfDay timeOfDay, SeasonCycle? season, float uiWidth)
    {
        const float scale = 2.9f;
        int x = (int)uiWidth - MinimapDiameter - MinimapMargin;
        int y = MinimapTop;
        var canvas = new Rectangle(x, y, MinimapDiameter, MinimapDiameter);
        Vector2 center = new(x + (MinimapDiameter * 0.5f), y + (MinimapDiameter * 0.5f));
        Vector3 p = rpg.PlayerActor.Position;

        Texture2D? sheet = _cartographer?.TryGetSheet();
        if (sheet is not null && _cartographer is not null)
        {
            // Blit the slice of the baked terrain sheet centred on the player. The sheet carries a
            // margin past the playable square, so this rectangle stays inside the texture wherever
            // the player stands and the map never samples out of bounds.
            float halfViewMetres = MinimapDiameter * 0.5f / scale;
            int halfTexels = (int)MathF.Round(halfViewMetres * _cartographer.PixelsPerMetre);
            Vector2 centerTexel = _cartographer.ToTexel(p.X, p.Z);
            DrawDiscClipped(
                sb,
                sheet,
                canvas,
                new Rectangle((int)centerTexel.X - halfTexels, (int)centerTexel.Y - halfTexels, halfTexels * 2, halfTexels * 2),
                Color.White);
        }
        else
        {
            // Still baking, or the bake failed. A dark disc is the honest stand-in.
            DrawDiscClipped(sb, _pixel, canvas, new Rectangle(0, 0, 1, 1), new Color(16, 21, 17, 235));
        }

        // The contour, and nothing more: the map is already cut to its disc, so the scene stays
        // visible right up to the edge. A carved border on a canvas this small, or the dark halo
        // this replaces, spends more pixels on itself than on the map.
        int rim = (int)(MinimapDiameter * UiProceduralFactory.MapRimDrawScale);
        sb.Draw(_ui.MapRim, new Rectangle((int)center.X - (rim / 2), (int)center.Y - (rim / 2), rim, rim), Color.White);

        float mapRadius = (MinimapDiameter * 0.5f) - 5f;

        foreach (var item in rpg.Interactables)
        {
            Vector2 at = center + new Vector2((item.Position.X - p.X) * scale, (item.Position.Z - p.Z) * scale);
            DrawMapBlip(sb, at, center, mapRadius, 3, item.PlaceholderColor);
        }

        foreach (var e in rpg.Enemies)
        {
            if (e.Actor.Health is not { IsAlive: true })
                continue;

            Vector2 at = center + new Vector2((e.Actor.Position.X - p.X) * scale, (e.Actor.Position.Z - p.Z) * scale);
            DrawMapBlip(sb, at, center, mapRadius, 3, new Color(224, 58, 58));
        }

        // Story objective direction/location marker on the minimap (clamped to rim when distant).
        var (_, trackedObj, _) = rpg.GetTrackedMissionForHud();
        if (trackedObj is not null && FindObjectiveMarker(rpg.Layout, trackedObj.Id) is { } objMarker)
        {
            Vector2 delta = new((objMarker.Position.X - p.X) * scale, (objMarker.Position.Y - p.Z) * scale);
            float dist = delta.Length();
            float clampRadius = mapRadius - 5f;
            Vector2 markerPos = dist > clampRadius && dist > 1e-3f
                ? center + delta * (clampRadius / dist)
                : center + delta;
            sb.Draw(_ui.Glow, new Rectangle((int)markerPos.X - 8, (int)markerPos.Y - 8, 16, 16), NpcNameGold * 0.65f);
            _ui.DrawStatDiamond(sb, (int)markerPos.X, (int)markerPos.Y, NpcNameGold);
        }

        DrawPlayerArrow(sb, center, rpg.PlayerActor.YawRadians);

        // North only. The map never rotates, so the other three cardinals were clutter.
        var northMeasure = _font.Measure(_text.Get("ui.compass.n"), 0.38f);
        _font.Draw(sb, _text.Get("ui.compass.n"), new Vector2(center.X - (northMeasure.X * 0.5f), y + 6f),
            AmazoniaUiTheme.AmberBright * 0.95f, 0.38f);

        // Clock above the disc, right-aligned to match minimap margin.
        string phaseKey = timeOfDay.CurrentPhase switch
        {
            DayPhase.DeepNight => "ui.time.night",
            DayPhase.Dusk => "ui.time.dusk",
            _ => "ui.time.day",
        };
        string clock = _numbers.Template("ui.hud.clock", timeOfDay.FormattedTime, _text.Get(phaseKey));
        var clockMeasure = _font.Measure(clock, 0.42f);
        _font.Draw(sb, clock, new Vector2(uiWidth - 29f - clockMeasure.X, 14f), new Color(225, 215, 195, 240), 0.42f);

        if (season is not null)
            DrawSeasonTag(sb, season.Current, center.X, y + MinimapDiameter + 6);
    }

    /// <summary>Discreet season pill centred right under the minimap disc, above the objective tracker.</summary>
    private void DrawSeasonTag(SpriteBatch sb, Season current, float centerX, int topY)
    {
        string label = _text.Get(SeasonNameKey(current));
        const float textScale = 0.38f;
        const int iconSize = 14;
        const int pillH = 22;
        var tm = _font.Measure(label, textScale);
        int pillW = Math.Max(78, (int)MathF.Ceiling(tm.X) + iconSize + 22);
        var rect = new Rectangle((int)MathF.Round(centerX - pillW * 0.5f), topY, pillW, pillH);

        Color accent = SeasonAccentColor(current);
        DrawPillBadge(sb, rect, new Color(12, 14, 12, 195), accent * 0.65f);
        _ui.DrawIcon(sb, SeasonIconKey(current), new Rectangle(rect.X + 7, rect.Y + (pillH - iconSize) / 2, iconSize, iconSize), Color.White);
        _font.Draw(sb, label, new Vector2(rect.X + 7 + iconSize + 5, rect.Y + (pillH - tm.Y) * 0.5f - 1f), Color.Lerp(AmazoniaUiTheme.TextPrimary, accent, 0.35f), textScale);
    }

    private static string SeasonIconKey(Season season) => season switch
    {
        Season.Cheia => "season_cheia",
        Season.Vazante => "season_vazante",
        Season.Estio => "season_estio",
        Season.Tormenta => "season_tormenta",
        _ => "seasons",
    };

    private static string SeasonNameKey(Season season) => season switch
    {
        Season.Cheia => "ui.season.cheia",
        Season.Vazante => "ui.season.vazante",
        Season.Estio => "ui.season.estio",
        Season.Tormenta => "ui.season.tormenta",
        _ => "ui.season.cheia",
    };

    private static Color SeasonAccentColor(Season season) => season switch
    {
        Season.Cheia => new Color(98, 202, 236),
        Season.Vazante => new Color(196, 162, 102),
        Season.Estio => new Color(242, 188, 86),
        Season.Tormenta => new Color(154, 182, 224),
        _ => AmazoniaUiTheme.AmberBright,
    };

    /// <summary>
    /// Draws a texture into <paramref name="dest"/> cut to the disc inscribed in it, one scanline
    /// at a time, so the minimap needs no opaque surround to hide the corners of a square blit.
    /// Each row samples the chord of the circle at that height and takes the matching slice of
    /// <paramref name="source"/>, which keeps the mapping from source to screen exact.
    /// </summary>
    private static void DrawDiscClipped(SpriteBatch sb, Texture2D texture, Rectangle dest, Rectangle source, Color tint)
    {
        float radius = dest.Width * 0.5f;
        float centerX = dest.X + radius;
        float centerY = dest.Y + (dest.Height * 0.5f);
        float sourcePerPixelX = (float)source.Width / dest.Width;
        float sourcePerPixelY = (float)source.Height / dest.Height;

        for (int row = 0; row < dest.Height; row++)
        {
            float dy = dest.Y + row + 0.5f - centerY;
            float halfChord = (radius * radius) - (dy * dy);
            if (halfChord <= 0f)
                continue;

            halfChord = MathF.Sqrt(halfChord);
            int left = (int)MathF.Round(centerX - halfChord);
            int width = (int)MathF.Round(centerX + halfChord) - left;
            if (width <= 0)
                continue;

            var sourceRow = new Rectangle(
                source.X + (int)((left - dest.X) * sourcePerPixelX),
                source.Y + (int)(row * sourcePerPixelY),
                Math.Max(1, (int)MathF.Round(width * sourcePerPixelX)),
                Math.Max(1, (int)MathF.Ceiling(sourcePerPixelY)));

            sb.Draw(texture, new Rectangle(left, dest.Y + row, width, 1), sourceRow, tint);
        }
    }

    /// <summary>
    /// The player, as a chevron pointing where the character faces. Drawn dark and oversized first
    /// so it keeps an outline against whatever terrain is under it.
    /// </summary>
    private void DrawPlayerArrow(SpriteBatch sb, Vector2 center, float yawRadians)
    {
        // World forward is (sin yaw, cos yaw) and +Z draws down the screen; the texture's chevron
        // points up, and SpriteBatch turns it clockwise, which lands on pi - yaw.
        float rotation = MathHelper.Pi - yawRadians;
        var origin = new Vector2(_ui.FacingArrow.Width * 0.5f, _ui.FacingArrow.Height * 0.5f);

        sb.Draw(_ui.FacingArrow, center, null, new Color(8, 12, 8, 240), rotation, origin, 0.95f, SpriteEffects.None, 0f);
        sb.Draw(_ui.FacingArrow, center, null, Color.White, rotation, origin, 0.70f, SpriteEffects.None, 0f);
    }

    /// <summary>
    /// Draws one minimap marker with a dark rim, clipped to the map's disc. The rim is not
    /// decoration: the canvas is live terrain now, and without it a green marker on canopy green
    /// is invisible.
    /// </summary>
    private void DrawMapBlip(SpriteBatch sb, Vector2 at, Vector2 mapCenter, float mapRadius, int radius, Color fill)
    {
        if (radius < 1 || Vector2.Distance(at, mapCenter) > mapRadius - radius)
            return;

        int rim = radius + 1;
        sb.Draw(_pixel, new Rectangle((int)at.X - rim, (int)at.Y - rim, rim * 2, rim * 2), new Color(10, 13, 9, 215));
        sb.Draw(_pixel, new Rectangle((int)at.X - radius, (int)at.Y - radius, radius * 2, radius * 2), fill);
    }

    /// <summary>Placed marker of objective <paramref name="objectiveId"/>, or null (no closure, no LINQ: drawn every frame).</summary>
    private static ObjectiveMarkerPlacement? FindObjectiveMarker(WorldLayout layout, string objectiveId)
    {
        var markers = layout.ObjectiveMarkers;
        for (int i = 0; i < markers.Count; i++)
        {
            if (string.Equals(markers[i].ObjectiveId, objectiveId, StringComparison.Ordinal))
                return markers[i];
        }
        return null;
    }
}
