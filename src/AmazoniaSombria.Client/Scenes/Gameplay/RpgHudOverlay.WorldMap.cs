using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// Mapa da Mata-Mãe (Tab). Everything on it comes from data: the chart is painted from the Tiled
/// <see cref="WorldLayout"/> (<see cref="WorldMapImage"/>), regions, borders, Root Seals, campfires and objective
/// markers are the layout's own placements, and names and descriptions come from the zones table. Region borders are
/// computed once (<see cref="MapBorders"/>) and stroked identically everywhere; every edge is snapped through the same
/// chart transform, so neighbouring regions meet without seams or gaps.
/// </summary>
public sealed partial class RpgHudOverlay
{
    private static readonly Color MapBorderShadow = new(14, 12, 8);
    private static readonly Color MapBorderLine = new(150, 120, 66);
    private static readonly Color MapLabelInk = new(234, 224, 198);
    private static readonly Color MapLabelSealed = new(150, 150, 140);
    private static readonly Color MapCampfire = new(238, 142, 44);
    private static readonly Color MapSealRoot = new(122, 38, 28);
    private static readonly Color MapBridge = new(204, 164, 98);
    private static readonly Color RadarTotem = new(78, 186, 162);
    private static readonly Color RadarThreat = new(220, 68, 64);

    private ZoneDefinition[] _mapZones = [];
    private GameDataSet? _mapZonesSource;
    private IReadOnlyList<MapBorderSegment> _mapBorders = [];
    private WorldLayout? _mapBordersSource;

    /// <summary>Zones in unlock order (inspection order of the map), cached per content set.</summary>
    private ZoneDefinition[] MapZones(RpgSessionController rpg)
    {
        if (!ReferenceEquals(_mapZonesSource, rpg.Data))
        {
            _mapZonesSource = rpg.Data;
            _mapZones = rpg.Data.Zones.Values.OrderBy(z => z.UnlockOrder).ToArray();
        }
        return _mapZones;
    }

    /// <summary>Region border runs of the loaded world, cached per layout.</summary>
    private IReadOnlyList<MapBorderSegment> MapBorderSegments(WorldLayout layout)
    {
        if (!ReferenceEquals(_mapBordersSource, layout))
        {
            _mapBordersSource = layout;
            _mapBorders = MapBorders.Compute(layout.Regions);
        }
        return _mapBorders;
    }

