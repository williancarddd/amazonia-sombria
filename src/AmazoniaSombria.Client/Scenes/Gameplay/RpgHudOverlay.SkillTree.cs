using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Progression;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private static readonly (string Key, string LabelKey)[] SkillAttributeDefs =
    [
        ("strength", "ui.attr.strength"),
        ("dexterity", "ui.attr.dexterity"),
        ("vitality", "ui.attr.vitality"),
        ("spirit", "ui.attr.spirit"),
    ];

    /// <summary>A node of the player's tree, its tier row and the tags its card shows (its rectangle follows the scroll).</summary>
    /// <param name="CostTag">"2 pontos" on nodes that cost more than one point (the Grau 14 apex, V61); null otherwise.</param>
    /// <param name="KindTag">"Habilidade Passiva" / "Modificador" for non-active nodes (D10); null for actives (they show Sap).</param>
    private readonly record struct TreeNodeLayout(
        SkillTreeNodeDefinition Node,
        int TierIndex,
        string? CostTag,
        string? KindTag);

    private readonly record struct HoveredSkillInfo(
        SkillDefinition Skill,
        SkillTreeNodeDefinition? TreeNode,
        Rectangle AnchorRect);

    private const int ExpectedTreeTiers = 8;
    private const int SkillDragThresholdPx = 6;

    private readonly List<TreeNodeLayout> _treeLayouts = new(ExpectedTreeTiers * 2);
    private readonly List<int> _treeTierLevels = new(ExpectedTreeTiers);
    private readonly List<string> _treeTierLabels = new(ExpectedTreeTiers);
    private readonly List<SkillTreeTierState> _treeTierStates = new(ExpectedTreeTiers);
    private readonly List<SkillDefinition> _externalSkills = new(8);
    private readonly SkillTreeScroll _skillTreeScroll = new();
    private string? _treeLayoutsClassId;
    private string? _skillTreeScrollClassId;
    private bool _skillTreeScrollOpen;

    // Drag-and-drop state for assigning or reordering active skills on the hotbar.
    private string? _dragSkillId;
    private Point _dragOriginPoint;
    private int _dragSourceHotbarSlot = -1;
    private bool _dragActive;

    /// <summary>
    /// Nodes of the player's class tree (tier by required level, column by branch side), with the Grau label of each
    /// tier row (<see cref="_treeTierLabels"/>) and the cost/kind tags of each card. Recomputed only when the class
    /// changes; the rectangles come from <see cref="TreeNodeRect"/> at the current scroll position, so drawing, hover
    /// and click always agree.
    /// </summary>
    private List<TreeNodeLayout> GetSkillTreeNodeLayouts(RpgSessionController rpg)
    {
        string? classId = rpg.Progression.ClassId;
        if (string.Equals(_treeLayoutsClassId, classId, StringComparison.Ordinal))
            return _treeLayouts;

        _treeLayoutsClassId = classId;
        _treeLayouts.Clear();
        _treeTierLevels.Clear();
        _treeTierLabels.Clear();
        if (string.IsNullOrEmpty(classId))
            return _treeLayouts;

        var classNodes = rpg.Data.SkillTreeNodes.Values
            .Where(n => string.Equals(n.ClassId, classId, StringComparison.Ordinal))
            .OrderBy(n => n.RequiredLevel)
            .ThenBy(n => n.BranchSide, StringComparer.Ordinal)
            .ToArray();
        var tiers = classNodes.Select(n => n.RequiredLevel).Distinct().OrderBy(l => l).ToArray();
        foreach (int level in tiers)
        {
            _treeTierLevels.Add(level);
            _treeTierLabels.Add(_numbers.Template("ui.skill.level_tag", _text.Get("ui.hud.level"), UiNumberFormat.Integer(level)));
        }

        foreach (var node in classNodes)
        {
            int tierIdx = Array.IndexOf(tiers, node.RequiredLevel);
            string? costTag = node.PointCost > 1
                ? _numbers.Template("ui.skill.cost_points", UiNumberFormat.Integer(node.PointCost))
                : null;
            string? kindTag = rpg.Data.Skills.TryGetValue(node.SkillId, out var skill)
                ? skill.SkillKind switch
                {
                    SkillEffectCatalog.PassiveKind => _text.Get("ui.skill.kind_passive"),
                    SkillEffectCatalog.ModifierKind => _text.Get("ui.skill.kind_modifier"),
                    _ => null,
                }
                : null;
            _treeLayouts.Add(new TreeNodeLayout(node, tierIdx, costTag, kindTag));
        }
        return _treeLayouts;
    }

    /// <summary>The card of <paramref name="entry"/> at the current scroll position.</summary>
    private Rectangle TreeNodeRect(SkillTreeScreenLayout layout, in TreeNodeLayout entry) =>
        layout.Node(entry.TierIndex, entry.Node.BranchSide, _skillTreeScroll.Position);

    /// <summary>
    /// The first time the tree is shown after opening (or after the path changes), scrolls so the first Grau with a
    /// node the player can unlock now (or else the last chosen one) is in view.
    /// </summary>
    private void EnsureSkillTreeScrollOpened(RpgSessionController rpg)
    {
        var layouts = GetSkillTreeNodeLayouts(rpg);
        if (_skillTreeScrollOpen && string.Equals(_skillTreeScrollClassId, _treeLayoutsClassId, StringComparison.Ordinal))
            return;

        _skillTreeScrollOpen = true;
        _skillTreeScrollClassId = _treeLayoutsClassId;
        _treeTierStates.Clear();
        for (int t = 0; t < _treeTierLevels.Count; t++)
            _treeTierStates.Add(SkillTreeTierState.Locked);
        for (int i = 0; i < layouts.Count; i++)
        {
            var node = layouts[i].Node;
            int tier = layouts[i].TierIndex;
            if (IsTreeNodeUnlocked(rpg, node))
                _treeTierStates[tier] = SkillTreeTierState.Chosen;
            else if (_treeTierStates[tier] == SkillTreeTierState.Locked &&
                     SkillTreeService.CanUnlockNode(rpg.Progression, node.Id, rpg.Data, out _))
                _treeTierStates[tier] = SkillTreeTierState.Available;
        }

        _skillTreeScroll.Open(_treeTierLevels.Count, SkillTreeScroll.FocusTier(_treeTierStates));
    }

    /// <summary>Called by the scene every frame while the Raízes do Caminho are open: eases the tree scroll.</summary>
    public void UpdateSkillTreeScroll(float realDeltaSeconds) => _skillTreeScroll.Update(realDeltaSeconds);

    /// <summary>Forgets the scroll and any active skill drag when the screen closes.</summary>
    private void NoteSkillTreeClosed()
    {
        _skillTreeScrollOpen = false;
        ClearSkillDrag();
    }

    private void ClearSkillDrag()
    {
        _dragSkillId = null;
        _dragSourceHotbarSlot = -1;
        _dragActive = false;
    }

    /// <summary>Mouse wheel or the fixed W/S / arrow keys (V26) scroll the tree one tier.</summary>
    private void HandleSkillTreeScroll(in InputFrame input)
    {
        int step = 0;
        bool fromKeys = false;
        if (input.ScrollDelta != 0)
            step = input.ScrollDelta > 0 ? -1 : 1;
        else if (input.IsPressed(GameAction.NavigateUp))
            (step, fromKeys) = (-1, true);
        else if (input.IsPressed(GameAction.NavigateDown))
            (step, fromKeys) = (1, true);

        if (step != 0 && _skillTreeScroll.ScrollBy(step) && fromKeys)
            _events.Publish(new UiFeedback(UiSound.Click));
    }

    /// <summary>Village gifts and mastery skills the player holds (same element mastery first). Refills a reused list.</summary>
    private List<SkillDefinition> CollectExternalSkills(RpgSessionController rpg)
    {
        _externalSkills.Clear();
        if (rpg.PlayerActor.Abilities is null)
            return _externalSkills;

        foreach (string skillId in rpg.PlayerActor.Abilities.UnlockedSkills)
        {
            if (!rpg.Data.Skills.TryGetValue(skillId, out var sk))
                continue;
            if (string.Equals(sk.GrantSource, "skill_tree", StringComparison.OrdinalIgnoreCase))
                continue;
            _externalSkills.Add(sk);
        }

        _externalSkills.Sort(static (a, b) =>
        {
            bool aMastery = string.Equals(a.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase);
            bool bMastery = string.Equals(b.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase);
            if (aMastery != bMastery)
                return aMastery ? -1 : 1;
            return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
        });
        return _externalSkills;
    }

    /// <summary>The tree node whose visible card is under <paramref name="mouse"/> (scrolled coordinates), or -1.</summary>
    private int HitTestTreeNode(RpgSessionController rpg, SkillTreeScreenLayout layout, Point mouse)
    {
        var treeLayouts = GetSkillTreeNodeLayouts(rpg);
        for (int i = 0; i < treeLayouts.Count; i++)
        {
            if (layout.HitsNode(mouse, treeLayouts[i].TierIndex, treeLayouts[i].Node.BranchSide, _skillTreeScroll.Position))
                return i;
        }
        return -1;
    }

    private HoveredSkillInfo? HitTestSkillTreeSkill(RpgSessionController rpg, SkillTreeScreenLayout layout, Point mouse)
    {
        var treeLayouts = GetSkillTreeNodeLayouts(rpg);
        int hitNode = HitTestTreeNode(rpg, layout, mouse);
        if (hitNode >= 0 && rpg.Data.Skills.TryGetValue(treeLayouts[hitNode].Node.SkillId, out var hitSkill))
            return new HoveredSkillInfo(hitSkill, treeLayouts[hitNode].Node, TreeNodeRect(layout, treeLayouts[hitNode]));

        var externals = CollectExternalSkills(rpg);
        int gift = layout.HitTestGift(mouse, externals.Count);
        if (gift >= 0)
            return new HoveredSkillInfo(externals[gift], null, layout.GiftCell(gift));

        int slot = layout.HitTestHotbar(mouse);
        if (slot >= 0 &&
            rpg.PlayerActor.Abilities is { } abilities &&
            abilities.Hotbar[slot] is { } eqId &&
            rpg.Data.Skills.TryGetValue(eqId, out var equipped))
        {
            SkillTreeNodeDefinition? matchingNode = null;
            for (int i = 0; i < treeLayouts.Count; i++)
            {
                if (string.Equals(treeLayouts[i].Node.SkillId, eqId, StringComparison.Ordinal))
                {
                    matchingNode = treeLayouts[i].Node;
                    break;
                }
            }
            return new HoveredSkillInfo(equipped, matchingNode, layout.HotbarCell(slot));
        }

        return null;
    }

    private bool HandleSkillTreeInput(RpgSessionController rpg, in InputFrame input, SkillTreeScreenLayout layout, Point mouse, bool clicked)
    {
        var abilities = rpg.PlayerActor.Abilities;
        var attrs = rpg.PlayerActor.Attributes;

        if (rpg.IsDevMode && clicked && layout.DevSwitchButton.Contains(mouse))
        {
            rpg.ActiveModal = RpgModalKind.ClassSelection;
            rpg.ModalSelectionIndex = 0;
            NoteSkillTreeClosed();
            _events.Publish(new UiFeedback(UiSound.Select));
            return true;
        }

        EnsureSkillTreeScrollOpened(rpg);
        HandleSkillTreeScroll(in input);

        // Pressing a skill key while hovering any unlocked active skill equips it straight into that hotbar slot.
        int assignSlot = HotbarModel.PressedSkillSlot(in input);
        var hoveredSkill = HitTestSkillTreeSkill(rpg, layout, mouse);
        if (assignSlot >= 0)
        {
            if (hoveredSkill is { } hs &&
                abilities is not null &&
                abilities.IsUnlocked(hs.Skill.Id) &&
                rpg.TryAssignHotbarSlot(assignSlot, hs.Skill.Id))
            {
                rpg.ShowToast(_numbers.Template("ui.skill.hotbar_assigned", UiNumberFormat.Integer(assignSlot + 1)));
                _events.Publish(new UiFeedback(UiSound.Confirm));
            }
            else
            {
                _events.Publish(new UiFeedback(UiSound.Error));
            }
            return true;
        }

        // Drag-and-drop: hold left mouse on any unlocked active skill (tree node, gift, or hotbar slot) and drop onto a hotbar slot.
        bool suppressClick = false;
        if (abilities is not null && HandleSkillTreeDrag(rpg, abilities, in input, layout, mouse, out suppressClick))
            return true;

        if (!clicked || suppressClick)
            return true;

        // 1. Attribute rows (+1 allocation)
        int attribute = layout.HitTestAttribute(mouse);
        if (attrs is not null && attribute >= 0)
        {
            bool allocated = rpg.TryAllocatePlayerAttribute(SkillAttributeDefs[attribute].Key);
            _events.Publish(new UiFeedback(allocated ? UiSound.Confirm : UiSound.Error));
            return true;
        }

        if (abilities is null)
            return true;

        // 2. Skill tree nodes (unlock if locked; unlocked active skills can be dragged or clicked)
        var treeLayouts = GetSkillTreeNodeLayouts(rpg);
        int hitNode = HitTestTreeNode(rpg, layout, mouse);
        if (hitNode >= 0)
        {
            var node = treeLayouts[hitNode].Node;
            bool unlocked = rpg.Progression.UnlockedNodeIds.Contains(node.Id) || abilities.IsUnlocked(node.SkillId);

            if (unlocked)
            {
                if (!rpg.IsActiveSkill(node.SkillId))
                    _events.Publish(new UiFeedback(UiSound.Click));
                return true;
            }

            _events.Publish(new UiFeedback(rpg.TryUnlockSkillNode(node.Id) ? UiSound.Confirm : UiSound.Error));
            return true;
        }

        // 3. External skills (Gifts / Mastery)
        var externals = CollectExternalSkills(rpg);
        int gift = layout.HitTestGift(mouse, externals.Count);
        if (gift >= 0)
        {
            var sk = externals[gift];
            if (!rpg.IsActiveSkill(sk.Id))
                _events.Publish(new UiFeedback(UiSound.Click));
        }

        return true;
    }

    private bool HandleSkillTreeDrag(
        RpgSessionController rpg,
        AbilitySetComponent abilities,
        in InputFrame input,
        SkillTreeScreenLayout layout,
        Point mouse,
        out bool suppressClick)
    {
        suppressClick = false;

        if (input.IsPressed(GameAction.UiClick) && _dragSkillId is null)
        {
            if (TryPickDraggableSkill(rpg, abilities, layout, mouse, out string? skillId, out int sourceSlot))
            {
                _dragSkillId = skillId;
                _dragSourceHotbarSlot = sourceSlot;
                _dragOriginPoint = mouse;
                _dragActive = false;
                // Consume the press for unlocked active skills so we resolve click vs drag cleanly on release.
                suppressClick = true;
                return false;
            }
        }

        if (_dragSkillId is null)
            return false;

        if (input.IsHeld(GameAction.UiClick))
        {
            if (!_dragActive)
            {
                int dx = mouse.X - _dragOriginPoint.X;
                int dy = mouse.Y - _dragOriginPoint.Y;
                if (dx * dx + dy * dy >= SkillDragThresholdPx * SkillDragThresholdPx)
                    _dragActive = true;
            }
            return _dragActive;
        }

        // Mouse released (or no longer held): finish drag or fall back to quick-click cycle.
        string draggedId = _dragSkillId;
        int fromSlot = _dragSourceHotbarSlot;
        bool wasDragging = _dragActive;
        ClearSkillDrag();

        if (wasDragging)
        {
            int targetSlot = layout.HitTestHotbar(mouse);
            if (targetSlot is >= 0 and < HotbarModel.SkillSlotCount)
            {
                string? displacedId = abilities.Hotbar[targetSlot];
                if (rpg.TryAssignHotbarSlot(targetSlot, draggedId))
                {
                    if (fromSlot is >= 0 and < HotbarModel.SkillSlotCount && fromSlot != targetSlot
                        && !string.IsNullOrEmpty(displacedId)
                        && !string.Equals(displacedId, draggedId, StringComparison.Ordinal))
                    {
                        rpg.TryAssignHotbarSlot(fromSlot, displacedId);
                    }

                    rpg.ShowToast(_numbers.Template("ui.skill.hotbar_assigned", UiNumberFormat.Integer(targetSlot + 1)));
                    _events.Publish(new UiFeedback(UiSound.Confirm));
                }
                else
                {
                    _events.Publish(new UiFeedback(UiSound.Error));
                }
            }
            else
            {
                _events.Publish(new UiFeedback(UiSound.Click));
            }
            return true;
        }

        // Quick click without dragging: keep cycling for tree/gift nodes if user prefers a single tap.
        if (fromSlot < 0)
            CycleSkillHotbarSlot(rpg, abilities, draggedId);
        return true;
    }

    private bool TryPickDraggableSkill(
        RpgSessionController rpg,
        AbilitySetComponent abilities,
        SkillTreeScreenLayout layout,
        Point mouse,
        out string? skillId,
        out int sourceHotbarSlot)
    {
        skillId = null;
        sourceHotbarSlot = -1;

        int hotbarSlot = layout.HitTestHotbar(mouse);
        if (hotbarSlot is >= 0 and < HotbarModel.SkillSlotCount
            && abilities.Hotbar[hotbarSlot] is { } eqId
            && rpg.IsActiveSkill(eqId))
        {
            skillId = eqId;
            sourceHotbarSlot = hotbarSlot;
            return true;
        }

        var treeLayouts = GetSkillTreeNodeLayouts(rpg);
        int hitNode = HitTestTreeNode(rpg, layout, mouse);
        if (hitNode >= 0)
        {
            var node = treeLayouts[hitNode].Node;
            bool unlocked = rpg.Progression.UnlockedNodeIds.Contains(node.Id) || abilities.IsUnlocked(node.SkillId);
            if (unlocked && rpg.IsActiveSkill(node.SkillId))
            {
                skillId = node.SkillId;
                return true;
            }
            return false;
        }

        var externals = CollectExternalSkills(rpg);
        int gift = layout.HitTestGift(mouse, externals.Count);
        if (gift >= 0 && rpg.IsActiveSkill(externals[gift].Id))
        {
            skillId = externals[gift].Id;
            return true;
        }

        return false;
    }

    private CursorState GetSkillTreeCursor(RpgSessionController rpg, SkillTreeScreenLayout layout, Point mouse)
    {
        if (_dragActive)
            return CursorState.Interact;

        if (rpg.IsDevMode && layout.DevSwitchButton.Contains(mouse))
            return CursorState.Hover;

        if (layout.HitTestAttribute(mouse) >= 0)
            return rpg.Progression.UnspentAttributePoints > 0 ? CursorState.Hover : CursorState.Blocked;

        if (HitTestSkillTreeSkill(rpg, layout, mouse) is not { } hs)
            return CursorState.Default;

        if (hs.TreeNode is { } node && rpg.PlayerActor.Abilities is { } abilities)
        {
            bool unlocked = rpg.Progression.UnlockedNodeIds.Contains(node.Id) || abilities.IsUnlocked(node.SkillId);
            if (!unlocked)
                return SkillTreeService.CanUnlockNode(rpg.Progression, node.Id, rpg.Data, out _)
                    ? CursorState.Interact
                    : CursorState.Blocked;
        }

        return CursorState.Hover;
    }

    private void DrawSkillTreeVisual(SpriteBatch sb, RpgSessionController rpg, SkillTreeScreenLayout layout, UiViewport viewport, Point virtualCursor)
    {
        EnsureSkillTreeScrollOpened(rpg);
        var panel = layout.Panel;
        int x = panel.X, y = panel.Y, w = panel.Width, h = panel.Height;
        ClassDefinition? cls = !string.IsNullOrEmpty(rpg.Progression.ClassId) && rpg.Data.Classes.TryGetValue(rpg.Progression.ClassId, out var c)
            ? c
            : null;
        Color elementAccent = ResolveElementColor(rpg, cls?.ElementId);

        // Header: element emblem + title + class name + points summary
        int titleX = x + 28;
        if (cls is not null)
        {
            _ui.DrawIcon(sb, cls.ElementId, new Rectangle(x + 26, y + 16, 34, 34), Color.White);
            titleX = x + 68;
        }

        string headerTitle = cls is not null
            ? _numbers.Template("ui.skill.header_with_path", _text.Get("ui.panel.skill_tree"), cls.DisplayName)
            : _text.Get("ui.panel.skill_tree");
        _font.Draw(sb, headerTitle, new Vector2(titleX, y + 15), AmazoniaUiTheme.AmberBright, 0.78f);

        string subStats = _numbers.Template("ui.skill.points_summary",
            _text.Get("ui.hud.level"), UiNumberFormat.Integer(rpg.Progression.Level),
            _text.Get("ui.skill.points_attr"), UiNumberFormat.Integer(rpg.Progression.UnspentAttributePoints),
            _text.Get("ui.skill.points_skill"), UiNumberFormat.Integer(rpg.Progression.UnspentSkillPoints));
        _font.Draw(sb, subStats, new Vector2(titleX, y + 43), AmazoniaUiTheme.TextSubtle, 0.46f);

        if (rpg.IsDevMode)
        {
            var devBtn = layout.DevSwitchButton;
            bool devHover = devBtn.Contains(virtualCursor);
            _ui.DrawButtonFrame(sb, devBtn, devHover);
            string devLabel = _text.Get("ui.dev.switch_path");
            var dm = _font.Measure(devLabel, 0.43f);
            _font.Draw(sb, devLabel, new Vector2(devBtn.Center.X - dm.X * 0.5f, devBtn.Y + 6),
                devHover ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.43f);
        }

        _ui.DrawDivider(sb, x + 26, y + 68, w - 52, Color.Lerp(AmazoniaUiTheme.AmberFillet, elementAccent, 0.45f));

        // LEFT COLUMN: 1) Attributes  2) Village Gifts & Mastery  3) Active Hotbar
        DrawSkillAttributesColumn(sb, rpg, layout, virtualCursor);
        DrawSkillExternalGrid(sb, rpg, layout, virtualCursor);
        DrawSkillHotbarPreview(sb, rpg, layout, virtualCursor);

        // RIGHT COLUMN: Interactive bifurcated Root Tree
        DrawSkillRootTreeCanvas(sb, rpg, cls, elementAccent, layout, virtualCursor);

        // Footer controls hint
        string hint = _keys.Hint(ControlHints.SkillTree);
        _font.Draw(sb, Truncate(hint, w - 56, 0.43f), new Vector2(x + 28, layout.FooterY), AmazoniaUiTheme.TextSubtle, 0.43f);

        // Floating tooltip on hover (suppressed while dragging a skill so drop targets stay clear)
        if (_dragActive && _dragSkillId is not null && rpg.Data.Skills.TryGetValue(_dragSkillId, out var draggedSkill))
        {
            DrawDraggedSkillGhost(sb, rpg, draggedSkill, virtualCursor);
        }
        else
        {
            int hoveredAttribute = layout.HitTestAttribute(virtualCursor);
            if (hoveredAttribute >= 0)
                _ui.DrawSimpleTooltip(sb, _font, virtualCursor,
                    _text.Get(SkillAttributeDefs[hoveredAttribute].LabelKey),
                    _text.Get($"ui.attr.tip.{SkillAttributeDefs[hoveredAttribute].Key}"), viewport.Width, viewport.Height);
            else if (HitTestSkillTreeSkill(rpg, layout, virtualCursor) is { } hovered)
                DrawSkillTooltipCard(sb, rpg, hovered, viewport);
        }
    }

    private void DrawSkillAttributesColumn(SpriteBatch sb, RpgSessionController rpg, SkillTreeScreenLayout layout, Point virtualCursor)
    {
        int leftX = layout.LeftX;
        int titleY = layout.AttributesTitleY;
        _font.Draw(sb, _text.Get("ui.bag.attributes_title"), new Vector2(leftX, titleY), AmazoniaUiTheme.AmberFillet, 0.54f);
        if (rpg.Progression.UnspentAttributePoints > 0)
        {
            string badge = UiNumberFormat.Signed(rpg.Progression.UnspentAttributePoints);
            var bm = _font.Measure(badge, 0.46f);
            _font.Draw(sb, badge, new Vector2(leftX + layout.LeftWidthPixels - bm.X, titleY + 2), new Color(118, 242, 162), 0.46f);
        }

        var attrs = rpg.PlayerActor.Attributes;
        bool canSpend = rpg.Progression.UnspentAttributePoints > 0;
        for (int i = 0; i < SkillAttributeDefs.Length; i++)
        {
            var rowRect = layout.AttributeRow(i);
            bool hovered = rowRect.Contains(virtualCursor);
            _ui.DrawSlotFrame(sb, rowRect, hovered && canSpend, new Color(84, 100, 82, 190), recessed: true);

            int total = 0;
            int bonus = 0;
            if (attrs is not null)
            {
                (total, bonus) = i switch
                {
                    0 => (attrs.TotalStrength, attrs.BonusStrength),
                    1 => (attrs.TotalDexterity, attrs.BonusDexterity),
                    2 => (attrs.TotalVitality, attrs.BonusVitality),
                    _ => (attrs.TotalSpirit, attrs.BonusSpirit),
                };
            }

            _font.Draw(sb, _text.Get(SkillAttributeDefs[i].LabelKey), new Vector2(rowRect.X + 10, rowRect.Y + 6), AmazoniaUiTheme.TextPrimary, 0.48f);
            string valStr = bonus > 0
                ? _numbers.Template("ui.skill.attribute_value_bonus", UiNumberFormat.Integer(total), UiNumberFormat.Signed(bonus))
                : UiNumberFormat.Integer(total);
            var vm = _font.Measure(valStr, 0.48f);
            _font.Draw(sb, valStr, new Vector2(rowRect.Right - 40 - vm.X, rowRect.Y + 6), AmazoniaUiTheme.AmberBright, 0.48f);

            var plusRect = SkillTreeScreenLayout.AttributePlus(rowRect);
            Color plusAccent = canSpend
                ? (hovered ? AmazoniaUiTheme.AmberBright : new Color(112, 226, 152))
                : new Color(76, 84, 78);
            sb.Draw(_pixel, plusRect, canSpend ? plusAccent * (hovered ? 0.30f : 0.16f) : new Color(18, 24, 20, 180));
            _ui.DrawRectBorder(sb, plusRect, 1, plusAccent * (canSpend ? 0.85f : 0.40f));
            DrawPlusGlyph(sb, plusRect, plusAccent);
        }
    }

    /// <summary>"+" drawn as two bars, so the allocate button needs no text.</summary>
    private void DrawPlusGlyph(SpriteBatch sb, Rectangle rect, Color color)
    {
        int cx = rect.Center.X;
        int cy = rect.Center.Y;
        sb.Draw(_pixel, new Rectangle(cx - 5, cy - 1, 10, 2), color);
        sb.Draw(_pixel, new Rectangle(cx - 1, cy - 5, 2, 10), color);
    }

    private void DrawSkillExternalGrid(SpriteBatch sb, RpgSessionController rpg, SkillTreeScreenLayout layout, Point virtualCursor)
    {
        int leftX = layout.LeftX;
        _font.Draw(sb, _text.Get("ui.skill.gifts_section"), new Vector2(leftX, layout.GiftsTitleY), AmazoniaUiTheme.AmberFillet, 0.54f);

        var frameRect = layout.GiftsFrame;
        _ui.DrawSlotFrame(sb, frameRect, selected: false, new Color(86, 102, 82, 185), recessed: true);

        var externals = CollectExternalSkills(rpg);
        if (externals.Count == 0)
        {
            DrawWrappedText(sb, _text.Get("ui.skill.gifts_empty"), frameRect.X + 12, frameRect.Y + 38, frameRect.Width - 24, AmazoniaUiTheme.TextSubtle, 0.44f);
            return;
        }

        var abilities = rpg.PlayerActor.Abilities;
        int maxDraw = Math.Min(externals.Count, SkillTreeScreenLayout.GiftCapacity);
        for (int i = 0; i < maxDraw; i++)
        {
            var sk = externals[i];
            var cell = layout.GiftCell(i);
            bool hovered = cell.Contains(virtualCursor);
            bool isMastery = string.Equals(sk.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase);
            Color elemColor = ResolveElementColor(rpg, sk.ElementId);
            Color border = isMastery ? new Color(118, 242, 174) : Color.Lerp(elemColor, AmazoniaUiTheme.AmberBright, 0.35f);

            _ui.DrawItemSlot(sb, cell, selected: hovered, border, hovered);
            DrawSkillIcon(sb, sk, new Rectangle(cell.X + cell.Width / 2 - 14, cell.Y + 6, 28, 28), Color.White);

            string shortName = Truncate(sk.DisplayName, cell.Width - 10, 0.32f);
            var sm = _font.Measure(shortName, 0.32f);
            _font.Draw(sb, shortName, new Vector2(cell.Center.X - sm.X * 0.5f, cell.Bottom - 16), AmazoniaUiTheme.TextPrimary, 0.32f);

            if (isMastery)
            {
                _font.Draw(sb, _text.Get("ui.skill.mastery_short"), new Vector2(cell.X + 6, cell.Y + 4), new Color(118, 242, 174), 0.38f);
            }
            else if (abilities is not null)
            {
                int slot = abilities.FindHotbarSlot(sk.Id);
                if (slot is >= 0 and < HotbarModel.SkillSlotCount)
                    _font.Draw(sb, _keys.Hint("ui.skill.slot_tag", HotbarModel.SkillAction(slot)), new Vector2(cell.X + 5, cell.Y + 4), AmazoniaUiTheme.AmberBright, 0.36f);
            }
        }
    }

    private void DrawSkillHotbarPreview(SpriteBatch sb, RpgSessionController rpg, SkillTreeScreenLayout layout, Point virtualCursor)
    {
        string title = _keys.Hint("ui.skill.hotbar_section", GameAction.Skill1, HotbarModel.SkillAction(HotbarModel.SkillSlotCount - 1));
        _font.Draw(sb, title, new Vector2(layout.LeftX, layout.HotbarTitleY), AmazoniaUiTheme.AmberFillet, 0.54f);

        var abilities = rpg.PlayerActor.Abilities;
        for (int slot = 0; slot < HotbarModel.SkillSlotCount; slot++)
        {
            var rect = layout.HotbarCell(slot);
            bool hovered = rect.Contains(virtualCursor);
            string? skillId = abilities?.Hotbar[slot];
            SkillDefinition? sk = skillId is not null && rpg.Data.Skills.TryGetValue(skillId, out var def) ? def : null;
            bool isDropTarget = _dragActive;
            bool dropHovered = isDropTarget && hovered;
            Color border = dropHovered
                ? AmazoniaUiTheme.AmberBright
                : isDropTarget
                    ? Color.Lerp(AmazoniaUiTheme.AmberBright, new Color(118, 242, 174), 0.45f)
                    : sk is not null
                        ? Color.Lerp(ResolveElementColor(rpg, sk.ElementId), AmazoniaUiTheme.AmberBright, 0.45f)
                        : new Color(72, 82, 74, 180);

            _ui.DrawItemSlot(sb, rect, selected: dropHovered || (hovered && sk is not null), border, dropHovered || (hovered && sk is not null));
            if (dropHovered)
                sb.Draw(_pixel, rect, AmazoniaUiTheme.AmberBright * 0.18f);
            string slotTag = _keys.Hint("ui.skill.slot_tag", HotbarModel.SkillAction(slot));
            _font.Draw(sb, Truncate(slotTag, rect.Width - 34, 0.34f), new Vector2(rect.X + 6, rect.Y + 7), AmazoniaUiTheme.AmberBright, 0.34f);

            if (sk is not null)
            {
                DrawSkillIcon(sb, sk, new Rectangle(rect.X + rect.Width / 2 - 13, rect.Y + 17, 26, 26), Color.White);
                string cost = UiNumberFormat.Whole(sk.SapCost);
                var cm = _font.Measure(cost, 0.34f);
                _font.Draw(sb, cost, new Vector2(rect.Right - cm.X - 8, rect.Y + 7), AmazoniaUiTheme.SapBright, 0.34f);

                string shortName = Truncate(sk.DisplayName, rect.Width - 16, 0.30f);
                var nm = _font.Measure(shortName, 0.30f);
                _font.Draw(sb, shortName, new Vector2(rect.Center.X - nm.X * 0.5f, rect.Bottom - 18), AmazoniaUiTheme.TextPrimary, 0.30f);
            }
            else
            {
                string empty = _text.Get("ui.empty");
                var em = _font.Measure(empty, 0.32f);
                _font.Draw(sb, empty, new Vector2(rect.Center.X - em.X * 0.5f, rect.Center.Y - 3), AmazoniaUiTheme.TextSubtle * 0.7f, 0.32f);
            }
        }
    }

    private void DrawDraggedSkillGhost(SpriteBatch sb, RpgSessionController rpg, SkillDefinition skill, Point virtualCursor)
    {
        const int size = 48;
        var rect = new Rectangle(virtualCursor.X - size / 2, virtualCursor.Y - size / 2, size, size);
        var shadow = new Rectangle(rect.X + 3, rect.Y + 4, rect.Width, rect.Height);
        Color accent = Color.Lerp(ResolveElementColor(rpg, skill.ElementId), AmazoniaUiTheme.AmberBright, 0.45f);

        sb.Draw(_pixel, shadow, Color.Black * 0.48f);
        sb.Draw(_pixel, rect, new Color(18, 22, 18, 232));
        _ui.DrawRectBorder(sb, rect, 2, accent);
        DrawSkillIcon(sb, skill, new Rectangle(rect.X + 6, rect.Y + 6, size - 12, size - 12), Color.White);
    }
}
