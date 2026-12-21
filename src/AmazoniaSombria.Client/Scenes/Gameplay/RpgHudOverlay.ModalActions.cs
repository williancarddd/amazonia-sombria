using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Balance;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private MissionDefinition[]? _missionsInOrder;
    private GameDataSet? _missionsSource;
    private int _missionListOffset;
    private string? _selectedMissionId;

    private void HandleJournalInput(RpgSessionController rpg, in InputFrame input, JournalScreenLayout layout, Point mouse, bool clicked)
    {
        var missions = MissionsInOrder(rpg);
        if (missions.Length == 0) return;
        EnsureSelectedMission(rpg, missions);
        int selected = Array.FindIndex(missions, m => m.Id == _selectedMissionId);
        int maxOffset = Math.Max(0, missions.Length - JournalScreenLayout.VisibleMissionRows);

        if (clicked && layout.IsOverMissionList(mouse))
        {
            int row = layout.HitTestMission(mouse, Math.Min(JournalScreenLayout.VisibleMissionRows, missions.Length - _missionListOffset));
            if (row >= 0)
            {
                _selectedMissionId = missions[_missionListOffset + row].Id;
                _events.Publish(new UiFeedback(UiSound.Click));
                return;
            }
        }

        if (input.ScrollDelta != 0 && layout.IsOverMissionList(mouse))
        {
            _missionListOffset = Math.Clamp(_missionListOffset + (input.ScrollDelta > 0 ? -1 : 1), 0, maxOffset);
            return;
        }

        int delta = input.IsPressed(GameAction.NavigateUp) ? -1 : input.IsPressed(GameAction.NavigateDown) ? 1 : 0;
        if (delta == 0) return;
        selected = Math.Clamp(selected + delta, 0, missions.Length - 1);
        _selectedMissionId = missions[selected].Id;
        _missionListOffset = Math.Clamp(_missionListOffset, 0, maxOffset);
        if (selected < _missionListOffset) _missionListOffset = selected;
        if (selected >= _missionListOffset + JournalScreenLayout.VisibleMissionRows)
            _missionListOffset = selected - JournalScreenLayout.VisibleMissionRows + 1;
        _events.Publish(new UiFeedback(UiSound.Click));
    }

    private void DrawJournal(SpriteBatch sb, RpgSessionController rpg, JournalScreenLayout journal)
    {
        var panel = journal.Panel;
        _font.Draw(sb, _text.Get("ui.panel.mission_board"), new Vector2(panel.X + 28, panel.Y + 18), _ui.InkHeading, 0.88f);
        _ui.DrawDivider(sb, panel.X + 28, panel.Y + 52, panel.Width - 56, _ui.InkHeading);

        var missions = MissionsInOrder(rpg);
        EnsureSelectedMission(rpg, missions);
        int maxOffset = Math.Max(0, missions.Length - JournalScreenLayout.VisibleMissionRows);
        _missionListOffset = Math.Clamp(_missionListOffset, 0, maxOffset);
        int visible = Math.Min(JournalScreenLayout.VisibleMissionRows, missions.Length - _missionListOffset);
        if (_missionListOffset > 0) DrawScrollMarker(sb, new Point(journal.ListX + journal.ListWidth / 2, journal.ContentTop - 4), true, _ui.InkSubtle);
        for (int i = 0; i < visible; i++)
            DrawMissionRow(sb, journal.MissionRow(i), missions[_missionListOffset + i], rpg,
                missions[_missionListOffset + i].Id == _selectedMissionId);
        if (_missionListOffset + visible < missions.Length)
            DrawScrollMarker(sb, new Point(journal.ListX + journal.ListWidth / 2, journal.ContentTop + visible * JournalScreenLayout.MissionRowStep), false, _ui.InkSubtle);

        int dividerX = journal.DetailsX - 10;
        sb.Draw(_pixel, new Rectangle(dividerX, journal.ContentTop, 1, journal.ContentBottom - journal.ContentTop), _ui.InkHeading * 0.30f);
        var selected = missions.FirstOrDefault(m => m.Id == _selectedMissionId);
        if (selected is not null)
            DrawMissionDetails(sb, rpg, journal, selected);

        string hint = _keys.Hint(ControlHints.Journal);
        _font.Draw(sb, hint, new Vector2(panel.X + 28, journal.HintY), _ui.InkSubtle, 0.48f);
    }

    private void DrawMissionRow(SpriteBatch sb, Rectangle row, MissionDefinition mission, RpgSessionController rpg, bool selected)
    {
        MissionStatus status = rpg.Missions.GetStatus(mission.Id);
        bool failed = rpg.Missions.IsFailed(mission.Id);
        Color accent = failed ? MissionFailedInk : status switch
        {
            MissionStatus.Completed => _ui.InkDone,
            MissionStatus.Active => AmazoniaUiTheme.AmberBright,
            MissionStatus.Available => new Color(192, 211, 173),
            _ => _ui.InkSubtle,
        };
        if (selected)
            sb.Draw(_pixel, row, new Color(92, 76, 43, 104));
        _ui.DrawRectBorder(sb, row, 1, selected ? AmazoniaUiTheme.AmberBright : accent * 0.42f);
        if (failed)
            DrawFailureCross(sb, new Vector2(row.X + 15.5f, row.Y + 17f));
        else if (_ui.TryGetHudArtPiece("marker_quest", out var icon))
            sb.Draw(icon.Texture, new Rectangle(row.X + 8, row.Y + 8, 15, 18), icon.Source, accent);
        _font.Draw(sb, Truncate(mission.DisplayName, row.Width - 52, 0.47f), new Vector2(row.X + 31, row.Y + 4),
            status == MissionStatus.Locked ? _ui.InkSubtle : AmazoniaUiTheme.TextPrimary, 0.47f);
        string statusText = _text.Get(failed ? "ui.mission_board.status_failed" : MissionStatusTextKey(status));
        string zoneName = ResolveMissionZoneName(rpg, mission);
        string meta = Truncate(_numbers.Template("ui.mission_board.row_meta", statusText, zoneName), row.Width - 40, 0.36f);
        _font.Draw(sb, meta, new Vector2(row.X + 32, row.Y + 22), accent, 0.36f);
    }

    private static readonly Color MissionFailedInk = new(224, 82, 68);

    /// <summary>The failure mark of a lost mission on the board: a red cross where the quest marker was.</summary>
    private void DrawFailureCross(SpriteBatch sb, Vector2 center)
    {
        var size = new Vector2(19f, 4f);
        var origin = new Vector2(0.5f, 0.5f); // the pixel texture is 1x1
        sb.Draw(_pixel, center, null, MissionFailedInk, MathHelper.PiOver4, origin, size, SpriteEffects.None, 0f);
        sb.Draw(_pixel, center, null, MissionFailedInk, -MathHelper.PiOver4, origin, size, SpriteEffects.None, 0f);
    }

    private void DrawMissionDetails(SpriteBatch sb, RpgSessionController rpg, JournalScreenLayout layout, MissionDefinition mission)
    {
        MissionStatus status = rpg.Missions.GetStatus(mission.Id);
        int x = layout.DetailsX;
        int width = layout.DetailsWidth;
        int y = layout.ContentTop;
        _font.Draw(sb, Truncate(mission.DisplayName, width, 0.68f), new Vector2(x, y), AmazoniaUiTheme.AmberBright, 0.68f);
        y += 30;
        string giver = rpg.Data.Npcs.TryGetValue(mission.GiverNpcId, out var npc) ? npc.DisplayName : string.Empty;
        _font.Draw(sb, _numbers.Template("ui.mission_board.giver", giver), new Vector2(x, y), _ui.InkSubtle, 0.42f);
        y += 21;
        string zoneName = ResolveMissionZoneName(rpg, mission);
        _font.Draw(sb, _numbers.Template("ui.mission_board.location", zoneName), new Vector2(x, y), _ui.InkSubtle, 0.42f);
        y += 21;
        if (rpg.Missions.IsFailed(mission.Id))
            DrawMissionWrapped(sb, _numbers.Template("ui.mission_board.failed_note", giver), x, ref y, width,
                layout.ContentBottom, 0.46f, MissionFailedInk);

        if (status == MissionStatus.Locked)
        {
            string requirement = mission.PrerequisiteMissionId is { } prerequisite && rpg.Data.Missions.TryGetValue(prerequisite, out var req)
                ? _numbers.Template("ui.mission_board.locked_after", req.DisplayName)
                : _text.Get("ui.mission_board.locked");
            DrawMissionWrapped(sb, requirement, x, ref y, width, layout.ContentBottom, 0.45f, _ui.InkSubtle);
            return;
        }

        DrawMissionWrapped(sb, mission.Summary, x, ref y, width, layout.ContentBottom, 0.46f, _ui.InkBody);
        if (status is MissionStatus.Active or MissionStatus.Completed)
        {
            var intro = rpg.Data.Dialogues.Values
                .Where(d => d.MissionId == mission.Id && d.TriggerType == "mission_start")
                .OrderBy(d => d.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (intro is not null)
                foreach (var line in intro.Lines)
                    DrawMissionWrapped(sb, line.Text, x, ref y, width, layout.ContentBottom, 0.42f, _ui.InkSubtle);
        }

        if (y + 20 > layout.ContentBottom) return;
        _ui.DrawDivider(sb, x, y + 3, width);
        y += 11;
        _font.Draw(sb, _text.Get("ui.mission_board.checklist"), new Vector2(x, y), _ui.InkHeading, 0.48f);
        y += 21;
        foreach (var objective in mission.Objectives.OrderBy(o => o.StepOrder))
        {
            if (y + 18 > layout.ContentBottom) break;
            var progress = rpg.Missions.GetObjectiveProgress(mission.Id, objective.Id);
            bool done = status == MissionStatus.Completed || progress?.IsCompleted == true;
            int required = Math.Max(1, objective.RequiredCount);
            int count = done ? required : Math.Clamp(progress?.CurrentCount ?? 0, 0, required);
            _ui.DrawStatDiamond(sb, x + 5, y + 7, done ? _ui.InkDone : _ui.InkSubtle);
            string item = required > 1
                ? _numbers.Template("ui.mission_board.objective_count", objective.DisplayText,
                    UiNumberFormat.Integer(count), UiNumberFormat.Integer(required))
                : objective.DisplayText;
            var lines = WrapText(item, width - 24, 0.40f);
            int lineStep = WrappedLineStep(0.40f);
            for (int i = 0; i < lines.Count && y + (i + 1) * lineStep <= layout.ContentBottom; i++)
                _font.Draw(sb, lines[i], new Vector2(x + 18, y + i * lineStep), done ? _ui.InkDone : _ui.InkBody, 0.40f);
            y += Math.Max(18, lines.Count * lineStep + 4);
        }
    }

    private void DrawMissionWrapped(SpriteBatch sb, string text, int x, ref int y, int width, int bottom, float scale, Color color)
    {
        var lines = WrapText(text, width, scale);
        int lineStep = WrappedLineStep(scale);
        for (int i = 0; i < lines.Count && y + lineStep <= bottom; i++)
        {
            _font.Draw(sb, lines[i], new Vector2(x, y), color, scale);
            y += lineStep;
        }
        y += 4;
    }

    private static string ResolveMissionZoneName(RpgSessionController rpg, MissionDefinition mission) =>
        rpg.Data.Zones.TryGetValue(mission.ZoneId, out var zone) ? zone.DisplayName : mission.ZoneId;

    private static string MissionStatusTextKey(MissionStatus status) => status switch
    {
        MissionStatus.Active => "ui.mission_board.status_active",
        MissionStatus.Completed => "ui.mission_board.status_completed",
        MissionStatus.Available => "ui.mission_board.status_available",
        _ => "ui.mission_board.status_locked",
    };

    private void EnsureSelectedMission(RpgSessionController rpg, MissionDefinition[] missions)
    {
        if (missions.Length == 0 || missions.Any(m => m.Id == _selectedMissionId)) return;
        _selectedMissionId = missions.FirstOrDefault(m => rpg.Missions.GetStatus(m.Id) == MissionStatus.Active)?.Id
            ?? missions.FirstOrDefault(m => rpg.Missions.GetStatus(m.Id) == MissionStatus.Available)?.Id
            ?? missions[0].Id;
    }

    private MissionDefinition[] MissionsInOrder(RpgSessionController rpg)
    {
        if (_missionsInOrder is null || !ReferenceEquals(_missionsSource, rpg.Data))
        {
            _missionsSource = rpg.Data;
            _missionsInOrder = rpg.Data.Missions.Values.OrderBy(m => m.SequenceOrder).ToArray();
        }
        return _missionsInOrder;
    }

    private void DrawShop(SpriteBatch sb, RpgSessionController rpg, ShopScreenLayout layout, UiViewport viewport, Point virtualCursor)
    {
        var panel = layout.Panel;
        int x = panel.X, y = panel.Y, w = panel.Width;
        string shopTitle = rpg.Data.Shops.TryGetValue(rpg.ActiveShopId, out var shop)
            ? _numbers.Template("ui.shop.title", shop.DisplayName, UiNumberFormat.Integer(rpg.Wallet.Amber))
            : _text.Get("ui.panel.shop");
        _font.Draw(sb, Truncate(shopTitle, layout.BuyTab.X - x - 40, 0.72f), new Vector2(x + 28, y + 18), AmazoniaUiTheme.AmberBright, 0.72f);

        // Buy / Sell mode tabs
        DrawShopTab(sb, layout.BuyTab, _text.Get("ui.shop.tab_buy"), active: !_shopSellMode);
        DrawShopTab(sb, layout.SellTab, _text.Get("ui.shop.tab_sell"), active: _shopSellMode);
        _ui.DrawDivider(sb, x + 28, y + 52, w - 56);

        ItemDefinition? hoveredShopDef = null;
        Rectangle hoveredRowRect = Rectangle.Empty;
        int hoveredQty = 1;
        int hoveredDurability = 0;
        int? hoveredPriceOverride = null;
        string? hoveredActionText = null;
        Color? hoveredActionColor = null;
        var sellColor = new Color(138, 224, 148);
        var greyed = new Color(138, 142, 138);

        int total = GetShopRowCount(rpg);
        _shopFirstRow = ListWindow.Clamp(_shopFirstRow, ShopScreenLayout.VisibleRows, total);
        int hoveredRow = layout.HitTestRow(virtualCursor, _shopFirstRow, total);
        int shown = Math.Min(ShopScreenLayout.VisibleRows, total - _shopFirstRow);

        if (_shopSellMode)
        {
            var sellables = GetSellableBagSlots(rpg);
            if (sellables.Count == 0)
                _font.Draw(sb, _text.Get("ui.shop.sell_empty"), new Vector2(x + 32, y + 84), AmazoniaUiTheme.TextSubtle, 0.56f);

            for (int v = 0; v < shown; v++)
            {
                int i = _shopFirstRow + v;
                var (_, stack, item) = sellables[i];
                bool sel = i == rpg.ModalSelectionIndex;
                var rowRect = layout.Row(v);
                bool broken = item.MaxDurability > 0 && stack.CurrentDurability <= 0;
                _ui.DrawSlotFrame(sb, rowRect, sel, GetRarityColor(item.Rarity), recessed: !sel);
                DrawItemIcon(sb, item, broken, new Rectangle(rowRect.X + 10, rowRect.Y + 6, 26, 26), Color.White);
                string name = stack.Quantity > 1
                    ? _numbers.Template("ui.shop.row_quantity", item.DisplayName, UiNumberFormat.Integer(stack.Quantity))
                    : item.DisplayName;
                string pText = _numbers.Template("ui.shop.price_sell", UiNumberFormat.Integer(item.SellPriceAmber));
                var pm = _font.Measure(pText, 0.54f);
                int nameX = rowRect.X + 46;
                if (item.Tier is { } sellTier)
                {
                    string roman = TierMapping.ToRoman(sellTier);
                    var rm = _font.Measure(roman, 0.46f);
                    _font.Draw(sb, roman, new Vector2(nameX, rowRect.Y + 11), AmazoniaUiTheme.GetTierColor(sellTier), 0.46f);
                    nameX += (int)rm.X + 8;
                }
                _font.Draw(sb, Truncate(name, rowRect.Right - nameX - pm.X - 20, 0.54f), new Vector2(nameX, rowRect.Y + 9), AmazoniaUiTheme.TextPrimary, 0.54f);
                _font.Draw(sb, pText, new Vector2(rowRect.Right - pm.X - 12, rowRect.Y + 9), sellColor, 0.54f);

                if (i == hoveredRow)
                {
                    hoveredShopDef = item;
                    hoveredRowRect = rowRect;
                    hoveredQty = stack.Quantity;
                    hoveredDurability = stack.CurrentDurability;
                    hoveredActionText = _text.Get("ui.shop.action_sell");
                    hoveredActionColor = sellColor;
                }
            }
        }
        else if (shop is not null)
        {
            var offered = GetOfferedShopEntries(rpg);
            var unlockedMissions = rpg.ShopUnlockedMissions;
            for (int v = 0; v < shown; v++)
            {
                int i = _shopFirstRow + v;
                var entry = offered[i];
                if (!rpg.Data.Items.TryGetValue(entry.ItemId, out var item))
                    continue;
                int price = ShopService.GetUnitBuyPrice(entry, item);
                bool unlocked = ShopService.IsItemUnlocked(entry, unlockedMissions);
                int? remaining = rpg.ShopState.GetRemainingStock(entry);
                bool soldOut = remaining is <= 0;
                bool available = unlocked && !soldOut;
                bool sel = i == rpg.ModalSelectionIndex;
                int cartQty = GetShopCartQuantity(entry.ItemId);
                var rowRect = layout.Row(v);
                Color border = cartQty > 0
                    ? AmazoniaUiTheme.AmberBright
                    : available ? GetRarityColor(item.Rarity) : new Color(76, 82, 76, 180);
                _ui.DrawSlotFrame(sb, rowRect, sel || cartQty > 0, border, recessed: !sel && cartQty == 0);
                if (cartQty > 0)
                    sb.Draw(_pixel, new Rectangle(rowRect.X + 2, rowRect.Y + 4, 3, rowRect.Height - 8), AmazoniaUiTheme.AmberBright);
                DrawItemIcon(sb, item, broken: false, new Rectangle(rowRect.X + 10, rowRect.Y + 6, 26, 26), available ? Color.White : Color.Gray * 0.45f);

                string name = !unlocked
                    ? _numbers.Template("ui.shop.row_tag", item.DisplayName, _text.Get("ui.shop.locked_tag"))
                    : soldOut
                        ? _numbers.Template("ui.shop.row_tag", item.DisplayName, _text.Get("ui.shop.sold_out"))
                        : remaining is { } left
                            ? _numbers.Template("ui.shop.row_stock", item.DisplayName, _text.Get("ui.shop.stock_left"), UiNumberFormat.Integer(left))
                            : item.DisplayName;
                string pText = _numbers.Template("ui.shop.price_buy", UiNumberFormat.Integer(price));
                var pm = _font.Measure(pText, 0.54f);
                int buyNameX = rowRect.X + 46;
                if (item.Tier is { } buyTier)
                {
                    string roman = TierMapping.ToRoman(buyTier);
                    var rm = _font.Measure(roman, 0.46f);
                    Color tierColor = available ? AmazoniaUiTheme.GetTierColor(buyTier) : greyed;
                    _font.Draw(sb, roman, new Vector2(buyNameX, rowRect.Y + 11), tierColor, 0.46f);
                    buyNameX += (int)rm.X + 8;
                }
                _font.Draw(sb, Truncate(name, rowRect.Right - buyNameX - 210, 0.54f), new Vector2(buyNameX, rowRect.Y + 9),
                    available ? AmazoniaUiTheme.TextPrimary : greyed, 0.54f);

                // Inline [-] qty [+] selector controls on available rows
                if (available)
                {
                    var decBtn = layout.RowDecrementButton(v);
                    var incBtn = layout.RowIncrementButton(v);
                    DrawShopQtyButton(sb, decBtn, "-", enabled: cartQty > 0, hovered: decBtn.Contains(virtualCursor));
                    string qtyStr = UiNumberFormat.Integer(cartQty);
                    var qm = _font.Measure(qtyStr, 0.48f);
                    float qtyCenterX = (decBtn.Right + incBtn.X) * 0.5f;
                    _font.Draw(sb, qtyStr, new Vector2(qtyCenterX - qm.X * 0.5f, rowRect.Y + 10),
                        cartQty > 0 ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, 0.48f);
                    bool canInc = CanIncrementShopCart(rpg, entry.ItemId);
                    DrawShopQtyButton(sb, incBtn, "+", enabled: canInc, hovered: canInc && incBtn.Contains(virtualCursor));
                }

                _font.Draw(sb, pText, new Vector2(rowRect.Right - pm.X - 12, rowRect.Y + 9),
                    available ? AmazoniaUiTheme.AmberBright : greyed, 0.54f);

                if (i == hoveredRow)
                {
                    hoveredShopDef = item;
                    hoveredRowRect = rowRect;
                    hoveredQty = 1;
                    hoveredDurability = item.MaxDurability;
                    hoveredPriceOverride = price;
                    string? reason = rpg.GetBuyBlockReason(entry);
                    hoveredActionText = _text.Get(reason is null ? "ui.shop.action_select_buy" : RpgSessionController.ShopFailureTextKey(reason));
                    hoveredActionColor = reason is null ? AmazoniaUiTheme.AmberBright : new Color(242, 118, 112);
                }
            }
        }

        if (_shopFirstRow > 0)
            DrawScrollMarker(sb, layout.MoreAboveAnchor, up: true, AmazoniaUiTheme.AmberFillet);
        if (_shopFirstRow + shown < total)
            DrawScrollMarker(sb, layout.MoreBelowAnchor, up: false, AmazoniaUiTheme.AmberFillet);

        if (!_shopSellMode)
            DrawShopCheckoutBar(sb, rpg, layout, virtualCursor);

        string hint = _keys.Hint(ControlHints.Shop);
        _font.Draw(sb, Truncate(hint, w - 56, 0.44f), new Vector2(x + 28, panel.Bottom - 32), AmazoniaUiTheme.TextSubtle, 0.44f);

        if (hoveredShopDef is not null)
        {
            DrawBagItemTooltip(
                sb,
                rpg,
                hoveredQty,
                hoveredDurability,
                hoveredShopDef,
                hoveredRowRect,
                isEquipped: false,
                viewport,
                headerPriceOverride: hoveredPriceOverride,
                footerActionOverride: hoveredActionText,
                footerActionColorOverride: hoveredActionColor,
                anchorToCursor: true,
                virtualCursor: virtualCursor);
        }
    }

    private void DrawShopTab(SpriteBatch sb, Rectangle tab, string label, bool active)
    {
        _ui.DrawButtonFrame(sb, tab, active);
        var m = _font.Measure(label, 0.46f);
        _font.Draw(sb, label, new Vector2(tab.Center.X - m.X * 0.5f, tab.Y + 6),
            active ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, 0.46f);
    }

    private void DrawShopQtyButton(SpriteBatch sb, Rectangle rect, string symbol, bool enabled, bool hovered)
    {
        sb.Draw(_pixel, rect, hovered ? new Color(64, 52, 34, 240) : new Color(24, 28, 24, 220));
        _ui.DrawRectBorder(sb, rect, 1,
            !enabled ? new Color(72, 76, 72, 160) : hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet * 0.75f);
        var sm = _font.Measure(symbol, 0.50f);
        _font.Draw(sb, symbol, new Vector2(rect.Center.X - sm.X * 0.5f, rect.Center.Y - sm.Y * 0.5f - 1f),
            !enabled ? new Color(110, 114, 110) : hovered ? Color.White : AmazoniaUiTheme.AmberBright, 0.50f, shadow: false);
    }

    private void DrawShopCheckoutBar(SpriteBatch sb, RpgSessionController rpg, ShopScreenLayout layout, Point virtualCursor)
    {
        var bar = layout.CheckoutBar;
        _ui.DrawSlotFrame(sb, bar, selected: _shopCart.Count > 0,
            _shopCart.Count > 0 ? AmazoniaUiTheme.AmberFillet * 0.85f : AmazoniaUiTheme.AmberFillet * 0.35f, recessed: true);

        var (totalUnits, totalAmber) = ComputeShopCartTotals(rpg);
        if (totalUnits == 0)
        {
            _font.Draw(sb, _text.Get("ui.shop.cart_empty"), new Vector2(bar.X + 14, bar.Y + 11), AmazoniaUiTheme.TextSubtle, 0.46f);
        }
        else
        {
            bool affordable = rpg.Wallet.CanAfford(totalAmber);
            string summary = _numbers.Template("ui.shop.cart_summary", UiNumberFormat.Integer(totalUnits), UiNumberFormat.Integer(totalAmber));
            _font.Draw(sb, Truncate(summary, layout.ClearCartButton.X - bar.X - 24, 0.50f),
                new Vector2(bar.X + 14, bar.Y + 10),
                affordable ? AmazoniaUiTheme.AmberBright : new Color(242, 118, 112), 0.50f);
        }

        bool hasItems = totalUnits > 0;
        var clearBtn = layout.ClearCartButton;
        bool clearHover = hasItems && clearBtn.Contains(virtualCursor);
        _ui.DrawButtonFrame(sb, clearBtn, clearHover);
        string clearText = _text.Get("ui.shop.clear_cart");
        var cm = _font.Measure(clearText, 0.44f);
        _font.Draw(sb, clearText, new Vector2(clearBtn.Center.X - cm.X * 0.5f, clearBtn.Center.Y - cm.Y * 0.5f - 1f),
            hasItems ? (clearHover ? Color.White : AmazoniaUiTheme.TextPrimary) : new Color(110, 114, 110), 0.44f);

        bool canBuy = CanBuyShopCart(rpg);
        var buyBtn = layout.BuyAllButton;
        bool buyHover = canBuy && buyBtn.Contains(virtualCursor);
        _ui.DrawButtonFrame(sb, buyBtn, buyHover);
        if (canBuy)
            _ui.DrawRectBorder(sb, buyBtn, 1, buyHover ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet * 0.8f);

        string buyLabel = _text.Get("ui.shop.buy_all");
        string key = _keys.For(GameAction.Confirm);
        var bm = _font.Measure(buyLabel, 0.46f);
        var km = _font.Measure(key, 0.38f);
        int capW = (int)km.X + 12;
        int totalW = capW + 8 + (int)bm.X;
        int startX = buyBtn.Center.X - totalW / 2;
        var cap = new Rectangle(startX, buyBtn.Center.Y - 10, capW, 20);
        DrawKeyCapPill(sb, cap, key, km, canBuy);
        _font.Draw(sb, buyLabel, new Vector2(cap.Right + 8, buyBtn.Center.Y - bm.Y * 0.5f - 1f),
            canBuy ? (buyHover ? Color.White : AmazoniaUiTheme.AmberBright) : new Color(118, 116, 110), 0.46f);
    }

    private int GetShopCartQuantity(string itemId) =>
        _shopCart.TryGetValue(itemId, out int qty) ? qty : 0;

    private (int TotalUnits, int TotalAmber) ComputeShopCartTotals(RpgSessionController rpg)
    {
        if (_shopCart.Count == 0 || !rpg.Data.Shops.TryGetValue(rpg.ActiveShopId, out var shop))
            return (0, 0);

        int units = 0;
        int amber = 0;
        foreach (var (itemId, qty) in _shopCart)
        {
            if (qty <= 0 || !rpg.Data.Items.TryGetValue(itemId, out var item))
                continue;
            ShopInventoryEntry? entry = null;
            for (int i = 0; i < shop.Inventory.Count; i++)
            {
                if (string.Equals(shop.Inventory[i].ItemId, itemId, StringComparison.Ordinal))
                {
                    entry = shop.Inventory[i];
                    break;
                }
            }
            if (entry is null)
                continue;
            units += qty;
            amber += ShopService.GetUnitBuyPrice(entry, item) * qty;
        }
        return (units, amber);
    }

    private List<(string ItemId, int Quantity)> BuildShopBatchList()
    {
        _shopBatchScratch.Clear();
        foreach (var (itemId, qty) in _shopCart)
        {
            if (qty > 0)
                _shopBatchScratch.Add((itemId, qty));
        }
        return _shopBatchScratch;
    }

    private bool CanIncrementShopCart(RpgSessionController rpg, string itemId)
    {
        int current = GetShopCartQuantity(itemId);
        _shopCart[itemId] = current + 1;
        string? reason = rpg.GetBatchBuyBlockReason(BuildShopBatchList());
        if (current > 0)
            _shopCart[itemId] = current;
        else
            _shopCart.Remove(itemId);
        return reason is null;
    }

    private bool CanBuyShopCart(RpgSessionController rpg) =>
        _shopCart.Count > 0 && rpg.GetBatchBuyBlockReason(BuildShopBatchList()) is null;

    private void AdjustShopCartQuantity(RpgSessionController rpg, string itemId, int delta)
    {
        int current = GetShopCartQuantity(itemId);
        if (delta < 0)
        {
            if (current <= 0)
                return;
            if (current == 1)
                _shopCart.Remove(itemId);
            else
                _shopCart[itemId] = current - 1;
            _events.Publish(new UiFeedback(UiSound.Click));
            return;
        }

        _shopCart[itemId] = current + 1;
        string? reason = rpg.GetBatchBuyBlockReason(BuildShopBatchList());
        if (reason is not null)
        {
            if (current > 0)
                _shopCart[itemId] = current;
            else
                _shopCart.Remove(itemId);
            rpg.ShowToast(_text.Get(RpgSessionController.ShopFailureTextKey(reason)));
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }
        _events.Publish(new UiFeedback(UiSound.Click));
    }

    private void ExecuteShopCartPurchase(RpgSessionController rpg)
    {
        var batch = BuildShopBatchList();
        if (batch.Count == 0)
        {
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        bool ok = rpg.TryBuyBatchFromActiveShop(batch);
        if (ok)
            _shopCart.Clear();
        _events.Publish(new UiFeedback(ok ? UiSound.Confirm : UiSound.Error));
    }

    private void DrawCampfire(SpriteBatch sb, RpgSessionController rpg, CampfireScreenLayout layout)
    {
        var panel = layout.Panel;
        _font.Draw(sb, _text.Get("ui.panel.campfire"), new Vector2(panel.X + 28, panel.Y + 18), AmazoniaUiTheme.AmberBright, 0.88f);
        _ui.DrawDivider(sb, panel.X + 28, panel.Y + 52, panel.Width - 56);

        var (canRespec, reason, remainingSec) = rpg.GetCampfireRespecStatus();
        string respecLabel = canRespec
            ? CampfireRespecLabel(rpg)
            : reason switch
            {
                "class_not_selected" => _text.Get("ui.campfire.respec_needs_class"),
                "respec_on_cooldown" => _numbers.Template("ui.campfire.respec_cooldown", UiNumberFormat.Clock(remainingSec)),
                _ => _text.Get("ui.campfire.respec_clearing_only"),
            };

        for (int i = 0; i < CampfireScreenLayout.OptionCount; i++)
        {
            bool enabled = i == 0 || canRespec;
            string label = i == 0 ? _text.Get("ui.campfire.save") : respecLabel;
            bool sel = i == rpg.ModalSelectionIndex;
            var row = layout.Row(i);
            _ui.DrawButtonFrame(sb, row, sel && enabled);
            Color textColor = !enabled
                ? new Color(138, 142, 138)
                : sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary;
            if (sel)
                _ui.DrawStatDiamond(sb, row.X + 18, row.Center.Y, textColor);
            _font.Draw(sb, Truncate(label, row.Width - 44, enabled ? 0.62f : 0.54f), new Vector2(row.X + 30, row.Y + 11), textColor, enabled ? 0.62f : 0.54f);
        }

        string hint = _keys.Hint(ControlHints.Campfire);
        _font.Draw(sb, hint, new Vector2(panel.X + 28, panel.Bottom - 32), AmazoniaUiTheme.TextSubtle, 0.48f);
    }

    private string? _campfireRespecLabel;
    private GameDataSet? _campfireRespecSource;

    /// <summary>"Realizar Rito da Muda (30 min)": the wait comes from <c>respec_cooldown_seconds</c>, built once per data.</summary>
    private string CampfireRespecLabel(RpgSessionController rpg)
    {
        if (_campfireRespecLabel is null || !ReferenceEquals(_campfireRespecSource, rpg.Data))
        {
            _campfireRespecSource = rpg.Data;
            _campfireRespecLabel = _numbers.Template("ui.campfire.respec",
                _numbers.Minutes(rpg.Data.GetConstant(BalanceKeys.RespecCooldownSeconds)));
        }
        return _campfireRespecLabel;
    }

    private void ExecuteBagSlotAction(RpgSessionController rpg, int slotIdx)
    {
        var stack = rpg.Bag.GetSlot(slotIdx);
        if (stack is null || !rpg.Data.Items.TryGetValue(stack.ItemId, out var def))
        {
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        if (string.Equals(def.ItemType, "repair", StringComparison.OrdinalIgnoreCase))
        {
            if (!rpg.TryRepairWithScroll(def.Id))
            {
                rpg.ShowToast(_text.Get("ui.bag.no_damaged_gear"));
                _events.Publish(new UiFeedback(UiSound.Error));
                return;
            }
            rpg.ShowToast(_text.Get("ui.bag.repaired_all_toast"));
            _events.Publish(new UiFeedback(UiSound.Confirm));
            return;
        }

        if (string.Equals(rpg.ItemEffects.Get(def.Id).WorldAction, "ash_rite", StringComparison.Ordinal))
        {
            rpg.TryOpenAshRiteFromScroll();
            return;
        }

        if (!EquipmentRules.IsWearableBy(def, rpg.Progression.ClassId))
        {
            string pathName = def.RequiredClassId is { } requiredClassId &&
                rpg.Data.Classes.TryGetValue(requiredClassId, out var requiredClass)
                    ? requiredClass.DisplayName
                    : string.Empty;
            rpg.ShowToast(_numbers.Template("ui.bag.wrong_path", pathName));
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        bool ok = false;
        if (string.Equals(def.ItemType, "consumable", StringComparison.OrdinalIgnoreCase))
            ok = rpg.TryConsumeFromBag(slotIdx);
        else if (string.Equals(def.ItemType, "equipment", StringComparison.OrdinalIgnoreCase))
            ok = rpg.TryEquipFromBag(slotIdx);

        _events.Publish(new UiFeedback(ok ? UiSound.Confirm : UiSound.Error));
    }

    /// <summary>
    /// Click on a worn piece: stores it back in the Bornal (R-3 atomic add), so the character preview shows the body
    /// without it. Unarmed is a valid state (attack_thrust, §8.22).
    /// </summary>
    private void ExecuteEquipmentSlotAction(RpgSessionController rpg, EquipmentSlot slot)
    {
        if (rpg.Equipment.Get(slot) is null)
            return;
        _events.Publish(new UiFeedback(rpg.TryUnequipToBag(slot) ? UiSound.Confirm : UiSound.Error));
    }

    /// <summary>Sell-tab rows: every Bornal stack with a sell price, in slot order. Refills a reused list.</summary>
    private List<(int BagSlot, ItemStack Stack, ItemDefinition Def)> GetSellableBagSlots(RpgSessionController rpg)
    {
        _sellables.Clear();
        for (int i = 0; i < rpg.Bag.Capacity; i++)
        {
            if (rpg.Bag.GetSlot(i) is { } stack &&
                rpg.Data.Items.TryGetValue(stack.ItemId, out var def) &&
                def.SellPriceAmber > 0)
            {
                _sellables.Add((i, stack, def));
            }
        }
        return _sellables;
    }

    private void DrawAshRite(SpriteBatch sb, RpgSessionController rpg, AshRiteScreenLayout layout)
    {
        var panel = layout.Panel;
        _font.Draw(sb, _text.Get("ui.panel.ash_rite"), new Vector2(panel.X + 28, panel.Y + 18), AmazoniaUiTheme.AmberBright, 0.86f);
        _font.Draw(sb, _text.Get("ui.panel.ash_rite_subtitle"), new Vector2(panel.X + 28, panel.Y + 54), AmazoniaUiTheme.TextSubtle, 0.45f);
        _ui.DrawDivider(sb, panel.X + 28, panel.Y + 80, panel.Width - 56);

        var destinations = rpg.GetVillageBaseDestinations();
        for (int i = 0; i < destinations.Count; i++)
        {
            var dest = destinations[i];
            bool sel = i == rpg.ModalSelectionIndex;
            bool canTravel = rpg.CanPerformAshRiteToZone(dest.ZoneId);
            var rowRect = layout.Row(i);

            Color borderColor = !canTravel
                ? new Color(84, 74, 72, 180)
                : sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet * 0.65f;
            _ui.DrawSlotFrame(sb, rowRect, sel && canTravel, borderColor, recessed: !sel);

            Color pipColor = !dest.IsUnlocked
                ? new Color(156, 76, 68)
                : dest.IsCurrentZone ? new Color(138, 214, 148) : AmazoniaUiTheme.AmberBright;
            _ui.DrawStatDiamond(sb, rowRect.X + 18, rowRect.Y + 22, pipColor);

            string title = _numbers.Template("ui.ash_rite.row_title", UiNumberFormat.Integer(i + 1), dest.ZoneDisplayName);
            Color titleColor = !canTravel
                ? new Color(138, 142, 138)
                : sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary;
            _font.Draw(sb, title, new Vector2(rowRect.X + 34, rowRect.Y + 6), titleColor, 0.54f);
            _font.Draw(sb, dest.CampfireDisplayName, new Vector2(rowRect.X + 34, rowRect.Y + 25),
                canTravel ? AmazoniaUiTheme.TextSubtle : new Color(112, 116, 112), 0.40f);

            string statusKey = !dest.IsUnlocked
                ? "ui.ash_rite.sealed_tag"
                : dest.IsCurrentZone ? "ui.ash_rite.current_tag" : "ui.ash_rite.ready_tag";
            string statusTag = _numbers.Template("ui.tag.bracket", _text.Get(statusKey));
            var sm = _font.Measure(statusTag, 0.46f);
            _font.Draw(sb, statusTag, new Vector2(rowRect.Right - sm.X - 16, rowRect.Y + 12), pipColor, 0.46f);
        }

        string hint = _keys.Hint(ControlHints.AshRite);
        _font.Draw(sb, Truncate(hint, panel.Width - 56, 0.46f), new Vector2(panel.X + 28, panel.Bottom - 32), AmazoniaUiTheme.TextSubtle, 0.46f);
    }

    private void ExecuteModalAction(RpgSessionController rpg)
    {
        switch (rpg.ActiveModal)
        {
            case RpgModalKind.Shop:
            {
                if (_shopSellMode)
                {
                    var sellables = GetSellableBagSlots(rpg);
                    if (rpg.ModalSelectionIndex < 0 || rpg.ModalSelectionIndex >= sellables.Count)
                        break;
                    var (bagSlot, _, def) = sellables[rpg.ModalSelectionIndex];
                    bool sold = rpg.TrySellToActiveShop(bagSlot);
                    if (sold)
                        rpg.ShowToast(_numbers.Template("ui.shop.sold_toast", def.DisplayName, UiNumberFormat.Integer(def.SellPriceAmber)));
                    _events.Publish(new UiFeedback(sold ? UiSound.Confirm : UiSound.Error));
                    break;
                }

                var offered = GetOfferedShopEntries(rpg);
                if (rpg.ModalSelectionIndex < 0 || rpg.ModalSelectionIndex >= offered.Count)
                    break;
                bool ok = rpg.TryBuyFromActiveShop(offered[rpg.ModalSelectionIndex].ItemId);
                _events.Publish(new UiFeedback(ok ? UiSound.Confirm : UiSound.Error));
                break;
            }
            case RpgModalKind.Campfire:
            {
                if (rpg.ModalSelectionIndex == 0)
                {
                    rpg.SaveAtCampfire();
                    rpg.ActiveModal = RpgModalKind.None;
                }
                else if (rpg.TryPerformCampfireRespec())
                {
                    rpg.ShowToast(_keys.Hint(ControlHints.RespecDoneToast));
                    rpg.ActiveModal = RpgModalKind.None;
                }
                break;
            }
            case RpgModalKind.AshRite:
            {
                var destinations = rpg.GetVillageBaseDestinations();
                if (rpg.ModalSelectionIndex >= 0 && rpg.ModalSelectionIndex < destinations.Count)
                    rpg.TryPerformAshRite(destinations[rpg.ModalSelectionIndex].ZoneId);
                break;
            }
        }
    }

    /// <summary>"Click to cycle": puts an active skill in the next keyboard hotbar slot (first empty slot when unequipped).</summary>
    private void CycleSkillHotbarSlot(RpgSessionController rpg, AbilitySetComponent abilities, string skillId)
    {
        int target = HotbarModel.NextCycleSlot(abilities.FindHotbarSlot(skillId), slot => abilities.Hotbar[slot] is null);
        if (rpg.TryAssignHotbarSlot(target, skillId))
        {
            rpg.ShowToast(_numbers.Template("ui.skill.hotbar_assigned", UiNumberFormat.Integer(target + 1)));
            _events.Publish(new UiFeedback(UiSound.Confirm));
        }
    }
}