    private static int IndexOfZone(ZoneDefinition[] zones, string? zoneId)
    {
        for (int i = 0; i < zones.Length; i++)
        {
            if (string.Equals(zones[i].Id, zoneId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>Zone index of the region under the cursor (canvas coordinates), or -1.</summary>
    private int HitTestMapZone(RpgSessionController rpg, ZoneDefinition[] zones, Point canvasPoint)
    {
        var chart = WorldMapScreenLayout.Chart(rpg.Layout.Width, rpg.Layout.Depth);
        if (!chart.TryToWorld(canvasPoint, out var world))
            return -1;
        return IndexOfZone(zones, rpg.Regions.ZoneAt(world.X, world.Y));
    }

    private bool HandleWorldMapInput(RpgSessionController rpg, in InputFrame input, WorldMapScreenLayout map, Point mouse, bool clicked)
    {
        var canvasMouse = map.ToCanvas(mouse);
        if (clicked && WorldMapScreenLayout.SeasonsButton.Contains(canvasMouse))
        {
            _worldMapSeasonsOpen = !_worldMapSeasonsOpen;
            _events.Publish(new UiFeedback(_worldMapSeasonsOpen ? UiSound.Click : UiSound.Back));
            return true;
        }

        if (_worldMapSeasonsOpen)
            return true;

        var zones = MapZones(rpg);
        int zoneCount = zones.Length;
        if (zoneCount == 0)
            return true;

        int inspectedIndex = Math.Clamp(rpg.ModalSelectionIndex, 0, zoneCount - 1);
        if (clicked && WorldMapScreenLayout.TravelButton.Contains(canvasMouse))
        {
            rpg.TryPerformAshRite(zones[inspectedIndex].Id);
            return true;
        }

        int hitZone = HitTestMapZone(rpg, zones, canvasMouse);
        if (hitZone >= 0 && clicked)
        {
            if (hitZone == inspectedIndex && rpg.CanPerformAshRiteToZone(zones[hitZone].Id))
            {
                rpg.TryPerformAshRite(zones[hitZone].Id);
                return true;
            }
            rpg.ModalSelectionIndex = hitZone;
            _events.Publish(new UiFeedback(UiSound.Click));
            return true;
        }

        // Enter travels (never Space, V52); the fixed UI keys (W/A/S/D and the arrows, V26) step through the regions.
        if (input.IsPressed(GameAction.Confirm))
        {
            rpg.TryPerformAshRite(zones[inspectedIndex].Id);
        }
        else if (input.IsPressed(GameAction.NavigateRight) || input.IsPressed(GameAction.NavigateUp))
        {
            rpg.ModalSelectionIndex = (inspectedIndex + 1) % zoneCount;
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateLeft) || input.IsPressed(GameAction.NavigateDown))
        {
            rpg.ModalSelectionIndex = (inspectedIndex - 1 + zoneCount) % zoneCount;
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        return true;
    }

    private CursorState GetWorldMapCursor(RpgSessionController rpg, WorldMapScreenLayout map, Point mouse)
    {
        var canvasMouse = map.ToCanvas(mouse);
        if (WorldMapScreenLayout.SeasonsButton.Contains(canvasMouse))
            return CursorState.Hover;

        if (_worldMapSeasonsOpen)
            return CursorState.Default;

        var zones = MapZones(rpg);
        if (zones.Length == 0)
            return CursorState.Default;

        if (WorldMapScreenLayout.TravelButton.Contains(canvasMouse))
        {
            int inspected = Math.Clamp(rpg.ModalSelectionIndex, 0, zones.Length - 1);
            return rpg.CanPerformAshRiteToZone(zones[inspected].Id) ? CursorState.Hover : CursorState.Blocked;
        }

        int zone = HitTestMapZone(rpg, zones, canvasMouse);
        if (zone < 0)
            return CursorState.Default;
        return rpg.RootSeals.IsZoneUnlocked(zones[zone].Id) ? CursorState.Hover : CursorState.Blocked;
    }

    /// <summary>
    /// Full-screen world map: the backdrop covers the whole viewport, then the 1280×720 canvas is drawn centred
    /// (translated by <see cref="WorldMapScreenLayout.CanvasOffset"/>) with the chart, region card, radar and hints.
    /// </summary>
    private void DrawWorldMapModal(SpriteBatch sb, RpgSessionController rpg, WorldMapScreenLayout map, Point virtualCursor, SeasonCycle? season)
    {
        var viewport = map.Viewport;
        sb.Draw(_pixel, viewport.Bounds, new Color(5, 7, 5, 238));
        sb.Draw(_ui.Vignette, viewport.Bounds, Color.White);

        sb.End();
        var canvasTransform = Matrix.CreateTranslation(map.CanvasOffset.X, map.CanvasOffset.Y, 0f) * _uiTransform;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, canvasTransform);

        var mouse = map.ToCanvas(virtualCursor);

        // Frame and title.
        var frame = WorldMapScreenLayout.Frame;
        _ui.DrawCarvedPanel(sb, frame, warmBorder: true, UiPanelSurface.Wood);
        string title = _text.Get(_worldMapSeasonsOpen ? "ui.map.seasons.title" : "ui.panel.map");
        var titlePos = WorldMapScreenLayout.TitlePosition;
        _font.Draw(sb, title, titlePos + new Vector2(2, 2), new Color(20, 12, 6, 220), 0.95f, shadow: false);
        _font.Draw(sb, title, titlePos, new Color(238, 202, 136), 0.95f, shadow: false);
        DrawMapSeasonsButton(sb, season, WorldMapScreenLayout.SeasonsButton.Contains(mouse));
        _ui.DrawDivider(sb, (int)titlePos.X, WorldMapScreenLayout.DividerY,
            _worldMapSeasonsOpen ? frame.Width - 60 : WorldMapScreenLayout.ChartArea.Width,
            AmazoniaUiTheme.AmberFillet);

        if (_worldMapSeasonsOpen)
        {
            DrawWorldMapSeasonsScreen(sb, season);
        }
        else
        {
            var zones = MapZones(rpg);
            int inspectedIndex = zones.Length > 0 ? Math.Clamp(rpg.ModalSelectionIndex, 0, zones.Length - 1) : -1;
            ZoneDefinition? inspected = inspectedIndex >= 0 ? zones[inspectedIndex] : null;
            float pulse = 0.5f + 0.5f * MathF.Sin((float)rpg.PlayedSeconds * 3.5f);

            var chart = WorldMapScreenLayout.Chart(rpg.Layout.Width, rpg.Layout.Depth);
            DrawWorldChart(sb, rpg, chart, zones, inspected, pulse);
            DrawMapRegionCard(sb, rpg, inspected, mouse);
            DrawMapRadarCard(sb, rpg);
            DrawMapFooter(sb);
        }

        sb.End();
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, _uiTransform);
    }

    private void DrawMapSeasonsButton(SpriteBatch sb, SeasonCycle? season, bool hovered)
    {
        var btn = WorldMapScreenLayout.SeasonsButton;
        _ui.DrawButtonFrame(sb, btn, hovered);
        _ui.DrawRectBorder(sb, btn, 1, hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet * 0.75f);

        if (_worldMapSeasonsOpen)
        {
            string label = _text.Get("ui.map.seasons.back_button");
            var lm = _font.Measure(label, 0.48f);
            _font.Draw(sb, label, new Vector2(btn.Center.X - lm.X * 0.5f, btn.Center.Y - lm.Y * 0.5f - 1f),
                hovered ? Color.White : AmazoniaUiTheme.AmberBright, 0.48f);
            return;
        }

        string text = season is not null
            ? _numbers.Template("ui.map.seasons.button", _text.Get(SeasonNameKey(season.Current)))
            : _text.Get("ui.map.seasons.button_short");
        const int iconSize = 18;
        var tm = _font.Measure(text, 0.46f);
        int totalW = iconSize + 8 + (int)MathF.Ceiling(tm.X);
        int startX = btn.Center.X - totalW / 2;
        string iconKey = season is not null ? SeasonIconKey(season.Current) : "seasons";
        _ui.DrawIcon(sb, iconKey, new Rectangle(startX, btn.Center.Y - iconSize / 2, iconSize, iconSize), Color.White);
        _font.Draw(sb, text, new Vector2(startX + iconSize + 8, btn.Center.Y - tm.Y * 0.5f - 1f),
            hovered ? Color.White : AmazoniaUiTheme.AmberBright, 0.46f);
    }

    private static readonly (Season Season, string SubtitleKey, string BodyKey)[] SeasonGuideCards =
    [
        (Season.Cheia, "ui.map.seasons.cheia_subtitle", "ui.map.seasons.cheia_body"),
        (Season.Vazante, "ui.map.seasons.vazante_subtitle", "ui.map.seasons.vazante_body"),
        (Season.Estio, "ui.map.seasons.estio_subtitle", "ui.map.seasons.estio_body"),
        (Season.Tormenta, "ui.map.seasons.tormenta_subtitle", "ui.map.seasons.tormenta_body"),
    ];

    /// <summary>Seasons explanation sub-screen following the 2×2 card + bottom strip pattern of the Totem guide.</summary>
    private void DrawWorldMapSeasonsScreen(SpriteBatch sb, SeasonCycle? season)
    {
        for (int i = 0; i < SeasonGuideCards.Length; i++)
        {
            var (s, subtitleKey, bodyKey) = SeasonGuideCards[i];
            var card = WorldMapScreenLayout.SeasonCard(i);
            Color accent = SeasonAccentColor(s);
            bool isCurrent = season is not null && season.Current == s;

            _ui.DrawSlotFrame(sb, card, selected: isCurrent, accent * (isCurrent ? 0.95f : 0.72f), recessed: true);
            sb.Draw(_pixel, new Rectangle(card.X + 2, card.Y + 2, card.Width - 4, 3), accent * (isCurrent ? 1f : 0.78f));

            _ui.DrawIcon(sb, SeasonIconKey(s), new Rectangle(card.X + 16, card.Y + 16, 32, 32), Color.White);
            string title = _text.Get(SeasonNameKey(s));
            _font.Draw(sb, title, new Vector2(card.X + 58, card.Y + 14), AmazoniaUiTheme.AmberBright, 0.62f);
            _font.Draw(sb, _text.Get(subtitleKey), new Vector2(card.X + 58, card.Y + 38), accent, 0.40f);

            if (isCurrent)
            {
                string badge = _text.Get("ui.map.seasons.current_badge");
                var bm = _font.Measure(badge, 0.38f);
                var pill = new Rectangle(card.Right - (int)bm.X - 34, card.Y + 16, (int)bm.X + 20, 22);
                sb.Draw(_pixel, pill, accent * 0.22f);
                _ui.DrawRectBorder(sb, pill, 1, accent * 0.90f);
                _font.Draw(sb, badge, new Vector2(pill.X + 10, pill.Y + 3), accent, 0.38f);
            }

            _ui.DrawDivider(sb, card.X + 16, card.Y + 62, card.Width - 32, accent * 0.55f);
            DrawWrappedText(sb, _text.Get(bodyKey), card.X + 18, card.Y + 74, card.Width - 36, AmazoniaUiTheme.TextPrimary, 0.44f);
        }

        var strip = WorldMapScreenLayout.SeasonCycleStrip;
        _ui.DrawSlotFrame(sb, strip, selected: false, AmazoniaUiTheme.AmberFillet * 0.65f, recessed: true);
        _font.Draw(sb, _text.Get("ui.map.seasons.cycle_title"), new Vector2(strip.X + 18, strip.Y + 10), AmazoniaUiTheme.AmberBright, 0.48f);

        if (season is not null)
        {
            string trend = _text.Get(season.WaterIsRising ? "ui.map.seasons.water_rising" : "ui.map.seasons.water_falling");
            var tm = _font.Measure(trend, 0.42f);
            Color trendCol = season.WaterIsRising ? SeasonAccentColor(Season.Cheia) : SeasonAccentColor(Season.Vazante);
            _font.Draw(sb, trend, new Vector2(strip.Right - tm.X - 18, strip.Y + 12), trendCol, 0.42f);
        }

        // Cycle chips: Cheia -> Vazante -> Estio -> Tormenta
        int chipY = strip.Y + 38;
        int chipH = 26;
        int chipX = strip.X + 18;
        for (int i = 0; i < SeasonGuideCards.Length; i++)
        {
            var s = SeasonGuideCards[i].Season;
            bool active = season is not null && season.Current == s;
            Color accent = SeasonAccentColor(s);
            string name = _text.Get(SeasonNameKey(s));
            var nm = _font.Measure(name, 0.40f);
            int chipW = (int)nm.X + 42;
            var chip = new Rectangle(chipX, chipY, chipW, chipH);
            sb.Draw(_pixel, chip, active ? accent * 0.24f : new Color(18, 22, 18, 200));
            _ui.DrawRectBorder(sb, chip, 1, active ? accent : AmazoniaUiTheme.AmberFillet * 0.40f);
            _ui.DrawIcon(sb, SeasonIconKey(s), new Rectangle(chip.X + 6, chip.Y + 5, 16, 16), Color.White);
            _font.Draw(sb, name, new Vector2(chip.X + 28, chip.Y + 4), active ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, 0.40f);
            chipX = chip.Right + 10;
            if (i < SeasonGuideCards.Length - 1)
            {
                _font.Draw(sb, "->", new Vector2(chipX, chipY + 4), AmazoniaUiTheme.AmberFillet * 0.85f, 0.40f);
                chipX += 24;
            }
        }

        _font.Draw(sb, Truncate(_text.Get("ui.map.seasons.cycle_note"), strip.Width - 36, 0.40f),
            new Vector2(strip.X + 18, strip.Y + 72), AmazoniaUiTheme.TextSubtle, 0.40f);

        var origin = WorldMapScreenLayout.FooterOrigin;
        int fx = DrawFooterHint(sb, origin.X, origin.Y, _keys.For(GameAction.Cancel), _text.Get("ui.map.seasons.hint_back"));
        DrawFooterHint(sb, fx, origin.Y, _keys.For(GameAction.ToggleMap), _text.Get("ui.map.hint.close"));
    }

    private void DrawWorldChart(SpriteBatch sb, RpgSessionController rpg, MapChart chart, ZoneDefinition[] zones, ZoneDefinition? inspected, float pulse)
    {
        var layout = rpg.Layout;
        var area = chart.Area;

        // Recessed bezel around the chart, in the HUD's carved-wood and amber-fillet language.
        var bezel = area;
        bezel.Inflate(7, 7);
        sb.Draw(_pixel, new Rectangle(bezel.X + 3, bezel.Y + 4, bezel.Width, bezel.Height), new Color(0, 0, 0, 120));
        sb.Draw(_pixel, bezel, new Color(12, 14, 10));
        _ui.DrawRectBorder(sb, bezel, 2, AmazoniaUiTheme.BarkBorderDark);
        _ui.DrawRectBorder(sb, new Rectangle(bezel.X + 3, bezel.Y + 3, bezel.Width - 6, bezel.Height - 6), 1, AmazoniaUiTheme.AmberFillet * 0.6f);

        // 1. Ground: each region from the colour chart when open, from the hatched grey twin when sealed.
        foreach (var region in layout.Regions)
        {
            var dest = chart.ToScreen(region.Bounds);
            bool open = rpg.RootSeals.IsZoneUnlocked(region.ZoneId);
            if (WorldMap is { } image)
            {
                var src = new Rectangle(
                    (int)MathF.Round(region.Bounds.X), (int)MathF.Round(region.Bounds.Z),
                    (int)MathF.Round(region.Bounds.Width), (int)MathF.Round(region.Bounds.Depth));
                sb.Draw(open ? image.Color : image.Gray, dest, src, Color.White);
            }
            else
            {
                sb.Draw(_pixel, dest, open ? new Color(54, 64, 42) : new Color(46, 48, 46));
            }

            if (!open)
                sb.Draw(_pixel, dest, new Color(6, 8, 6) * 0.30f);
            else if (inspected is not null && string.Equals(region.ZoneId, inspected.Id, StringComparison.Ordinal))
                sb.Draw(_pixel, dest, AmazoniaUiTheme.AmberBright * (0.07f + 0.05f * pulse));
        }

        // 2. Borders: one stroke for every run, drawn once; opaque so junctions never double up.
        foreach (var segment in MapBorderSegments(layout))
            DrawMapBorderSegment(sb, chart, segment, 3, MapBorderShadow);
        foreach (var segment in MapBorderSegments(layout))
            DrawMapBorderSegment(sb, chart, segment, 1, MapBorderLine);

        // 3. Inspected region outline, on the same snapped edges as its fill.
        if (inspected is not null)
        {
            foreach (var region in layout.Regions)
            {
                if (!string.Equals(region.ZoneId, inspected.Id, StringComparison.Ordinal))
                    continue;
                var dest = chart.ToScreen(region.Bounds);
                var glow = dest;
                glow.Inflate(2, 2);
                _ui.DrawRectBorder(sb, glow, 2, AmazoniaUiTheme.AmberBright * (0.25f + 0.15f * pulse));
                _ui.DrawRectBorder(sb, dest, 2, AmazoniaUiTheme.AmberBright * (0.80f + 0.20f * pulse));
            }
        }

        // 4. Root Seals still closed: a thorn bar with a lock on the passage.
        foreach (var seal in layout.RootSeals)
        {
            if (rpg.RootSeals.IsZoneUnlocked(seal.ZoneId))
                continue;
            var r = chart.ToScreen(seal.Bounds);
            if (r.Width < 8) r.Inflate((8 - r.Width + 1) / 2, 0);
            if (r.Height < 8) r.Inflate(0, (8 - r.Height + 1) / 2);
            sb.Draw(_pixel, new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), new Color(10, 6, 4));
            sb.Draw(_pixel, r, MapSealRoot);
            _ui.DrawIcon(sb, "lock", new Rectangle(r.Center.X - 7, r.Center.Y - 7, 14, 14), new Color(236, 196, 160));
        }

        // 5. Fogueiras de Pedra in open land.
        foreach (var fire in layout.Campfires)
        {
            if (rpg.Regions.ZoneAt(fire.Position.X, fire.Position.Y) is not { } fireZone || !rpg.RootSeals.IsZoneUnlocked(fireZone))
                continue;
            var fp = chart.ToScreen(fire.Position.X, fire.Position.Y);
            sb.Draw(_ui.Glow, new Rectangle((int)fp.X - 9, (int)fp.Y - 9, 18, 18), MapCampfire * 0.70f);
            DrawMapMarker(sb, fp, 4, MapCampfire);
        }

        // 5b. River bridges (the vine-bridge props that TerrainField turns into walkable decks) in open land.
        foreach (var prop in layout.Props)
        {
            if (!string.Equals(prop.AssetId, TerrainField.BridgeAssetId, StringComparison.Ordinal) ||
                rpg.Regions.ZoneAt(prop.Position.X, prop.Position.Y) is not { } bridgeZone ||
                !rpg.RootSeals.IsZoneUnlocked(bridgeZone))
                continue;
            DrawMapMarker(sb, chart.ToScreen(prop.Position.X, prop.Position.Y), 3, MapBridge);
        }

        // 6. Current objective of the tracked mission.
        var (trackedMission, currentObjective, _) = rpg.GetTrackedMissionForHud();
        if (trackedMission is not null && currentObjective is not null && FindObjectiveMarker(layout, currentObjective.Id) is { } marker)
        {
            var op = chart.ToScreen(marker.Position.X, marker.Position.Y);
            int glow = 20 + (int)(pulse * 8);
            sb.Draw(_ui.Glow, new Rectangle((int)op.X - glow / 2, (int)op.Y - glow / 2, glow, glow), AmazoniaUiTheme.AmberBright * 0.85f);
            DrawEllipseOutline(sb, op, 7f + pulse * 2f, 7f + pulse * 2f, 16, 1.5f, AmazoniaUiTheme.AmberBright);
            _ui.DrawStatDiamond(sb, (int)op.X, (int)op.Y, AmazoniaUiTheme.AmberBright);
        }

        // 7. Region names (from the zones table), centred in the upper part of each region.
        foreach (var region in layout.Regions)
        {
            int zoneIndex = IndexOfZone(zones, region.ZoneId);
            if (zoneIndex < 0)
                continue;
            var zone = zones[zoneIndex];
            DrawMapRegionLabel(sb, chart.ToScreen(region.Bounds), zone.DisplayName,
                selected: inspected is not null && ReferenceEquals(zone, inspected),
                sealedZone: !rpg.RootSeals.IsZoneUnlocked(zone.Id));
        }

        // 8. The player, with a slow sonar ping so the eye finds it first.
        var pp = chart.ToScreen(rpg.PlayerActor.Position.X, rpg.PlayerActor.Position.Z);
        float cycle = (float)(rpg.PlayedSeconds % 1.5) / 1.5f;
        float ping = 6f + cycle * 18f;
        sb.Draw(_ui.Glow, new Rectangle((int)(pp.X - ping), (int)(pp.Y - ping), (int)(ping * 2), (int)(ping * 2)), Color.White * ((1f - cycle) * 0.55f));
        DrawMapMarker(sb, pp, 4, Color.White);
        DrawPlayerArrow(sb, pp, rpg.PlayerActor.YawRadians);

        // 9. North, top-right corner of the chart.
        string north = _text.Get("ui.compass.n");
        var nm = _font.Measure(north, 0.50f);
        var northAt = new Vector2(area.Right - 22, area.Y + 10);
        _ui.DrawLine(sb, northAt + new Vector2(0, 30), northAt + new Vector2(0, 16), 2f, AmazoniaUiTheme.AmberBright * 0.9f);
        _ui.DrawLine(sb, northAt + new Vector2(-4, 21), northAt + new Vector2(0, 15), 2f, AmazoniaUiTheme.AmberBright * 0.9f);
        _ui.DrawLine(sb, northAt + new Vector2(4, 21), northAt + new Vector2(0, 15), 2f, AmazoniaUiTheme.AmberBright * 0.9f);
        _font.Draw(sb, north, new Vector2(northAt.X - nm.X * 0.5f, northAt.Y - 6), AmazoniaUiTheme.AmberBright, 0.50f);
    }

    /// <summary>One border run as a filled bar of <paramref name="thickness"/>, extended by half a stroke at both ends so corners and T-junctions close.</summary>
    private void DrawMapBorderSegment(SpriteBatch sb, MapChart chart, MapBorderSegment segment, int thickness, Color color)
    {
        int half = thickness / 2;
        if (segment.Vertical)
        {
            int x = chart.ScreenX(segment.Fixed);
            int y0 = chart.ScreenY(segment.Start);
            int y1 = chart.ScreenY(segment.End);
            sb.Draw(_pixel, new Rectangle(x - half, y0 - half, thickness, y1 - y0 + thickness), color);
        }
        else
        {
            int y = chart.ScreenY(segment.Fixed);
            int x0 = chart.ScreenX(segment.Start);
            int x1 = chart.ScreenX(segment.End);
            sb.Draw(_pixel, new Rectangle(x0 - half, y - half, x1 - x0 + thickness, thickness), color);
        }
    }

    /// <summary>Square map pip with a dark rim (same language as the minimap and the legend).</summary>
    private void DrawMapMarker(SpriteBatch sb, Vector2 at, int radius, Color fill)
    {
        int x = (int)MathF.Round(at.X);
        int y = (int)MathF.Round(at.Y);
        sb.Draw(_pixel, new Rectangle(x - radius - 1, y - radius - 1, radius * 2 + 2, radius * 2 + 2), new Color(14, 14, 12, 240));
        sb.Draw(_pixel, new Rectangle(x - radius, y - radius, radius * 2, radius * 2), fill);
    }

    private void DrawMapRegionLabel(SpriteBatch sb, Rectangle region, string name, bool selected, bool sealedZone)
    {
        const float preferredScale = 0.52f;
        const int lockSize = 14;
        int room = region.Width - 20 - (sealedZone ? lockSize + 4 : 0);
        float scale = MathF.Max(0.38f, _layout.FitScale(name, preferredScale, room));
        var size = _font.Measure(name, scale);
        float totalWidth = size.X + (sealedZone ? lockSize + 4 : 0);
        float y = region.Y + MathF.Max(18f, region.Height * 0.15f) - size.Y * 0.5f;
        float x = region.Center.X - totalWidth * 0.5f;

        Color ink = selected ? AmazoniaUiTheme.AmberBright : sealedZone ? MapLabelSealed : MapLabelInk;
        if (sealedZone)
        {
            _ui.DrawIcon(sb, "lock", new Rectangle((int)x, (int)(y + size.Y * 0.5f - lockSize * 0.5f), lockSize, lockSize), MapLabelSealed);
            x += lockSize + 4;
        }

        var outline = new Color(8, 8, 6, 220);
        var pos = new Vector2(MathF.Round(x), MathF.Round(y));
        _font.Draw(sb, name, pos + new Vector2(-1, 0), outline, scale, shadow: false);
        _font.Draw(sb, name, pos + new Vector2(1, 0), outline, scale, shadow: false);
        _font.Draw(sb, name, pos + new Vector2(0, -1), outline, scale, shadow: false);
        _font.Draw(sb, name, pos + new Vector2(0, 1.5f), outline, scale, shadow: false);
        _font.Draw(sb, name, pos, ink, scale, shadow: false);
    }

    /// <summary>Right column, top: the inspected region (name, status, description, Fogueira) and the Rito das Cinzas button.</summary>
    private void DrawMapRegionCard(SpriteBatch sb, RpgSessionController rpg, ZoneDefinition? inspected, Point mouse)
    {
        var card = WorldMapScreenLayout.RegionCard;
        _ui.DrawSlotFrame(sb, card, selected: false, AmazoniaUiTheme.AmberFillet * 0.65f, recessed: true);
        if (inspected is null)
            return;

        bool isCurrent = string.Equals(inspected.Id, rpg.CurrentZoneId, StringComparison.Ordinal);
        bool open = rpg.RootSeals.IsZoneUnlocked(inspected.Id);
        bool canTravel = rpg.CanPerformAshRiteToZone(inspected.Id);

        int x = card.X + 18;
        int textX = x;
        if (!string.IsNullOrEmpty(inspected.ElementId))
        {
            _ui.DrawIcon(sb, inspected.ElementId, new Rectangle(x, card.Y + 14, 28, 28), open ? Color.White : Color.Gray * 0.6f);
            textX = x + 36;
        }
        float nameScale = MathF.Max(0.50f, _layout.FitScale(inspected.DisplayName, 0.70f, card.Right - 18 - textX));
        _font.Draw(sb, inspected.DisplayName, new Vector2(textX, card.Y + 14), AmazoniaUiTheme.AmberBright, nameScale);

        // Status pill: Você está aqui / Aberta / Selada por Raízes.
        string status = _text.Get(isCurrent ? "ui.map.current" : open ? "ui.map.unlocked" : "ui.map.sealed");
        Color statusColor = isCurrent ? AmazoniaUiTheme.AmberBright : open ? new Color(134, 196, 142) : new Color(206, 98, 88);
        var sm = _font.Measure(status, 0.40f);
        var pill = new Rectangle(x, card.Y + 50, (int)sm.X + 20, 22);
        sb.Draw(_pixel, pill, statusColor * 0.16f);
        _ui.DrawRectBorder(sb, pill, 1, statusColor * 0.85f);
        _font.Draw(sb, status, new Vector2(pill.X + 10, pill.Y + 3), statusColor, 0.40f);

        _ui.DrawDivider(sb, x, card.Y + 84, card.Width - 36, AmazoniaUiTheme.AmberFillet * 0.7f);

        int y = card.Y + 94;
        var lines = WrapText(inspected.Description, card.Width - 36, 0.46f);
        int step = WrappedLineStep(0.46f) - 2;
        for (int i = 0; i < lines.Count && i < 4; i++)
        {
            _font.Draw(sb, lines[i], new Vector2(x, y), new Color(226, 214, 190), 0.46f);
            y += step;
        }

        y += 6;
        if (inspected.IsBossArena)
        {
            _font.Draw(sb, Truncate(_text.Get("ui.ash_rite.arena_blocked"), card.Width - 36, 0.42f), new Vector2(x, y), new Color(232, 126, 112), 0.42f);
        }
        else if (FindCampfireName(rpg, inspected.Id) is { } campfire)
        {
            DrawMapMarker(sb, new Vector2(x + 5, y + 8), 4, open ? MapCampfire : MapLabelSealed);
            _font.Draw(sb, Truncate(campfire, card.Width - 52, 0.42f), new Vector2(x + 16, y), open ? AmazoniaUiTheme.TextSubtle : MapLabelSealed, 0.42f);
        }

        DrawMapTravelButton(sb, canTravel, WorldMapScreenLayout.TravelButton.Contains(mouse));
    }

    private static string? FindCampfireName(RpgSessionController rpg, string zoneId)
    {
        foreach (var campfire in rpg.Data.Campfires.Values)
        {
            if (string.Equals(campfire.ZoneId, zoneId, StringComparison.Ordinal))
                return campfire.DisplayName;
        }
        return null;
    }

    private void DrawMapTravelButton(SpriteBatch sb, bool canTravel, bool hovered)
    {
        var btn = WorldMapScreenLayout.TravelButton;
        _ui.DrawButtonFrame(sb, btn, canTravel && hovered);
        if (canTravel)
            _ui.DrawRectBorder(sb, btn, 2, AmazoniaUiTheme.AmberBright * (hovered ? 1f : 0.7f));

        string label = _text.Get("ui.ash_rite.travel_button");
        string key = _keys.For(GameAction.Confirm);
        var lm = _font.Measure(label, 0.50f);
        var km = _font.Measure(key, 0.42f);
        int capW = (int)km.X + 16;
        int total = capW + 10 + (int)lm.X;
        int left = btn.Center.X - total / 2;
        var cap = new Rectangle(left, btn.Center.Y - 11, capW, 22);
        DrawKeyCapPill(sb, cap, key, km, canTravel);
        Color textColor = canTravel ? (hovered ? Color.White : AmazoniaUiTheme.AmberBright) : new Color(130, 118, 102);
        _font.Draw(sb, label, new Vector2(cap.Right + 10, btn.Center.Y - lm.Y * 0.5f - 1f), textColor, 0.50f);
    }

    /// <summary>Right column, bottom: the live radar around the player and its legend.</summary>
    private void DrawMapRadarCard(SpriteBatch sb, RpgSessionController rpg)
    {
        var card = WorldMapScreenLayout.RadarCard;
        _ui.DrawSlotFrame(sb, card, selected: false, AmazoniaUiTheme.AmberFillet * 0.65f, recessed: true);
        _font.Draw(sb, _text.Get("ui.map.local_title"), new Vector2(card.X + 18, card.Y + 12), AmazoniaUiTheme.AmberBright, 0.58f);

        Vector2 center = WorldMapScreenLayout.RadarCenter;
        float radius = WorldMapScreenLayout.RadarRadius;
        var disc = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2), (int)(radius * 2));
        DrawRadarDisc(sb, rpg, center, radius, disc);
        DrawRadarBlipsAndCompass(sb, rpg, center, radius);

