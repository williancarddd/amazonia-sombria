using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.UI.Widgets;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

public sealed partial class AmazoniaUiTheme
{
    public void DrawRoundBadge(
        SpriteBatch sb,
        BitmapFont font,
        int centerX,
        int centerY,
        int diameter,
        string label,
        string keyLabel,
        float cooldownRatio = 0f,
        string? iconId = null,
        string? iconFallbackKey = null)
    {
        ArgumentNullException.ThrowIfNull(font);

        float ratio = Math.Clamp(cooldownRatio, 0f, 1f);
        bool onCooldown = ratio > 0.05f;
        int radius = diameter / 2;
        var face = new Rectangle(centerX - radius, centerY - radius, diameter, diameter);

        sb.Draw(_roundBadgeTex, face, onCooldown ? new Color(150, 152, 148) : Color.White);

        if (iconId is not null)
        {
            int iconSize = (int)(diameter * 0.46f);
            DrawIcon(
                sb,
                iconId,
                new Rectangle(centerX - (iconSize / 2), centerY - (iconSize / 2) - 3, iconSize, iconSize),
                onCooldown ? Color.Gray * 0.55f : Color.White * 0.92f,
                fallbackKey: iconFallbackKey);
        }
        else if (!string.IsNullOrEmpty(label))
        {
            var lm = font.Measure(label, 0.40f);
            font.Draw(sb, label, new Vector2(centerX - (lm.X * 0.5f), centerY - (lm.Y * 0.5f) - 2f), AmberBright, 0.40f);
        }

        if (onCooldown)
        {
            // Source rectangle, not a plain quad: it clips the shade to the badge's own circle.
            int texSize = _roundBadgeTex.Width;
            int srcH = Math.Clamp((int)(texSize * ratio), 1, texSize);
            int dstH = Math.Clamp((int)(diameter * ratio), 1, diameter);
            sb.Draw(
                _roundBadgeTex,
                new Rectangle(face.X, face.Bottom - dstH, diameter, dstH),
                new Rectangle(0, texSize - srcH, texSize, srcH),
                new Color(6, 10, 8, 190));
        }

        if (!string.IsNullOrEmpty(keyLabel))
        {
            // Key names vary from "E" to "Shift Esq.", so the label shrinks to fit rather than
            // running past the badge. Clipped key text is the defect this badge was built to end.
            // The room is the badge itself, not a generous margin around it: these badges sit in a
            // narrow column and anything wider than the disc runs into the cradle's carved frame.
            const float maxScale = 0.34f;
            float budget = diameter;
            var measured = font.Measure(keyLabel, maxScale);
            float scale = measured.X > budget ? MathF.Max(0.24f, maxScale * budget / measured.X) : maxScale;

            var km = font.Measure(keyLabel, scale);
            font.Draw(sb, keyLabel, new Vector2(centerX - (km.X * 0.5f), centerY + radius - 1f), TextSubtle, scale);
        }
    }

    /// <summary>
    /// True when parchment panels render as a light sheet (real parchment or paper texture loaded);
    /// false when they fall back to the dark procedural canvas.
    /// </summary>
    public bool ParchmentIsLight => _hasExternalParchment || _hasExternalPaper;

    // Text colors for content drawn directly on a Parchment panel: dark sepia ink on a light sheet,
    // light text on the dark procedural fallback, so contrast holds either way.
    public Color InkHeading => ParchmentIsLight ? ParchmentHeading : AmberBright;
    public Color InkBody => ParchmentIsLight ? ParchmentInk : TextPrimary;
    public Color InkSubtle => ParchmentIsLight ? ParchmentSubtle : TextSubtle;
    public Color InkDone => ParchmentIsLight ? ParchmentDone : new Color(142, 198, 148);

    public AmazoniaUiTheme(GraphicsDevice device, Texture2D pixel, ILog? log = null, AssetCatalog? assets = null)
    {
        _pixel = pixel;

        Texture2D fallbackBark = Track(UiProceduralFactory.CreateBarkTexture(device, 128, 128));
        Texture2D fallbackCanvas = Track(UiProceduralFactory.CreateMapCanvasTexture(device, 128, 128));

        _woodTex = TryLoadUiTexture(device, assets, "ui_wood.png", log, out _hasExternalWood) ?? fallbackBark;
        _barkTex = TryLoadUiTexture(device, assets, "ui_bark.png", log, out _hasExternalBark) ?? fallbackBark;
        _leatherTex = TryLoadUiTexture(device, assets, "ui_leather.png", log, out _hasExternalLeather) ?? _woodTex;
        _paperTex = TryLoadUiTexture(device, assets, "ui_paper.png", log, out _hasExternalPaper) ?? fallbackCanvas;
        _parchmentTex = TryLoadUiTexture(device, assets, "ui_parchment.png", log, out _hasExternalParchment) ?? _paperTex;

        _orbMaskTex = Track(UiProceduralFactory.CreateOrbMaskTexture(device, 96));
        _orbGlassTex = Track(UiProceduralFactory.CreateOrbGlassTexture(device, 96));
        _orbBezelTex = Track(UiProceduralFactory.CreateOrbBezelTexture(device, 96));
        _glowTex = Track(UiProceduralFactory.CreateGlowTexture(device, 64));
        _vignetteTex = Track(UiProceduralFactory.CreateVignetteTexture(device, 192, 128));
        _mapRimTex = Track(UiProceduralFactory.CreateMapRimTexture(device, 256));
        _facingArrowTex = Track(UiProceduralFactory.CreateFacingArrowTexture(device, 32));
        _roundBadgeTex = Track(UiProceduralFactory.CreateRoundBadgeTexture(device, 96));
        _experienceFillTexture = Track(UiProceduralFactory.CreateExperienceFillTexture(device, 64, 6));

        UiProceduralFactory.PopulateProceduralIcons(device, _icons);

        if (assets is not null)
        {
            foreach (string assetId in IconAtlasAssetIds)
            {
                if (TryLoadAtlas(device, assets, assetId, log) is { } atlas)
                    _iconAtlases[assetId] = atlas;
            }
            _hudAtlas = TryLoadAtlas(device, assets, HudAtlasAssetId, log);
            _sculptedHudAtlas = TryLoadAtlas(device, assets, SculptedHudAssetId, log);
        }
    }

