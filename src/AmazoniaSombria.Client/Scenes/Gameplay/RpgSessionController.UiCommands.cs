using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.World;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// Commands the screens issue (§8.25): each one calls the validating Core service and then applies the controller's
/// post-conditions (vitals refresh, hotbar policy, failure toast) in one place, so no screen can forget them.
/// </summary>
public sealed partial class RpgSessionController
{
    private SkillEffectViews? _skillEffectViews;
    private UiNumberFormat? _numbers;
    private HashSet<string>? _devShopMissions;

    /// <summary>
    /// Every item <c>effect_json</c>, parsed when the session is built (fail fast in DEBUG): the quick-slot extracts,
    /// the active tool and the tooltips all read this one instance.
    /// </summary>
    public ItemEffectCatalog ItemEffects { get; }

    /// <summary>What the skill screens show about each skill, projected from the abilities' typed catalog.</summary>
    public SkillEffectViews SkillEffects => _skillEffectViews ??= new SkillEffectViews(AbilityCaster.Catalog);

    /// <summary>Region lookup of the loaded world (single owner, §4.4).</summary>
    public RegionMap Regions => _regions;

    /// <summary>pt-BR numbers and units for the toasts this controller shows (V27).</summary>
    private UiNumberFormat Numbers => _numbers ??= new UiNumberFormat(_text);

    /// <summary>Quick-use extract bound to <paramref name="slot"/> in the data, consumed from the Bornal.</summary>
    public bool TryQuickConsume(QuickSlotKind slot) =>
        ItemEffects.QuickSlotItem(slot) is { } itemId && TryQuickConsume(itemId);

    /// <summary>How many of the item bound to <paramref name="slot"/> the Bornal holds.</summary>
    public int CountQuickSlotItems(QuickSlotKind slot) =>
        ItemEffects.QuickSlotItem(slot) is { } itemId ? Bag.CountOf(itemId) : 0;

    /// <summary>The owned tool with an active use (the UseTool key), or null.</summary>
    public string? ActiveToolId
    {
        get
        {
            var tools = ItemEffects.ActiveTools;
            for (int i = 0; i < tools.Count; i++)
            {
                if (Tools.Has(tools[i]))
                    return tools[i];
            }
            return null;
        }
    }

    /// <summary>Drinks the extract in a Bornal slot; the shared extract cooldown refusal is told by a toast.</summary>
    public bool TryConsumeFromBag(int bagSlot) => TryConsumeExtract(bagSlot, playErrorSound: false);

    public bool TryEquipFromBag(int bagSlot)
    {
        if (!Equipment.TryEquipFromBag(Bag, bagSlot, _data, Progression.ClassId))
            return false;
        RefreshPlayerVitals();
        return true;
    }

    /// <summary>Stores a worn piece in the Bornal; shows the "bag full" toast when there is no room.</summary>
    public bool TryUnequipToBag(EquipmentSlot slot)
    {
        if (!Equipment.TryUnequipToBag(slot, Bag, _data))
        {
            ShowToast(_text.Get("ui.toast.bag_full"));
            return false;
        }
        RefreshPlayerVitals();
        return true;
    }

    public bool TryRepairWithScroll(string scrollItemId)
    {
        if (!DurabilityRules.TryRepairWithScroll(Bag, Equipment, _data, scrollItemId, events: _events))
            return false;
        RefreshPlayerVitals();
        return true;
    }

    /// <summary>
    /// Missions that unlock shop stock: the completed ones, or every mission in dev builds. The Cabana de Troca's
    /// blocked state and the purchase read this same set.
    /// </summary>
    public IReadOnlySet<string> ShopUnlockedMissions =>
        IsDevMode
            ? _devShopMissions ??= new HashSet<string>(_data.Missions.Keys, StringComparer.Ordinal)
            : Missions.CompletedMissions;

    /// <summary>Why the selected Buy row cannot be bought right now, or null when it can (ShopService reason codes).</summary>
    public string? GetBuyBlockReason(ShopInventoryEntry entry)
    {
        if (!_data.Items.TryGetValue(entry.ItemId, out var item))
            return "item_not_found";
        if (!ShopService.IsItemUnlocked(entry, ShopUnlockedMissions))
            return "mission_prerequisite_not_met";
        if (ShopState.GetRemainingStock(entry) is <= 0)
            return "insufficient_stock";
        if (Wallet.Amber < ShopService.GetUnitBuyPrice(entry, item))
            return "insufficient_amber";
        if (!Bag.CanAdd(item, 1))
            return "bag_full";
        return null;
    }

