using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Progression;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private void DrawSkillRootTreeCanvas(
        SpriteBatch sb,
        RpgSessionController rpg,
        ClassDefinition? cls,
        Color elementAccent,
        SkillTreeScreenLayout layout,
        Point virtualCursor)
    {
        var canvas = layout.Canvas;
        _ui.DrawSlotFrame(sb, canvas, selected: false, Color.Lerp(new Color(86, 102, 82), elementAccent, 0.35f), recessed: true);

        // Subtle tree header + branch labels
        string treeHeader = _text.Get("ui.skill.tree_section");
        var thm = _font.Measure(treeHeader, 0.50f);
        _font.Draw(sb, treeHeader, new Vector2(canvas.Center.X - thm.X * 0.5f, canvas.Y + 8), AmazoniaUiTheme.AmberFillet, 0.50f);

        if (cls is null)
        {
            string notice = _text.Get("ui.skill.no_class_notice");
            var lines = WrapText(notice, canvas.Width - 80, 0.58f);
            int ny = canvas.Center.Y - lines.Count * 14;
            for (int i = 0; i < lines.Count; i++)
            {
                var lm = _font.Measure(lines[i], 0.58f);
                _font.Draw(sb, lines[i], new Vector2(canvas.Center.X - lm.X * 0.5f, ny + i * 26), AmazoniaUiTheme.TextSubtle, 0.58f);
            }
            return;
        }

        // Branch labels share the header row: sides have no fixed meaning between paths (V61/D11).
        string leftBranch = _text.Get("ui.skill.branch_left");
        string rightBranch = _text.Get("ui.skill.branch_right");
        _font.Draw(sb, leftBranch, new Vector2(canvas.X + 16, canvas.Y + 11), AmazoniaUiTheme.TextSubtle * 0.85f, 0.38f);
        var rbm = _font.Measure(rightBranch, 0.38f);
        _font.Draw(sb, rightBranch, new Vector2(canvas.Right - 16 - rbm.X, canvas.Y + 11), AmazoniaUiTheme.TextSubtle * 0.85f, 0.38f);

        var layouts = GetSkillTreeNodeLayouts(rpg);
        EnsureSkillTreeScrollOpened(rpg);
        float scroll = _skillTreeScroll.Position;
        var treeViewport = layout.TreeViewport;
        var abilities = rpg.PlayerActor.Abilities;

        // Everything of the tree is clipped to the scroll viewport (owner: scroll, never shrink).
        BeginTreeClip(sb, treeViewport);

        // 1. Trunk and per-Grau branches behind the cards. Every node hangs from the root (V61/D3), so the lines follow
        //    the Grau rows: a trunk down the centre from the root card, a branch from the trunk to each card of the row.
        //    They are drawn even when the root is scrolled out of view (clipped).
        DrawSkillTreeTrunk(sb, rpg, layout, layouts, elementAccent, scroll);

        // 2. Node cards (original card size and fonts: 196 × 86, name 0.44 on two lines, pill 0.34)
        for (int i = 0; i < layouts.Count; i++)
        {
            var nodeLayout = layouts[i];
            var node = nodeLayout.Node;
            var rect = TreeNodeRect(layout, nodeLayout);
            if (!rect.Intersects(treeViewport) || !rpg.Data.Skills.TryGetValue(node.SkillId, out var skill))
                continue;

            bool unlocked = IsTreeNodeUnlocked(rpg, node);
            string? blockReason = null;
            bool unlockable = !unlocked && SkillTreeService.CanUnlockNode(rpg.Progression, node.Id, rpg.Data, out blockReason);
            bool exclusiveLocked = !unlocked && string.Equals(blockReason, "exclusive_tier_already_chosen", StringComparison.Ordinal);
            bool hovered = treeViewport.Contains(virtualCursor) && rect.Contains(virtualCursor);

            Color frameBorder = unlocked
                ? Color.Lerp(AmazoniaUiTheme.AmberBright, elementAccent, 0.35f)
                : unlockable
                    ? new Color(112, 232, 156)
                    : exclusiveLocked
                        ? new Color(116, 74, 72, 180)
                        : new Color(76, 86, 78, 190);

            if (unlocked || hovered)
            {
                Color glowTint = unlocked ? elementAccent * (hovered ? 0.32f : 0.16f) : frameBorder * 0.22f;
                sb.Draw(_ui.Glow, new Rectangle(rect.X - 10, rect.Y - 10, rect.Width + 20, rect.Height + 20), glowTint);
            }

            _ui.DrawItemSlot(sb, rect, selected: hovered, frameBorder, hovered);

            // Left framed skill icon inside the node card
            var iconBox = new Rectangle(rect.X + 12, rect.Y + 19, 48, 48);
            sb.Draw(_pixel, iconBox, new Color(10, 14, 12, 210));
            _ui.DrawRectBorder(sb, iconBox, 1, frameBorder * 0.85f);
            Color iconTint = unlocked
                ? Color.White
                : unlockable
                    ? Color.White * 0.88f
                    : exclusiveLocked
                        ? Color.Gray * 0.32f
                        : Color.Gray * 0.50f;
            DrawSkillIcon(sb, skill, new Rectangle(iconBox.X + 5, iconBox.Y + 5, 38, 38), iconTint);

            // Right side: skill name (two lines), kind tag (D10), status pill + Sap cost
            int textX = iconBox.Right + 10;
            int textW = rect.Right - textX - 10;
            Color nameColor = unlocked
                ? AmazoniaUiTheme.AmberBright
                : unlockable
                    ? AmazoniaUiTheme.TextPrimary
                    : AmazoniaUiTheme.TextSubtle * 0.78f;

            var nameLines = WrapText(skill.DisplayName, textW, 0.44f);
            int ny = rect.Y + 13;
            for (int l = 0; l < Math.Min(nameLines.Count, 2); l++)
                _font.Draw(sb, nameLines[l], new Vector2(textX, ny + l * 16), nameColor, 0.44f);

            if (nodeLayout.KindTag is { } kindTag)
                _font.Draw(sb, Truncate(kindTag, textW, 0.34f), new Vector2(textX, rect.Y + 45), new Color(118, 242, 174) * 0.85f, 0.34f);

            int equippedSlot = unlocked && abilities is not null ? abilities.FindHotbarSlot(skill.Id) : -1;
            string pillText;
            Color pillColor;
            if (equippedSlot >= 0)
            {
                pillText = _numbers.Template("ui.skill.status_equipped", UiNumberFormat.Integer(equippedSlot + 1));
                pillColor = AmazoniaUiTheme.AmberBright;
            }
            else if (unlocked)
            {
                pillText = _text.Get("ui.skill.status_unlocked");
                pillColor = new Color(122, 232, 162);
            }
            else if (unlockable)
            {
                pillText = _text.Get("ui.skill.status_unlockable");
                pillColor = new Color(118, 242, 168);
            }
            else if (exclusiveLocked)
            {
                pillText = _text.Get("ui.skill.status_exclusive");
                pillColor = new Color(214, 118, 112);
            }
            else
            {
                pillText = _treeTierLabels[nodeLayout.TierIndex];
                pillColor = AmazoniaUiTheme.TextSubtle;
            }

            var pm = _font.Measure(pillText, 0.34f);
            var pillRect = new Rectangle(textX, rect.Bottom - 26, Math.Min(textW, (int)pm.X + 10), 15);
            sb.Draw(_pixel, pillRect, pillColor * 0.16f);
            _ui.DrawRectBorder(sb, pillRect, 1, pillColor * 0.65f);
            _font.Draw(sb, pillText, new Vector2(pillRect.X + 5, pillRect.Y + 2), pillColor, 0.34f);

            if (skill.SapCost > 0f)
            {
                string sapStr = UiNumberFormat.Whole(skill.SapCost);
                var sm = _font.Measure(sapStr, 0.36f);
                _font.Draw(sb, sapStr, new Vector2(rect.Right - sm.X - 10, rect.Bottom - 25), AmazoniaUiTheme.SapBright, 0.36f);
            }

            // Point cost tag on the top edge of the card (the Grau 14 apex costs 2, V61)
            if (nodeLayout.CostTag is { } costTag)
            {
                var cm = _font.Measure(costTag, 0.34f);
                var costRect = new Rectangle(rect.Right - (int)cm.X - 22, rect.Y - 8, (int)cm.X + 10, 16);
                sb.Draw(_pixel, costRect, new Color(26, 20, 8, 236));
                _ui.DrawRectBorder(sb, costRect, 1, AmazoniaUiTheme.AmberBright * 0.85f);
                _font.Draw(sb, costTag, new Vector2(costRect.X + 5, costRect.Y + 2), AmazoniaUiTheme.AmberBright, 0.34f);
            }
        }

        EndTreeClip(sb);

        // 3. Scroll indicators: edge fades + arrows while tiers are hidden above/below, and a slim track.
        DrawSkillTreeScrollIndicators(sb, layout, elementAccent);
    }

    private bool IsTreeNodeUnlocked(RpgSessionController rpg, SkillTreeNodeDefinition node) =>
        rpg.Progression.UnlockedNodeIds.Contains(node.Id) ||
        (rpg.PlayerActor.Abilities?.IsUnlocked(node.SkillId) ?? false);

    /// <summary>
    /// The central trunk from the root card down to the last Grau row, a branch from the trunk to every card, and the
    /// Grau label plate on the trunk, at scroll position <paramref name="scroll"/> (the caller clips them). A branch is
    /// lit when its node is unlocked, green when it can be unlocked now and dim otherwise; a trunk segment is lit when a
    /// node of the row below it is unlocked.
    /// </summary>
    private void DrawSkillTreeTrunk(
        SpriteBatch sb,
        RpgSessionController rpg,
        SkillTreeScreenLayout layout,
        List<TreeNodeLayout> layouts,
        Color elementAccent,
        float scroll)
    {
        int tierCount = _treeTierLevels.Count;
        if (tierCount <= 1)
            return;

        Color lit = Color.Lerp(AmazoniaUiTheme.AmberBright, elementAccent, 0.35f);
        Color open = new Color(110, 224, 152) * 0.88f;
        Color dim = new Color(84, 96, 84) * 0.55f;
        var viewport = layout.TreeViewport;
        int trunkX = layout.TrunkX;
        int segmentTop = layout.Node(0, "root", scroll).Bottom;

        for (int tier = 1; tier < tierCount; tier++)
        {
            bool rowChosen = false;
            bool rowOpen = false;
            int rowY = layout.RowCenterY(tier, scroll);
            var plate = layout.GradeLabel(tier, scroll);
            for (int i = 0; i < layouts.Count; i++)
            {
                if (layouts[i].TierIndex != tier)
                    continue;
                var node = layouts[i].Node;
                bool unlocked = IsTreeNodeUnlocked(rpg, node);
                bool unlockable = !unlocked && SkillTreeService.CanUnlockNode(rpg.Progression, node.Id, rpg.Data, out _);
                rowChosen |= unlocked;
                rowOpen |= unlockable;

                var card = TreeNodeRect(layout, layouts[i]);
                if (rowY < viewport.Top - 4 || rowY > viewport.Bottom + 4)
                    continue;
                Color branchColor = unlocked ? lit : unlockable ? open : dim;
                int fromX = card.Center.X < trunkX ? plate.Left : plate.Right;
                int toX = card.Center.X < trunkX ? card.Right : card.Left;
                DrawHorizontalBranch(sb, fromX, toX, rowY, branchColor, unlocked ? 3 : 2, glow: unlocked);
            }

            Color trunkColor = rowChosen ? lit : rowOpen ? open : dim;
            int trunkThickness = rowChosen ? 3 : 2;
            int top = Math.Max(segmentTop, viewport.Top - 8);
            int bottom = Math.Min(rowY, viewport.Bottom + 8);
            if (bottom > top)
            {
                if (rowChosen)
                    sb.Draw(_pixel, new Rectangle(trunkX - (trunkThickness + 4) / 2, top, trunkThickness + 4, bottom - top), trunkColor * 0.25f);
                sb.Draw(_pixel, new Rectangle(trunkX - trunkThickness / 2, top, trunkThickness, bottom - top), trunkColor);
            }
            segmentTop = rowY;

            // Grau label plate over the trunk
            if (!plate.Intersects(viewport))
                continue;
            bool reached = rpg.Progression.Level >= _treeTierLevels[tier];
            Color labelColor = rowChosen ? AmazoniaUiTheme.AmberBright : reached ? AmazoniaUiTheme.TextPrimary : AmazoniaUiTheme.TextSubtle;
            sb.Draw(_pixel, plate, new Color(12, 18, 14, 236));
            _ui.DrawRectBorder(sb, plate, 1, trunkColor);
            string label = _treeTierLabels[tier];
            var lm = _font.Measure(label, 0.36f);
            _font.Draw(sb, label, new Vector2(plate.Center.X - lm.X * 0.5f, plate.Y + 3), labelColor, 0.36f);
        }
    }

    private void DrawHorizontalBranch(SpriteBatch sb, int fromX, int toX, int y, Color color, int thickness, bool glow)
    {
        int minX = Math.Min(fromX, toX);
        int width = Math.Max(1, Math.Abs(toX - fromX));
        if (glow)
            sb.Draw(_pixel, new Rectangle(minX, y - (thickness + 4) / 2, width, thickness + 4), color * 0.25f);
        sb.Draw(_pixel, new Rectangle(minX, y - thickness / 2, width, thickness), color);
    }

    /// <summary>Edge fades and arrows where tiers are hidden, plus the slim scroll track and its thumb.</summary>
    private void DrawSkillTreeScrollIndicators(SpriteBatch sb, SkillTreeScreenLayout layout, Color elementAccent)
    {
        int tierCount = _skillTreeScroll.TierCount;
        if (tierCount <= SkillTreeScreenLayout.VisibleTiers)
            return;

        var viewport = layout.TreeViewport;
        Color shade = new(8, 12, 10);
        Color accent = Color.Lerp(AmazoniaUiTheme.AmberBright, elementAccent, 0.30f);
        const int fadeHeight = 18;
        if (_skillTreeScroll.CanScrollUp)
        {
            for (int i = 0; i < fadeHeight; i++)
                sb.Draw(_pixel, new Rectangle(viewport.X + 2, viewport.Y + i, viewport.Width - 4, 1), shade * (0.75f * (1f - i / (float)fadeHeight)));
            DrawScrollChevron(sb, layout.ScrollUpArrow, pointsUp: true, accent);
        }
        if (_skillTreeScroll.CanScrollDown)
        {
            for (int i = 0; i < fadeHeight; i++)
                sb.Draw(_pixel, new Rectangle(viewport.X + 2, viewport.Bottom - 1 - i, viewport.Width - 4, 1), shade * (0.75f * (1f - i / (float)fadeHeight)));
            DrawScrollChevron(sb, layout.ScrollDownArrow, pointsUp: false, accent);
        }

        var track = layout.ScrollTrack;
        sb.Draw(_pixel, track, new Color(20, 28, 22, 200));
        sb.Draw(_pixel, layout.ScrollThumb(_skillTreeScroll.Position, tierCount), accent * 0.85f);
    }

    /// <summary>A small solid chevron (triangle) drawn as horizontal pixel rows inside <paramref name="box"/>.</summary>
    private void DrawScrollChevron(SpriteBatch sb, Rectangle box, bool pointsUp, Color color)
    {
        int rows = box.Height / 2 + 1;
        for (int r = 0; r < rows; r++)
        {
            int half = r * box.Width / (2 * rows);
            int y = pointsUp ? box.Y + box.Height / 4 + r : box.Bottom - box.Height / 4 - r;
            sb.Draw(_pixel, new Rectangle(box.Center.X - half - 1, y, half * 2 + 2, 1), color);
        }
    }

    /// <summary>Restarts the UI batch with a scissor test on <paramref name="uiRect"/> (UI space → render target pixels).</summary>
    private void BeginTreeClip(SpriteBatch sb, Rectangle uiRect)
    {
        var device = sb.GraphicsDevice;
        _treeClipPreviousScissor = device.ScissorRectangle;
        var topLeft = Vector2.Transform(new Vector2(uiRect.Left, uiRect.Top), _uiTransform);
        var bottomRight = Vector2.Transform(new Vector2(uiRect.Right, uiRect.Bottom), _uiTransform);
        var pixels = new Rectangle(
            (int)MathF.Floor(topLeft.X),
            (int)MathF.Floor(topLeft.Y),
            (int)MathF.Ceiling(bottomRight.X - topLeft.X),
            (int)MathF.Ceiling(bottomRight.Y - topLeft.Y));
        sb.End();
        device.ScissorRectangle = Rectangle.Intersect(pixels, device.Viewport.Bounds);
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, TreeClipRasterizer, null, _uiTransform);
    }

    private void EndTreeClip(SpriteBatch sb)
    {
        sb.End();
        sb.GraphicsDevice.ScissorRectangle = _treeClipPreviousScissor;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, _uiTransform);
    }

    private static readonly RasterizerState TreeClipRasterizer = new()
    {
        CullMode = CullMode.CullCounterClockwiseFace,
        ScissorTestEnable = true,
    };

    private Rectangle _treeClipPreviousScissor;
}