    public void Dispose()
    {
        for (int i = 0; i < _ownedTextures.Count; i++)
            _ownedTextures[i].Dispose();
        _ownedTextures.Clear();

        foreach (var tex in _icons.Values)
            tex.Dispose();
        _icons.Clear();

        foreach (var atlas in _iconAtlases.Values)
            atlas.Dispose();
        _iconAtlases.Clear();
        _hudAtlas?.Dispose();
        _sculptedHudAtlas?.Dispose();
    }

    /// <summary>Procedural fallback icon (32x32) by generic key.</summary>
    public Texture2D GetIcon(string key) =>
        _icons.TryGetValue(key, out var tex) ? tex : _icons["default"];

    public bool TryGetIconArt(string iconId, out UiAtlasRegion region) => TryGetIconArt(null, iconId, out region);

    /// <summary>
    /// Looks up an icon cell in the sheet named by <paramref name="sheetAssetId"/> (the database's
    /// icon_asset_id / emblem_asset_id), or in every loaded sheet when it is null.
    /// </summary>
    public bool TryGetIconArt(string? sheetAssetId, string iconId, out UiAtlasRegion region)
    {
        if (sheetAssetId is not null)
        {
            if (_iconAtlases.TryGetValue(sheetAssetId, out var sheet) && sheet.TryGet(iconId, out region))
                return true;
            region = default;
            return false;
        }

        foreach (var atlas in _iconAtlases.Values)
        {
            if (atlas.TryGet(iconId, out region))
                return true;
        }
        region = default;
        return false;
    }

    /// <summary>
    /// Draws the generated icon for a database id (optionally restricted to the sheet <paramref name="sheetAssetId"/>);
    /// if it has no art, tries <paramref name="fallbackKey"/> as an icon id (e.g. a skill falling back to its element
    /// emblem) and finally as a procedural icon key.
    /// </summary>
    public void DrawIcon(SpriteBatch sb, string iconId, Rectangle dest, Color tint, string? fallbackKey = null, string? sheetAssetId = null)
    {
        if (TryGetIconArt(sheetAssetId, iconId, out var region) || (fallbackKey is not null && TryGetIconArt(fallbackKey, out region)))
        {
            sb.Draw(region.Texture, dest, region.Source, tint);
            return;
        }
        sb.Draw(GetIcon(fallbackKey ?? iconId), dest, tint);
    }

    /// <summary>
    /// Inventory / hotbar slot: carved wood socket (bright amber edge when selected, warm highlight when hovered)
    /// with a thin accent line for rarity, affordability or cooldown state.
    /// </summary>
    public void DrawItemSlot(SpriteBatch sb, Rectangle rect, bool selected, Color accent, bool hovered = false)
    {
        string pieceId = selected ? "slot_selected" : hovered ? "slot_hover" : "slot_empty";
        if (TryGetFramePiece(pieceId, out var piece) && piece.Slice is not null)
        {
            DrawNineSlice(sb, piece, rect, Color.White, drawCenter: true);
            if (!selected)
                DrawRectBorder(sb, new Rectangle(rect.X + 7, rect.Y + 7, rect.Width - 14, rect.Height - 14), 1, accent * (hovered ? 1f : 0.85f));
            return;
        }
        DrawSlotFrame(sb, rect, selected || hovered, accent, recessed: true);
    }