    /// <summary>Buys one unit in the open Cabana de Troca; a failure shows its reason as a toast.</summary>
    public bool TryBuyFromActiveShop(string itemId)
    {
        bool ok = ShopService.TryBuy(ActiveShopId, itemId, 1, Wallet, Bag, ShopState, ShopUnlockedMissions,
            Progression.ClassId, _data, _events, out string? reason);
        if (!ok)
            ShowToast(_text.Get(ShopFailureTextKey(reason)));
        return ok;
    }

    /// <summary>Why a batch purchase in the open Cabana de Troca cannot proceed right now, or null when valid.</summary>
    public string? GetBatchBuyBlockReason(IReadOnlyList<(string ItemId, int Quantity)> items)
    {
        ShopService.ValidateBuyBatch(ActiveShopId, items, Wallet, Bag, ShopState, ShopUnlockedMissions,
            Progression.ClassId, _data, out string? reason);
        return reason;
    }

    /// <summary>Buys all selected items in one atomic transaction in the open Cabana de Troca.</summary>
    public bool TryBuyBatchFromActiveShop(IReadOnlyList<(string ItemId, int Quantity)> items)
    {
        int amberBefore = Wallet.Amber;
        bool ok = ShopService.TryBuyBatch(ActiveShopId, items, Wallet, Bag, ShopState, ShopUnlockedMissions,
            Progression.ClassId, _data, _events, out string? reason);
        if (!ok)
        {
            ShowToast(_text.Get(ShopFailureTextKey(reason)));
            return false;
        }

        int totalUnits = 0;
        for (int i = 0; i < items.Count; i++)
            totalUnits += items[i].Quantity;
        int spent = Math.Max(0, amberBefore - Wallet.Amber);
        ShowToast(Numbers.Template("ui.shop.bought_batch_toast", UiNumberFormat.Integer(totalUnits), UiNumberFormat.Integer(spent)));
        return true;
    }

    /// <summary>Sells one unit from a Bornal slot in the open Cabana de Troca; a failure shows its reason as a toast.</summary>
    public bool TrySellToActiveShop(int bagSlot)
    {
        bool ok = ShopService.TrySell(ActiveShopId, bagSlot, 1, Wallet, Bag, ShopState, _data, _events, out string? reason);
        if (!ok)
            ShowToast(_text.Get(ShopFailureTextKey(reason)));
        return ok;
    }

    /// <summary><c>pt-BR.json</c> key explaining a ShopService failure reason.</summary>
    public static string ShopFailureTextKey(string? reason) => reason switch
    {
        "bag_full" => "ui.toast.bag_full",
        "insufficient_amber" => "ui.shop.action_no_amber",
        "insufficient_stock" => "ui.shop.action_sold_out",
        "mission_prerequisite_not_met" => "ui.shop.action_locked",
        "item_not_sellable" => "ui.toast.shop_not_sellable",
        _ => "ui.toast.shop_failed",
    };

    /// <summary>
    /// Equips an unlocked active skill in keyboard hotbar slot <paramref name="slot"/>. Whether the skill is active comes
    /// from its definition, never from the screen asking.
    /// </summary>
    public bool TryAssignHotbarSlot(int slot, string skillId)
    {
        if (PlayerActor.Abilities is not { } abilities || slot < 0 || slot >= HotbarModel.SkillSlotCount || !IsActiveSkill(skillId))
            return false;
        return abilities.EquipToSlot(slot, skillId);
    }

    /// <summary>
    /// Unlocks a tree node (R-6) and, when its skill is active in the data, places it in the first empty keyboard
    /// hotbar slot.
    /// </summary>
    public bool TryUnlockSkillNode(string nodeId)
    {
        if (PlayerActor.Abilities is not { } abilities ||
            !SkillTreeService.TryUnlockNode(Progression, abilities, nodeId, _data, _events, out _))
            return false;

        string skillId = _data.SkillTreeNodes[nodeId].SkillId;
        if (IsActiveSkill(skillId))
        {
            for (int slot = 0; slot < HotbarModel.SkillSlotCount; slot++)
            {
                if (abilities.Hotbar[slot] is null)
                {
                    abilities.EquipToSlot(slot, skillId);
                    break;
                }
            }
        }
        return true;
    }

    /// <summary>True when the skill exists and its <c>skill_kind</c> is active (castable from the hotbar).</summary>
    public bool IsActiveSkill(string skillId) =>
        _data.Skills.TryGetValue(skillId, out var skill) &&
        string.Equals(skill.SkillKind, SkillEffectCatalog.ActiveKind, StringComparison.Ordinal);
}