        var legend = WorldMapScreenLayout.LegendOrigin;
        DrawLegendItem(sb, legend.X, legend.Y, Color.White, _text.Get("ui.map.legend.you"));
        DrawLegendItem(sb, legend.X, legend.Y + WorldMapScreenLayout.LegendRowStep, MapCampfire, _text.Get("ui.map.legend.fire"));
        DrawLegendItem(sb, legend.X, legend.Y + WorldMapScreenLayout.LegendRowStep * 2, RadarTotem, _text.Get("ui.map.legend.totem"));
        DrawLegendItem(sb, legend.X, legend.Y + WorldMapScreenLayout.LegendRowStep * 3, RadarThreat, _text.Get("ui.map.legend.threat"));
        DrawLegendItem(sb, legend.X, legend.Y + WorldMapScreenLayout.LegendRowStep * 4, MapBridge, _text.Get("ui.map.legend.bridge"));
    }

    private void DrawLegendItem(SpriteBatch sb, int x, int y, Color color, string label)
    {
        DrawMapMarker(sb, new Vector2(x, y), 5, color);
        _font.Draw(sb, label, new Vector2(x + 16, y - 10), AmazoniaUiTheme.TextPrimary, 0.48f);
    }

    private void DrawRadarDisc(SpriteBatch sb, RpgSessionController rpg, Vector2 radarCenter, float radarRadius, Rectangle radarRect)
    {
        Texture2D? sheet = _cartographer?.TryGetSheet();
        if (sheet is not null && _cartographer is not null)
        {
            const float scale = 3.2f;
            float halfViewMetres = radarRadius / scale;
            int halfTexels = (int)MathF.Round(halfViewMetres * _cartographer.PixelsPerMetre);
            Vector2 centerTexel = _cartographer.ToTexel(rpg.PlayerActor.Position.X, rpg.PlayerActor.Position.Z);
            DrawDiscClipped(
                sb,
                sheet,
                radarRect,
                new Rectangle((int)centerTexel.X - halfTexels, (int)centerTexel.Y - halfTexels, halfTexels * 2, halfTexels * 2),
                new Color(175, 192, 170));
        }
        else
        {
            DrawDiscClipped(sb, _pixel, radarRect, new Rectangle(0, 0, 1, 1), new Color(32, 44, 28, 245));
        }

        _ui.DrawLine(sb, new Vector2(radarCenter.X - radarRadius + 6, radarCenter.Y), new Vector2(radarCenter.X + radarRadius - 6, radarCenter.Y), 1f, AmazoniaUiTheme.AmberFillet * 0.35f);
        _ui.DrawLine(sb, new Vector2(radarCenter.X, radarCenter.Y - radarRadius + 6), new Vector2(radarCenter.X, radarCenter.Y + radarRadius - 6), 1f, AmazoniaUiTheme.AmberFillet * 0.35f);

        int rim = (int)(radarRadius * 2f * UiProceduralFactory.MapRimDrawScale);
        sb.Draw(_ui.MapRim, new Rectangle((int)radarCenter.X - (rim / 2), (int)radarCenter.Y - (rim / 2), rim, rim), AmazoniaUiTheme.AmberFillet);
    }

    private void DrawRadarBlipsAndCompass(SpriteBatch sb, RpgSessionController rpg, Vector2 radarCenter, float radarRadius)
    {
        _font.Draw(sb, _text.Get("ui.compass.n"), new Vector2(radarCenter.X - 6, radarCenter.Y - radarRadius + 8), AmazoniaUiTheme.AmberBright, 0.50f);
        _font.Draw(sb, _text.Get("ui.compass.s"), new Vector2(radarCenter.X - 5, radarCenter.Y + radarRadius - 22), AmazoniaUiTheme.AmberBright * 0.95f, 0.46f);
        _font.Draw(sb, _text.Get("ui.compass.o"), new Vector2(radarCenter.X - radarRadius + 8, radarCenter.Y - 10), AmazoniaUiTheme.AmberBright * 0.95f, 0.46f);
        _font.Draw(sb, _text.Get("ui.compass.e"), new Vector2(radarCenter.X + radarRadius - 20, radarCenter.Y - 10), AmazoniaUiTheme.AmberBright * 0.95f, 0.46f);

        const float blipScale = 5.2f;
        Vector3 playerPos = rpg.PlayerActor.Position;
        float maxDist = radarRadius - 10f;

        foreach (var fire in rpg.Layout.Campfires)
            DrawRadarBlip(sb, radarCenter, maxDist, new Vector2(fire.Position.X - playerPos.X, fire.Position.Y - playerPos.Z) * blipScale, MapCampfire);

        foreach (var item in rpg.Interactables)
            DrawRadarBlip(sb, radarCenter, maxDist, new Vector2(item.Position.X - playerPos.X, item.Position.Z - playerPos.Z) * blipScale, RadarTotem);

        foreach (var e in rpg.Enemies)
        {
            if (e.Actor.Health is not { IsAlive: true })
                continue;
            DrawRadarBlip(sb, radarCenter, maxDist, new Vector2(e.Actor.Position.X - playerPos.X, e.Actor.Position.Z - playerPos.Z) * blipScale, RadarThreat);
        }

        DrawMapMarker(sb, radarCenter, 4, Color.White);
        DrawPlayerArrow(sb, radarCenter, rpg.PlayerActor.YawRadians);
    }

    private void DrawRadarBlip(SpriteBatch sb, Vector2 center, float maxDist, Vector2 offset, Color color)
    {
        if (offset.LengthSquared() <= maxDist * maxDist)
            DrawMapMarker(sb, center + offset, 4, color);
    }

    /// <summary>Key hints along the bottom: inspect (fixed UI keys), travel and close (live bindings).</summary>
    private void DrawMapFooter(SpriteBatch sb)
    {
        var origin = WorldMapScreenLayout.FooterOrigin;
        int fx = origin.X;
        int fy = origin.Y;
        fx = DrawFooterHint(sb, fx, fy, _text.Get("ui.map.hint.inspect_keys"), _text.Get("ui.map.hint.inspect"));
        fx = DrawFooterHint(sb, fx, fy, _keys.For(GameAction.Confirm), _text.Get("ui.ash_rite.travel_button"));
        DrawFooterHint(sb, fx, fy, _keys.For(GameAction.Cancel), _text.Get("ui.map.hint.close"));
    }

    private int DrawFooterHint(SpriteBatch sb, int x, int y, string key, string label)
    {
        var km = _font.Measure(key, 0.42f);
        var cap = new Rectangle(x, y, (int)km.X + 16, 24);
        DrawKeyCapPill(sb, cap, key, km, enabled: true);
        int lx = cap.Right + 10;
        _font.Draw(sb, label, new Vector2(lx, y + 3), new Color(218, 206, 188), 0.44f);
        return lx + (int)_font.Measure(label, 0.44f).X + 30;
    }

    private void DrawKeyCapPill(SpriteBatch sb, Rectangle rect, string text, Vector2 textMeasure, bool enabled)
    {
        sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Y + 2, rect.Width, rect.Height), new Color(0, 0, 0, 100));
        sb.Draw(_pixel, rect, new Color(34, 40, 34));
        _ui.DrawRectBorder(sb, rect, 1, enabled ? AmazoniaUiTheme.AmberFillet : new Color(96, 88, 74));
        _font.Draw(sb, text, new Vector2(rect.Center.X - textMeasure.X * 0.5f, rect.Center.Y - textMeasure.Y * 0.5f - 1f),
            enabled ? Color.White : new Color(150, 140, 126), 0.42f, shadow: false);
    }
}