    /// <summary>
    /// Floating LoL-inspired Amazonian tooltip card: deep obsidian-forest interior with subtle wood grain,
    /// soft top rarity gradient wash, crisp double gilded/rarity border, and carved corner clasps.
    /// </summary>
    public void DrawTooltipCard(SpriteBatch sb, Rectangle rect, Color rarityAccent)
    {
        // Multi-layer drop shadow for crisp elevation above the Bornal panel
        sb.Draw(_pixel, new Rectangle(rect.X + 8, rect.Y + 10, rect.Width, rect.Height), new Color(0, 0, 0, 145));
        sb.Draw(_pixel, new Rectangle(rect.X + 3, rect.Y + 4, rect.Width, rect.Height), new Color(0, 0, 0, 175));

        // Deep obsidian-wood interior (high contrast, subtle surface texture)
        DrawTiledSurface(sb, _woodTex, rect, _hasExternalWood ? new Color(24, 24, 22, 252) : new Color(10, 15, 12, 252), 256);
        sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), new Color(7, 11, 9, 226));

        // Soft vertical top-to-mid rarity sheen (gives the LoL dark card depth)
        int sheenH = Math.Min(78, rect.Height / 2);
        const int steps = 6;
        int bandH = Math.Max(1, sheenH / steps);
        for (int i = 0; i < steps; i++)
        {
            float alpha = 0.14f * (1f - i / (float)steps);
            sb.Draw(_pixel, new Rectangle(rect.X + 3, rect.Y + 3 + i * bandH, rect.Width - 6, bandH), rarityAccent * alpha);
        }

        // Outer dark rim + crisp gilded/rarity bevel + inner hairline
        DrawRectBorder(sb, rect, 1, new Color(4, 6, 5, 255));
        DrawRectBorder(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), 1, Color.Lerp(AmberFillet, rarityAccent, 0.55f));
        DrawRectBorder(sb, new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6), 1, rarityAccent * 0.30f);

        // Top crown highlight bar
        sb.Draw(_pixel, new Rectangle(rect.X + 4, rect.Y + 2, rect.Width - 8, 2), rarityAccent * 0.90f);

        // Gilded corner diamond studs (LoL Hextech-gold feel adapted to Amazônia Sombria)
        Color cornerBright = Color.Lerp(AmberBright, rarityAccent, 0.35f);
        DrawTooltipCornerOrnament(sb, rect.X + 1, rect.Y + 1, 1, 1, cornerBright);
        DrawTooltipCornerOrnament(sb, rect.Right - 2, rect.Y + 1, -1, 1, cornerBright);
        DrawTooltipCornerOrnament(sb, rect.X + 1, rect.Bottom - 2, 1, -1, cornerBright);
        DrawTooltipCornerOrnament(sb, rect.Right - 2, rect.Bottom - 2, -1, -1, cornerBright);
    }

    /// <summary>Draws a crisp 5x5 diamond pip used beside color-coded stat lines in tooltips.</summary>
    public void DrawStatDiamond(SpriteBatch sb, int centerX, int centerY, Color color)
    {
        sb.Draw(_pixel, new Rectangle(centerX, centerY - 2, 1, 5), color);
        sb.Draw(_pixel, new Rectangle(centerX - 1, centerY - 1, 3, 3), color);
        sb.Draw(_pixel, new Rectangle(centerX - 2, centerY, 5, 1), color);
        sb.Draw(_pixel, new Rectangle(centerX, centerY, 1, 1), Color.Lerp(color, Color.White, 0.55f));
    }

    /// <summary>
    /// Greedy word-wrapping over <paramref name="font"/> glyphs (§8.25): the one wrap algorithm of the UI layer
    /// (<see cref="UiTextLayout"/>), which splits explicit newlines and breaks words wider than the box.
    /// </summary>
    public static List<string> WrapText(BitmapFont font, string text, int maxWidth, float scale) =>
        UiTextLayout.WrapOnce(font, text, maxWidth, scale);

    /// <summary>Cached text layout for the font tooltips are drawn with (tooltips are redrawn every frame).</summary>
    private UiTextLayout LayoutFor(BitmapFont font)
    {
        if (_tooltipLayout is null || !ReferenceEquals(_tooltipLayoutFont, font))
        {
            _tooltipLayoutFont = font;
            _tooltipLayout = UiTextLayout.For(font);
        }
        return _tooltipLayout;
    }

    private UiTextLayout? _tooltipLayout;
    private BitmapFont? _tooltipLayoutFont;

    /// <summary>
    /// Draws centered text that automatically scales down to stay strictly inside <paramref name="bounds"/>.
    /// </summary>
    public static void DrawTextFitted(
        SpriteBatch sb,
        BitmapFont font,
        string text,
        Rectangle bounds,
        Color color,
        float maxScale,
        float minScale = 0.28f,
        bool shadow = true)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (string.IsNullOrEmpty(text))
            return;

        float availW = MathF.Max(8f, bounds.Width - 10f);
        float availH = MathF.Max(8f, bounds.Height - 4f);
        var measured = font.Measure(text, maxScale);
        float scale = maxScale;
        if (measured.X > availW)
            scale = MathF.Min(scale, maxScale * (availW / measured.X));
        if (measured.Y > availH)
            scale = MathF.Min(scale, maxScale * (availH / measured.Y));
        scale = MathF.Max(minScale, scale);

        var finalSize = font.Measure(text, scale);
        var pos = new Vector2(
            bounds.X + (bounds.Width - finalSize.X) * 0.5f,
            bounds.Y + (bounds.Height - finalSize.Y) * 0.5f);
        font.Draw(sb, text, pos, color, scale, shadow);
    }

    /// <summary>
    /// Draws a floating simple-language tooltip near <paramref name="cursor"/>, clamped to screen bounds.
    /// Used across menus, settings, profile cards, and the visual keyboard/mouse manual.
    /// </summary>
    public void DrawSimpleTooltip(
        SpriteBatch sb,
        BitmapFont font,
        Point cursor,
        string title,
        string body,
        float uiWidth,
        float uiHeight,
        Color? accent = null,
        int maxWidth = 330)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
            return;

        const float titleScale = 0.48f;
        const float bodyScale = 0.43f;
        const int padX = 14;
        const int padY = 10;
        int innerMaxW = maxWidth - padX * 2;

        var layout = LayoutFor(font);
        var titleLines = layout.Wrap(title, innerMaxW, titleScale);
        var bodyLines = layout.Wrap(body, innerMaxW, bodyScale);

        float contentW = 0f;
        foreach (string line in titleLines)
            contentW = MathF.Max(contentW, font.Measure(line, titleScale).X);
        foreach (string line in bodyLines)
            contentW = MathF.Max(contentW, font.Measure(line, bodyScale).X);

        int titleLineH = (int)MathF.Ceiling(font.LineHeight * titleScale) + 2;
        int bodyLineH = (int)MathF.Ceiling(font.LineHeight * bodyScale) + 2;

        int cardW = Math.Clamp((int)MathF.Ceiling(contentW) + padX * 2, 160, maxWidth);
        int cardH = padY * 2 + titleLines.Count * titleLineH + bodyLines.Count * bodyLineH;
        if (titleLines.Count > 0 && bodyLines.Count > 0)
            cardH += 9;

        int tx = cursor.X + 18;
        int ty = cursor.Y + 18;
        if (tx + cardW > uiWidth - 12)
            tx = cursor.X - cardW - 14;
        if (ty + cardH > uiHeight - 12)
            ty = cursor.Y - cardH - 14;
        tx = Math.Clamp(tx, 10, Math.Max(10, (int)uiWidth - cardW - 10));
        ty = Math.Clamp(ty, 10, Math.Max(10, (int)uiHeight - cardH - 10));

        var rect = new Rectangle(tx, ty, cardW, cardH);
        Color borderAccent = accent ?? AmberFillet;
        DrawTooltipCard(sb, rect, borderAccent);

        int drawY = ty + padY;
        foreach (string line in titleLines)
        {
            font.Draw(sb, line, new Vector2(tx + padX, drawY), AmberBright, titleScale);
            drawY += titleLineH;
        }

        if (titleLines.Count > 0 && bodyLines.Count > 0)
        {
            DrawDivider(sb, tx + padX, drawY + 2, cardW - padX * 2, borderAccent * 0.65f);
            drawY += 9;
        }

        foreach (string line in bodyLines)
        {
            font.Draw(sb, line, new Vector2(tx + padX, drawY), TextPrimary, bodyScale);
            drawY += bodyLineH;
        }
    }

    /// <summary>
    /// Draws a 3D beveled keyboard keycap used by the visual manual diagram.
    /// Bound keys glow with their category accent; unbound keys stay recessed in dark slate-moss.
    /// </summary>
    public void DrawKeyCap(
        SpriteBatch sb,
        BitmapFont font,
        Rectangle rect,
        string label,
        bool bound,
        bool hovered,
        Color? accent = null)
    {
        ArgumentNullException.ThrowIfNull(font);
        Color cat = accent ?? AmberFillet;

        // Drop bevel under the keycap for tactile depth
        sb.Draw(_pixel, new Rectangle(rect.X, rect.Y + 2, rect.Width, rect.Height), new Color(3, 5, 4, 210));

        Color faceColor = hovered
            ? Color.Lerp(new Color(44, 56, 46, 250), cat, 0.36f)
            : bound
                ? Color.Lerp(new Color(22, 32, 26, 245), cat, 0.22f)
                : new Color(15, 21, 18, 220);

        Color borderColor = hovered
            ? AmberBright
            : bound
                ? Color.Lerp(AmberFillet, cat, 0.60f)
                : new Color(46, 58, 50, 190);

        sb.Draw(_pixel, rect, faceColor);
        // Subtle top rim bevel
        sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 1, Math.Max(0, rect.Width - 4), 2),
            hovered ? AmberBright * 0.55f : bound ? cat * 0.42f : new Color(64, 78, 68, 90));
        // Subtle bottom lip inside keycap
        sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Bottom - 3, Math.Max(0, rect.Width - 2), 2), new Color(6, 9, 7, 175));
        DrawRectBorder(sb, rect, hovered ? 2 : 1, borderColor);

        Color textColor = hovered ? AmberBright : bound ? TextPrimary : new Color(102, 118, 106, 200);
        DrawTextFitted(sb, font, label, new Rectangle(rect.X + 2, rect.Y + 1, rect.Width - 4, rect.Height - 4),
            textColor, maxScale: 0.40f, minScale: 0.24f, shadow: bound || hovered);
    }

    private void DrawTooltipCornerOrnament(SpriteBatch sb, int x, int y, int sx, int sy, Color color)
    {
        sb.Draw(_pixel, new Rectangle(sx > 0 ? x : x - 9, sy > 0 ? y : y - 1, 10, 2), color);
        sb.Draw(_pixel, new Rectangle(sx > 0 ? x : x - 1, sy > 0 ? y : y - 9, 2, 10), color);
        sb.Draw(_pixel, new Rectangle(sx > 0 ? x + 2 : x - 4, sy > 0 ? y + 2 : y - 4, 3, 3), AmberBright);
    }

    /// <summary>Menu option plate (polished wood; lighter and amber-edged when selected, pressed inset on click).</summary>
    public void DrawButtonFrame(SpriteBatch sb, Rectangle rect, bool selected, bool pressed = false, bool disabled = false, Color? tint = null)
    {
        Color baseTint = tint ?? Color.White;
        if (disabled)
            baseTint = new Color(138, 138, 134, 175);

        string pieceId = pressed && !disabled
            ? "button_pressed"
            : (selected && !disabled ? "button_hover" : "button_normal");

        if (TryGetFramePiece(pieceId, out var piece) && piece.Slice is not null)
        {
            if (!pressed && !disabled)
                sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 3, rect.Width, rect.Height), new Color(0, 0, 0, selected ? 115 : 85));

            var drawRect = pressed && !disabled ? new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height) : rect;
            DrawNineSlice(sb, piece, drawRect, baseTint, drawCenter: true);
            if (selected && !pressed && !disabled)
            {
                DrawRectBorder(sb, new Rectangle(drawRect.X + 3, drawRect.Y + 3, Math.Max(0, drawRect.Width - 6), Math.Max(0, drawRect.Height - 6)), 1, AmberBright * 0.85f);
                sb.Draw(_pixel, new Rectangle(drawRect.X + 4, drawRect.Y + 3, Math.Max(0, drawRect.Width - 8), 1), new Color(255, 236, 178, 110));
            }
            return;
        }
        DrawSlotFrame(sb, rect, selected && !disabled, disabled ? new Color(70, 78, 72, 140) : AmberFillet * 0.75f, recessed: !selected || pressed);
    }

    /// <summary>Draws a carved horizontal banner/footer strip from the atlas (compass_strip 9-slice).</summary>
    public void DrawCompassStrip(SpriteBatch sb, Rectangle rect, Color? tint = null)
    {
        Color c = tint ?? Color.White;
        if (TryGetFramePiece("compass_strip", out var piece) && piece.Slice is not null)
        {
            DrawNineSlice(sb, piece, rect, c, drawCenter: true);
            return;
        }
        sb.Draw(_pixel, rect, new Color(10, 16, 13, 210));
        DrawRectBorder(sb, rect, 1, AmberFillet * 0.65f);
    }

    /// <summary>Draws a sculpted circular medallion frame (node_chosen / node_available / node_locked) from the atlas.</summary>
    public void DrawMedallionSocket(SpriteBatch sb, Rectangle rect, string nodePieceId = "node_chosen", Color? tint = null)
    {
        Color c = tint ?? Color.White;
        if (TryGetFramePiece(nodePieceId, out var piece))
        {
            sb.Draw(piece.Texture, rect, piece.Source, c);
            return;
        }
        DrawRoundedPill(sb, rect, Math.Min(rect.Width, rect.Height) / 2, AmberFillet);
        DrawRoundedPill(sb, new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(2, rect.Width - 4), Math.Max(2, rect.Height - 4)),
            Math.Max(2, Math.Min(rect.Width, rect.Height) / 2 - 2), new Color(18, 25, 20, 235));
    }

    /// <summary>
    /// Interactive textured card plate (leather, wood or bark) with drop shadow, gilded bevel and carved corners.
    /// Replaces flat DrawSlotFrame boxes on prominent cards such as profile slots and settings groups.
    /// </summary>
    public void DrawCardPlate(SpriteBatch sb, Rectangle rect, bool selected, UiPanelSurface surface = UiPanelSurface.Leather, Color? borderOverride = null)
    {
        sb.Draw(_pixel, new Rectangle(rect.X + 3, rect.Y + 4, rect.Width, rect.Height), new Color(0, 0, 0, selected ? 150 : 110));

        Texture2D tex = surface switch
        {
            UiPanelSurface.Bark => _barkTex,
            UiPanelSurface.Wood => _woodTex,
            _ => _leatherTex,
        };
        Color surfaceTint = surface switch
        {
            UiPanelSurface.Bark => selected ? new Color(186, 174, 152, 250) : new Color(148, 138, 120, 244),
            UiPanelSurface.Wood => selected ? new Color(194, 178, 148, 250) : new Color(152, 140, 118, 244),
            _ => selected ? new Color(182, 166, 138, 252) : new Color(140, 128, 110, 246),
        };
        DrawTiledSurface(sb, tex, rect, surfaceTint, 256);

        // Dark recessed wash so text keeps high contrast over the texture
        sb.Draw(_pixel, rect, selected ? new Color(10, 14, 11, 138) : new Color(8, 12, 10, 168));

        // Top amber sheen when selected/hovered
        if (selected)
            sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(0, rect.Width - 4), 2), new Color(248, 212, 124, 115));

        Color border = borderOverride ?? (selected ? AmberBright : new Color(108, 88, 54, 215));
        DrawRectBorder(sb, rect, selected ? 2 : 1, border);
        DrawRectBorder(sb, new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(0, rect.Width - 4), Math.Max(0, rect.Height - 4)), 1, new Color(6, 9, 7, 175));

        if (selected)
        {
            Color corner = borderOverride ?? AmberBright;
            DrawTooltipCornerOrnament(sb, rect.X + 1, rect.Y + 1, 1, 1, corner);
            DrawTooltipCornerOrnament(sb, rect.Right - 2, rect.Y + 1, -1, 1, corner);
            DrawTooltipCornerOrnament(sb, rect.X + 1, rect.Bottom - 2, 1, -1, corner);
            DrawTooltipCornerOrnament(sb, rect.Right - 2, rect.Bottom - 2, -1, -1, corner);
        }
    }

    /// <summary>Draws a carved pill toggle switch with sliding amber knob for unmistakable on/off affordance.</summary>
    public void DrawToggleSwitch(SpriteBatch sb, Rectangle rect, bool isOn, bool highlighted, bool disabled = false)
    {
        int radius = Math.Max(4, rect.Height / 2);
        Color trackFill = disabled
            ? new Color(24, 28, 25, 190)
            : isOn
                ? (highlighted ? new Color(74, 118, 66, 245) : new Color(54, 92, 50, 240))
                : (highlighted ? new Color(34, 42, 36, 245) : new Color(18, 24, 20, 240));
        Color trackBorder = disabled
            ? new Color(64, 70, 66, 160)
            : highlighted
                ? AmberBright
                : (isOn ? new Color(156, 188, 108, 220) : new Color(92, 82, 60, 205));

        DrawRoundedPill(sb, new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height), radius, new Color(0, 0, 0, 120));
        DrawRoundedPill(sb, rect, radius, trackBorder);
        var inner = new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(2, rect.Width - 2), Math.Max(2, rect.Height - 2));
        DrawRoundedPill(sb, inner, Math.Max(3, radius - 1), trackFill);

        // Sliding knob
        int knobSize = Math.Max(8, rect.Height - 6);
        int knobX = isOn ? rect.Right - knobSize - 3 : rect.X + 3;
        int knobY = rect.Y + (rect.Height - knobSize) / 2;
        var knobRect = new Rectangle(knobX, knobY, knobSize, knobSize);

        if (highlighted && !disabled)
        {
            var glowRect = new Rectangle(knobRect.Center.X - knobSize, knobRect.Center.Y - knobSize, knobSize * 2, knobSize * 2);
            sb.Draw(_glowTex, glowRect, (isOn ? AmberBright : new Color(170, 200, 165)) * 0.28f);
        }

        Color knobRim = disabled ? new Color(96, 102, 98, 200) : (isOn ? AmberBright : new Color(172, 162, 138, 235));
        Color knobCore = disabled ? new Color(66, 72, 68, 220) : (isOn ? new Color(238, 194, 98, 255) : new Color(118, 114, 98, 245));
        DrawRoundedPill(sb, new Rectangle(knobRect.X, knobRect.Y + 1, knobRect.Width, knobRect.Height), knobSize / 2, new Color(0, 0, 0, 130));
        DrawRoundedPill(sb, knobRect, knobSize / 2, knobRim);
        DrawRoundedPill(sb, new Rectangle(knobRect.X + 1, knobRect.Y + 1, Math.Max(2, knobRect.Width - 2), Math.Max(2, knobRect.Height - 2)),
            Math.Max(2, knobSize / 2 - 1), knobCore);
    }

    /// <summary>Draws a carved audio/value slider using bar_frame + textured fill + glowing diamond medallion thumb.</summary>
    public void DrawCarvedSlider(SpriteBatch sb, Rectangle trackRect, float ratio, bool highlighted, bool dragging)
    {
        float clamped = Math.Clamp(ratio, 0f, 1f);
        var groove = new Rectangle(trackRect.X + 2, trackRect.Y + 2, Math.Max(0, trackRect.Width - 4), Math.Max(0, trackRect.Height - 4));

        sb.Draw(_pixel, new Rectangle(trackRect.X, trackRect.Y + 1, trackRect.Width, trackRect.Height), new Color(0, 0, 0, 125));
        sb.Draw(_pixel, trackRect, new Color(10, 14, 11, 240));

        int fillW = (int)MathF.Round(groove.Width * clamped);
        if (fillW > 0 && groove.Height > 0)
        {
            var fillRect = new Rectangle(groove.X, groove.Y, fillW, groove.Height);
            var source = new Rectangle(0, 0, _experienceFillTexture.Width, _experienceFillTexture.Height);
            Color fillTint = highlighted || dragging ? new Color(255, 238, 196, 255) : new Color(224, 194, 134, 245);
            DrawTiledStrip(sb, _experienceFillTexture, source, fillRect, horizontal: true, k: 1f, tint: fillTint);
            sb.Draw(_pixel, new Rectangle(fillRect.X, fillRect.Y, fillRect.Width, 1), new Color(255, 242, 196, 210));
        }

        if (TryGetFramePiece("bar_frame", out var barFrame) && barFrame.Slice is not null)
        {
            var frameRect = new Rectangle(trackRect.X - 2, trackRect.Y - 2, trackRect.Width + 4, trackRect.Height + 4);
            DrawNineSlice(sb, barFrame, frameRect, highlighted || dragging ? Color.White : new Color(218, 210, 196, 245), drawCenter: false);
        }
        else
        {
            DrawRectBorder(sb, trackRect, 1, highlighted || dragging ? AmberBright : new Color(110, 92, 58, 220));
        }

        // Sculpted circular/diamond medallion thumb
        int cx = trackRect.X + (int)MathF.Round(trackRect.Width * clamped);
        int cy = trackRect.Center.Y;
        int thumbRadius = dragging ? 9 : (highlighted ? 8 : 7);

        if (highlighted || dragging)
        {
            int glowSize = thumbRadius * 4;
            sb.Draw(_glowTex, new Rectangle(cx - glowSize / 2, cy - glowSize / 2, glowSize, glowSize), AmberBright * (dragging ? 0.45f : 0.28f));
        }

        var thumbRect = new Rectangle(cx - thumbRadius, cy - thumbRadius, thumbRadius * 2, thumbRadius * 2);
        DrawRoundedPill(sb, new Rectangle(thumbRect.X, thumbRect.Y + 2, thumbRect.Width, thumbRect.Height), thumbRadius, new Color(0, 0, 0, 150));
        DrawRoundedPill(sb, thumbRect, thumbRadius, dragging || highlighted ? AmberBright : new Color(196, 156, 82, 245));
        DrawRoundedPill(sb, new Rectangle(thumbRect.X + 2, thumbRect.Y + 2, Math.Max(2, thumbRect.Width - 4), Math.Max(2, thumbRect.Height - 4)),
            Math.Max(2, thumbRadius - 2), dragging ? new Color(255, 232, 152, 255) : new Color(46, 36, 22, 255));
        DrawStatDiamond(sb, cx, cy, dragging || highlighted ? AmberBright : new Color(214, 174, 96, 240));
    }

    /// <summary>Draws a sculpted progress bar using bar_frame 9-slice, textured amber fill and soft glow sweep.</summary>
    public void DrawSculptedProgressBar(SpriteBatch sb, Rectangle rect, float progress, float shimmerPhase)
    {
        float clamped = Math.Clamp(progress, 0f, 1f);
        sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 3, rect.Width, rect.Height), new Color(0, 0, 0, 150));
        sb.Draw(_pixel, rect, new Color(9, 14, 11, 242));

        var inner = new Rectangle(rect.X + 4, rect.Y + 4, Math.Max(0, rect.Width - 8), Math.Max(0, rect.Height - 8));
        int fillW = (int)MathF.Round(inner.Width * clamped);
        if (fillW > 0 && inner.Height > 0)
        {
            var fillRect = new Rectangle(inner.X, inner.Y, fillW, inner.Height);
            var source = new Rectangle(0, 0, _experienceFillTexture.Width, _experienceFillTexture.Height);
            DrawTiledStrip(sb, _experienceFillTexture, source, fillRect, horizontal: true, k: 1f, tint: new Color(246, 214, 132, 255));
            sb.Draw(_pixel, new Rectangle(fillRect.X, fillRect.Y, fillRect.Width, 2), new Color(255, 242, 192, 195));

            // Soft radial glow sweep instead of a hard-edged white block
            int sweepX = inner.X + (int)(Math.Clamp(shimmerPhase, 0f, 1f) * fillW);
            int sweepW = Math.Min(fillW, 72);
            var sweepRect = new Rectangle(sweepX - sweepW / 2, inner.Y - 4, sweepW, inner.Height + 8);
            sb.Draw(_glowTex, sweepRect, new Color(255, 240, 185) * 0.35f);

            // Bright leading ember tip
            sb.Draw(_glowTex, new Rectangle(fillRect.Right - 10, inner.Y - 4, 20, inner.Height + 8), AmberBright * 0.55f);
        }

        if (TryGetFramePiece("bar_frame", out var barFrame) && barFrame.Slice is not null)
        {
            var frameRect = new Rectangle(rect.X - 3, rect.Y - 3, rect.Width + 6, rect.Height + 6);
            DrawNineSlice(sb, barFrame, frameRect, Color.White, drawCenter: false);
        }
        else
        {
            DrawRectBorder(sb, rect, 2, AmberFillet);
        }
    }

    /// <summary>Draws a carved vertical scrollbar groove and beveled amber thumb.</summary>
    public void DrawScrollbar(SpriteBatch sb, Rectangle trackRect, float thumbTopRatio, float thumbHeightRatio, bool highlighted)
    {
        int r = Math.Max(2, trackRect.Width / 2);
        DrawRoundedPill(sb, trackRect, r, new Color(10, 15, 12, 225));
        DrawRectBorder(sb, trackRect, 1, new Color(76, 68, 48, 175));

        int thumbH = Math.Clamp((int)MathF.Round(trackRect.Height * thumbHeightRatio), 22, trackRect.Height - 2);
        int travel = Math.Max(0, trackRect.Height - thumbH - 2);
        int thumbY = trackRect.Y + 1 + (int)MathF.Round(travel * Math.Clamp(thumbTopRatio, 0f, 1f));
        var thumbRect = new Rectangle(trackRect.X + 1, thumbY, Math.Max(2, trackRect.Width - 2), thumbH);
        DrawRoundedPill(sb, thumbRect, Math.Max(2, thumbRect.Width / 2), highlighted ? AmberBright : new Color(172, 138, 72, 230));
    }

    private void DrawRoundedPill(SpriteBatch sb, Rectangle rect, int radius, Color color)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        int r = Math.Clamp(radius, 0, Math.Min(rect.Width, rect.Height) / 2);
        if (r <= 1)
        {
            sb.Draw(_pixel, rect, color);
            return;
        }
        for (int row = 0; row < rect.Height; row++)
        {
            int dist = Math.Min(row, rect.Height - 1 - row);
            int inset = 0;
            if (dist < r)
            {
                float dy = r - dist - 0.5f;
                inset = Math.Clamp((int)MathF.Ceiling(r - MathF.Sqrt(Math.Max(0f, r * r - dy * dy))), 0, r);
            }
            int w = rect.Width - inset * 2;
            if (w > 0)
                sb.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + row, w, 1), color);
        }
    }

    /// <summary>Dark backing + carved wood portrait frame around a dialogue portrait.</summary>
    public void DrawPortraitFrame(SpriteBatch sb, Rectangle portraitRect, Texture2D portrait)
    {
        sb.Draw(_pixel, portraitRect, new Color(10, 14, 12, 225));
        sb.Draw(portrait, portraitRect, Color.White);

        if (TryGetFramePiece("portrait_frame", out var piece) && piece.Slice is not null)
        {
            var frameRect = portraitRect;
            frameRect.Inflate(8, 8);
            DrawNineSlice(sb, piece, frameRect, Color.White, drawCenter: false);
            return;
        }
        DrawRectBorder(sb, portraitRect, 2, AmberFillet);
    }

    /// <summary>
    /// 9-slice draw: corners at native size (shrunk uniformly if the destination is smaller), edges tiled
    /// so ornaments keep their shape, centre stretched.
    /// </summary>
    public void DrawNineSlice(SpriteBatch sb, in UiAtlasRegion region, Rectangle dest, Color tint, bool drawCenter)
    {
        var src = region.Source;
        var s = region.Slice ?? new UiSlice(0, 0, 0, 0);
        float k = MathF.Min(1f, MathF.Min(
            dest.Width / (float)Math.Max(1, s.Left + s.Right),
            dest.Height / (float)Math.Max(1, s.Top + s.Bottom)));
        if (k <= 0f)
            return;

        int l = (int)(s.Left * k), r = (int)(s.Right * k), t = (int)(s.Top * k), b = (int)(s.Bottom * k);
        int srcMidW = src.Width - s.Left - s.Right;
        int srcMidH = src.Height - s.Top - s.Bottom;
        int dstMidW = dest.Width - l - r;
        int dstMidH = dest.Height - t - b;
        var tex = region.Texture;

        DrawPart(sb, tex, new Rectangle(src.X, src.Y, s.Left, s.Top), new Rectangle(dest.X, dest.Y, l, t), tint);
        DrawPart(sb, tex, new Rectangle(src.Right - s.Right, src.Y, s.Right, s.Top), new Rectangle(dest.Right - r, dest.Y, r, t), tint);
        DrawPart(sb, tex, new Rectangle(src.X, src.Bottom - s.Bottom, s.Left, s.Bottom), new Rectangle(dest.X, dest.Bottom - b, l, b), tint);
        DrawPart(sb, tex, new Rectangle(src.Right - s.Right, src.Bottom - s.Bottom, s.Right, s.Bottom), new Rectangle(dest.Right - r, dest.Bottom - b, r, b), tint);

        DrawTiledStrip(sb, tex, new Rectangle(src.X + s.Left, src.Y, srcMidW, s.Top), new Rectangle(dest.X + l, dest.Y, dstMidW, t), horizontal: true, k, tint);
        DrawTiledStrip(sb, tex, new Rectangle(src.X + s.Left, src.Bottom - s.Bottom, srcMidW, s.Bottom), new Rectangle(dest.X + l, dest.Bottom - b, dstMidW, b), horizontal: true, k, tint);
        DrawTiledStrip(sb, tex, new Rectangle(src.X, src.Y + s.Top, s.Left, srcMidH), new Rectangle(dest.X, dest.Y + t, l, dstMidH), horizontal: false, k, tint);
        DrawTiledStrip(sb, tex, new Rectangle(src.Right - s.Right, src.Y + s.Top, s.Right, srcMidH), new Rectangle(dest.Right - r, dest.Y + t, r, dstMidH), horizontal: false, k, tint);

        if (drawCenter)
            DrawPart(sb, tex, new Rectangle(src.X + s.Left, src.Y + s.Top, srcMidW, srcMidH), new Rectangle(dest.X + l, dest.Y + t, dstMidW, dstMidH), tint);
    }

    /// <summary>
    /// Draws a carved Amazonian panel using the requested surface material (itaúba wood, mossy bark,
    /// worn leather, aged paper, or torn-edge parchment) with drop shadow, aged amber inner fillet, and corner clasps.
    /// </summary>
    public void DrawCarvedPanel(
        SpriteBatch sb,
        Rectangle rect,
        bool warmBorder = true,
        UiPanelSurface surface = UiPanelSurface.Wood,
        UiPanelFrame frame = UiPanelFrame.Default)
    {
        // Soft drop shadow
        sb.Draw(_pixel, new Rectangle(rect.X + 5, rect.Y + 6, rect.Width, rect.Height), new Color(0, 0, 0, 130));

        if (surface == UiPanelSurface.Parchment)
        {
            // Dark carved wood backing underneath the organic torn parchment edges
            DrawTiledSurface(sb, _woodTex, rect, _hasExternalWood ? new Color(68, 60, 52, 246) : Color.White, 384);
            bool hasFrameArt = TryGetPanelFrame(rect, frame, out var parchmentFrame, out var parchmentFrameRect);
            if (!hasFrameArt)
                DrawCarvedFrame(sb, rect, warmBorder);

            var inner = new Rectangle(rect.X + 10, rect.Y + 10, Math.Max(1, rect.Width - 20), Math.Max(1, rect.Height - 20));
            DrawParchmentSheet(sb, inner, new Color(236, 224, 198, 255));

            if (hasFrameArt)
                DrawNineSlice(sb, parchmentFrame, parchmentFrameRect, Color.White, drawCenter: false);
            return;
        }

        (Texture2D tex, Color tint) = surface switch
        {
            UiPanelSurface.Bark => (_barkTex, _hasExternalBark ? new Color(92, 98, 82, 246) : Color.White),
            UiPanelSurface.Leather => (_leatherTex, _hasExternalLeather ? new Color(128, 110, 96, 246) : Color.White),
            UiPanelSurface.Paper => (_paperTex, _hasExternalPaper ? new Color(118, 108, 90, 246) : Color.White),
            _ => (_woodTex, _hasExternalWood ? new Color(104, 96, 86, 246) : Color.White),
        };

        DrawTiledSurface(sb, tex, rect, tint, 384);

        // Inner dark bevel along edges for carved depth
        sb.Draw(_pixel, new Rectangle(rect.X, rect.Y, rect.Width, 6), new Color(4, 7, 5, 165));
        sb.Draw(_pixel, new Rectangle(rect.X, rect.Bottom - 6, rect.Width, 6), new Color(4, 7, 5, 185));
        sb.Draw(_pixel, new Rectangle(rect.X, rect.Y, 6, rect.Height), new Color(4, 7, 5, 145));
        sb.Draw(_pixel, new Rectangle(rect.Right - 6, rect.Y, 6, rect.Height), new Color(4, 7, 5, 145));

        if (TryGetPanelFrame(rect, frame, out var framePiece, out var frameRect))
            DrawNineSlice(sb, framePiece, frameRect, Color.White, drawCenter: false);
        else
            DrawCarvedFrame(sb, rect, warmBorder);
    }

    // The 16 px vine frames straddle the panel edge so they do not cover content laid out near it.
    private const int LargeFrameOutset = 6;

    /// <summary>
    /// Generated vine/wood frame for a panel: the dialogue box frame, the large panel frame (both drawn
    /// slightly outside the panel), or the thin stone plate edge for short strips (prompts, toasts) where a
    /// 16 px border would swallow the text.
    /// </summary>
    private bool TryGetPanelFrame(Rectangle rect, UiPanelFrame frame, out UiAtlasRegion piece, out Rectangle frameRect)
    {
        string pieceId = frame == UiPanelFrame.Dialogue
            ? "dialogue_box"
            : rect.Width >= 128 && rect.Height >= 96 ? "panel_large" : "tooltip";

        frameRect = rect;
        if (pieceId != "tooltip")
            frameRect.Inflate(LargeFrameOutset, LargeFrameOutset);

        return TryGetFramePiece(pieceId, out piece) && piece.Slice is not null;
    }

    private bool TryGetFramePiece(string pieceId, out UiAtlasRegion piece)
    {
        if (_hudAtlas is not null && _hudAtlas.TryGet(pieceId, out piece))
            return true;
        piece = default;
        return false;
    }

    /// <summary>
    /// Draws the aged folded parchment sheet (with organic torn transparent edges when loaded from Content/UI/Textures).
    /// </summary>
    public void DrawParchmentSheet(SpriteBatch sb, Rectangle rect, Color? tint = null)
    {
        Color c = tint ?? (_hasExternalParchment ? new Color(232, 220, 194, 255) : new Color(172, 158, 126, 248));
        if (_hasExternalParchment)
        {
            sb.Draw(_parchmentTex, new Rectangle(rect.X + 3, rect.Y + 4, rect.Width, rect.Height), new Color(0, 0, 0, 95));

            // The sheet's torn edges are transparent up to ~5% of its width and ~4% of its height.
            // A matching paper underlay keeps text near the margins on solid paper, while the
            // outermost torn band still reveals the carved wood behind it.
            if (_hasExternalPaper)
            {
                int padX = rect.Width * 26 / 640;
                int padY = rect.Height * 16 / 480;
                var underlay = new Rectangle(rect.X + padX, rect.Y + padY, rect.Width - padX * 2, rect.Height - padY * 2);
                DrawTiledSurface(sb, _paperTex, underlay, new Color(246, 250, 238, 255), 320);
            }

            sb.Draw(_parchmentTex, rect, c);
        }
        else
        {
            DrawTiledSurface(sb, _paperTex, rect, c, 320);
        }
    }

    /// <summary>Draws a rounded keycap face from the aged paper texture.</summary>
    public void DrawKeycapPaper(SpriteBatch sb, Rectangle rect, Color tint)
    {
        const int cornerRadius = 2;
        for (int row = 0; row < rect.Height; row++)
        {
            int distanceToEdge = Math.Min(row, rect.Height - 1 - row);
            float dy = cornerRadius - distanceToEdge - 0.5f;
            int inset = distanceToEdge >= cornerRadius
                ? 0
                : Math.Clamp((int)MathF.Ceiling(cornerRadius - MathF.Sqrt(Math.Max(0f, (cornerRadius * cornerRadius) - (dy * dy)))), 0, cornerRadius);
            int sourceY = Math.Clamp((int)MathF.Round((row / (float)Math.Max(1, rect.Height - 1)) * (_paperTex.Height - 24)), 0, _paperTex.Height - 24);
            var source = new Rectangle(0, sourceY, _paperTex.Width, 24);
            var destination = new Rectangle(rect.X + inset, rect.Y + row, Math.Max(0, rect.Width - inset * 2), 1);
            if (destination.Width > 0)
                sb.Draw(_paperTex, destination, source, tint);
        }
    }

    public void DrawSlotFrame(SpriteBatch sb, Rectangle rect, bool selected, Color accentBorder, bool recessed = true)
    {
        sb.Draw(_pixel, rect, recessed ? new Color(10, 15, 12, 232) : new Color(18, 26, 20, 220));
        sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, 3), new Color(0, 0, 0, 120));
        sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, 3, rect.Height - 4), new Color(0, 0, 0, 95));

        Color border = selected ? AmberBright : accentBorder;
        DrawRectBorder(sb, rect, selected ? 2 : 1, border);

        if (selected)
        {
            // Premultiplied (SpriteBatch uses AlphaBlend): new Color(r, g, b, a) would add the full RGB and wash out the text.
            sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), new Color(214, 174, 88) * (34f / 255f));
            DrawTooltipCornerOrnament(sb, rect.X + 1, rect.Y + 1, 1, 1, AmberBright);
            DrawTooltipCornerOrnament(sb, rect.Right - 2, rect.Y + 1, -1, 1, AmberBright);
            DrawTooltipCornerOrnament(sb, rect.X + 1, rect.Bottom - 2, 1, -1, AmberBright);
            DrawTooltipCornerOrnament(sb, rect.Right - 2, rect.Bottom - 2, -1, -1, AmberBright);
        }
    }

    public void DrawDivider(SpriteBatch sb, int x, int y, int width, Color? color = null)
    {
        Color c = color ?? new Color(156, 126, 68, 190);
        int mid = x + width / 2;
        sb.Draw(_pixel, new Rectangle(x, y, width / 2 - 8, 1), c * 0.65f);
        sb.Draw(_pixel, new Rectangle(mid + 8, y, width / 2 - 8, 1), c * 0.65f);
        sb.Draw(_pixel, new Rectangle(mid - 3, y - 2, 6, 5), c);
        sb.Draw(_pixel, new Rectangle(mid - 1, y - 3, 2, 7), color ?? AmberBright);
    }

    /// <summary>
    /// Renders a Diablo IV-style alive, realistic circular liquid orb with dynamic undulating wave simulation,
    /// internal luminescence, rising bubbles/embers, spherical 3D glass specular volume, and heavy carved bezel.
    /// All rendering is strictly clipped and contained within the circular boundary (no outside leakage).
    /// </summary>
}
