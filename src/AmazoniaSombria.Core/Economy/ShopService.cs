using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;

namespace AmazoniaSombria.Core.Economy;

/// <summary>
/// Player currency container (Amber). Guarantees non-negative balance.
/// </summary>
public sealed class Wallet
{
    public int Amber { get; private set; }

    public Wallet(int initialAmber = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(initialAmber);
        Amber = initialAmber;
    }

    public void Add(int amount)
    {
        if (amount <= 0) return;
        Amber = checked(Amber + amount);
    }

    public void SetBalance(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        Amber = amount;
    }

    public bool CanAfford(int amount) => amount >= 0 && Amber >= amount;

    public bool TrySpend(int amount)
    {
        if (amount < 0 || Amber < amount)
            return false;
        Amber -= amount;
        return true;
    }
}

/// <summary>
/// Runtime stock tracker for shop entries that specify a finite StockLimit.
/// </summary>
public sealed class ShopState
{
    private readonly Dictionary<(string ShopId, string ItemId), int> _purchasedCounts = new();

    public int GetPurchasedCount(string shopId, string itemId) =>
        _purchasedCounts.TryGetValue((shopId, itemId), out int count) ? count : 0;

    public int? GetRemainingStock(ShopInventoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.StockLimit.HasValue)
            return null;
        return Math.Max(0, entry.StockLimit.Value - GetPurchasedCount(entry.ShopId, entry.ItemId));
    }

    internal void RecordPurchase(string shopId, string itemId, int quantity)
    {
        var key = (shopId, itemId);
        _purchasedCounts[key] = GetPurchasedCount(shopId, itemId) + quantity;
    }

    /// <summary>
    /// An item sold back to a stock-limited entry returns to that shop's stock (V05/V1 N2), never above the limit.
    /// </summary>
    internal void RecordSale(string shopId, string itemId, int quantity)
    {
        var key = (shopId, itemId);
        int remainingPurchases = GetPurchasedCount(shopId, itemId) - quantity;
        if (remainingPurchases > 0)
            _purchasedCounts[key] = remainingPurchases;
        else
            _purchasedCounts.Remove(key);
    }

    public IEnumerable<(string ShopId, string ItemId, int Count)> AllPurchases =>
        _purchasedCounts.Select(kv => (kv.Key.ShopId, kv.Key.ItemId, kv.Value));

    public void RestorePurchases(IEnumerable<(string ShopId, string ItemId, int Count)> entries)
    {
        _purchasedCounts.Clear();
        foreach (var (shopId, itemId, count) in entries)
        {
            if (count > 0)
                _purchasedCounts[(shopId, itemId)] = count;
        }
    }
}

/// <summary>
/// Transactional shop buy/sell service enforcing R-9 (price override, mission unlock, stock limit, atomic Bag capacity).
/// </summary>
public static class ShopService
{
    public static bool IsItemUnlocked(ShopInventoryEntry entry, IReadOnlySet<string> completedMissions)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(completedMissions);

        return string.IsNullOrEmpty(entry.UnlockMissionId) ||
            completedMissions.Contains(entry.UnlockMissionId);
    }

    /// <summary>
    /// Fills <paramref name="result"/> with the entries of <paramref name="shop"/> offered to the player's path, in shop
    /// order. Weapons of other paths are hidden (R-9, D30); entries whose item is missing are skipped.
    /// </summary>
    public static void CollectOffered(ShopDefinition shop, GameDataSet data, string? classId, List<ShopInventoryEntry> result)
    {
        ArgumentNullException.ThrowIfNull(shop);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(result);

        result.Clear();
        for (int i = 0; i < shop.Inventory.Count; i++)
        {
            var entry = shop.Inventory[i];
            if (data.Items.TryGetValue(entry.ItemId, out var item) && EquipmentRules.IsWearableBy(item, classId))
                result.Add(entry);
        }
    }

    public static int GetUnitBuyPrice(ShopInventoryEntry entry, ItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(item);
        return entry.PriceOverride ?? item.BuyPriceAmber;
    }

    public static bool TryBuy(
        string shopId,
        string itemId,
        int quantity,
        Wallet wallet,
        Bag bag,
        ShopState shopState,
        IReadOnlySet<string> completedMissions,
        string? classId,
        GameDataSet data,
        IEventBus? events,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(wallet);
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(shopState);
        ArgumentNullException.ThrowIfNull(completedMissions);
        ArgumentNullException.ThrowIfNull(data);

        if (quantity <= 0)
        {
            failureReason = "invalid_quantity";
            return false;
        }

        if (!data.Shops.TryGetValue(shopId, out var shop))
        {
            failureReason = "shop_not_found";
            return false;
        }

        var entry = FindEntry(shop, itemId);
        if (entry is null)
        {
            failureReason = "item_not_sold_here";
            return false;
        }

        if (!IsItemUnlocked(entry, completedMissions))
        {
            failureReason = "mission_prerequisite_not_met";
            return false;
        }

        if (shopState.GetRemainingStock(entry) is int remaining && remaining < quantity)
        {
            failureReason = "insufficient_stock";
            return false;
        }

        if (!data.Items.TryGetValue(itemId, out var item))
        {
            failureReason = "item_not_found";
            return false;
        }

        if (!EquipmentRules.IsWearableBy(item, classId))
        {
            failureReason = "wrong_path";
            return false;
        }

        int totalCost = checked(GetUnitBuyPrice(entry, item) * quantity);
        if (!wallet.CanAfford(totalCost))
        {
            failureReason = "insufficient_amber";
            return false;
        }

        if (!bag.CanAdd(item, quantity))
        {
            failureReason = "bag_full";
            return false;
        }

        // Atomic commit after all validations pass
        wallet.TrySpend(totalCost);
        bag.TryAdd(item, quantity);
        shopState.RecordPurchase(shopId, itemId, quantity);

        // A purchase is not a pickup: only the shop event fires, so "collect" objectives ignore it (R1-17).
        events?.Publish(new ShopTransactionCompleted(shopId, itemId, quantity, -totalCost, IsPurchase: true));
        failureReason = null;
        return true;
    }

    /// <summary>
    /// Validates a multi-item purchase against shop rules, stock limits, wallet balance and atomic bag capacity.
    /// </summary>
    public static bool ValidateBuyBatch(
        string shopId,
        IReadOnlyList<(string ItemId, int Quantity)> items,
        Wallet wallet,
        Bag bag,
        ShopState shopState,
        IReadOnlySet<string> completedMissions,
        string? classId,
        GameDataSet data,
        out string? failureReason) =>
        PrepareBuyBatch(shopId, items, wallet, bag, shopState, completedMissions, classId, data,
            out _, out _, out failureReason);

    /// <summary>
    /// Atomically purchases every item in <paramref name="items"/> in one transaction (R-9, R-3).
    /// Either all items are bought and Amber is deducted once, or nothing is mutated.
    /// </summary>
    public static bool TryBuyBatch(
        string shopId,
        IReadOnlyList<(string ItemId, int Quantity)> items,
        Wallet wallet,
        Bag bag,
        ShopState shopState,
        IReadOnlySet<string> completedMissions,
        string? classId,
        GameDataSet data,
        IEventBus? events,
        out string? failureReason)
    {
        if (!PrepareBuyBatch(shopId, items, wallet, bag, shopState, completedMissions, classId, data,
                out var lines, out int totalCost, out failureReason))
        {
            return false;
        }

        wallet.TrySpend(totalCost);
        for (int i = 0; i < lines.Count; i++)
        {
            var (item, qty, lineCost) = lines[i];
            bag.TryAdd(item, qty);
            shopState.RecordPurchase(shopId, item.Id, qty);
            events?.Publish(new ShopTransactionCompleted(shopId, item.Id, qty, -lineCost, IsPurchase: true));
        }

        failureReason = null;
        return true;
    }

    private static bool PrepareBuyBatch(
        string shopId,
        IReadOnlyList<(string ItemId, int Quantity)> items,
        Wallet wallet,
        Bag bag,
        ShopState shopState,
        IReadOnlySet<string> completedMissions,
        string? classId,
        GameDataSet data,
        out List<(ItemDefinition Item, int Quantity, int LineCost)> lines,
        out int totalCost,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(wallet);
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(shopState);
        ArgumentNullException.ThrowIfNull(completedMissions);
        ArgumentNullException.ThrowIfNull(data);

        lines = [];
        totalCost = 0;

        if (items.Count == 0)
        {
            failureReason = "invalid_quantity";
            return false;
        }

        if (!data.Shops.TryGetValue(shopId, out var shop))
        {
            failureReason = "shop_not_found";
            return false;
        }

        var aggregatedQty = new Dictionary<string, int>(StringComparer.Ordinal);
        var bagBatch = new List<(ItemDefinition Item, int Quantity)>(items.Count);

        for (int i = 0; i < items.Count; i++)
        {
            var (itemId, quantity) = items[i];
            if (quantity <= 0)
            {
                failureReason = "invalid_quantity";
                return false;
            }

            var entry = FindEntry(shop, itemId);
            if (entry is null)
            {
                failureReason = "item_not_sold_here";
                return false;
            }

            if (!IsItemUnlocked(entry, completedMissions))
            {
                failureReason = "mission_prerequisite_not_met";
                return false;
            }

            int nextQty = (aggregatedQty.TryGetValue(itemId, out int existingQty) ? existingQty : 0) + quantity;
            aggregatedQty[itemId] = nextQty;

            if (shopState.GetRemainingStock(entry) is int remaining && remaining < nextQty)
            {
                failureReason = "insufficient_stock";
                return false;
            }

            if (!data.Items.TryGetValue(itemId, out var item))
            {
                failureReason = "item_not_found";
                return false;
            }

            if (!EquipmentRules.IsWearableBy(item, classId))
            {
                failureReason = "wrong_path";
                return false;
            }

            int lineCost = checked(GetUnitBuyPrice(entry, item) * quantity);
            totalCost = checked(totalCost + lineCost);
            lines.Add((item, quantity, lineCost));
            bagBatch.Add((item, quantity));
        }

        if (!wallet.CanAfford(totalCost))
        {
            failureReason = "insufficient_amber";
            return false;
        }

        if (!bag.CanAddBatch(bagBatch))
        {
            failureReason = "bag_full";
            return false;
        }

        failureReason = null;
        return true;
    }

    /// <summary>
    /// Sells from the Bag. Any item with a sell price can be sold, the path's starting weapon included (V05: the
    /// village hut sells it back); a sold item listed with a stock limit returns to the stock of the shop that lists it,
    /// even when it is sold at another hut.
    /// </summary>
    public static bool TrySell(
        string shopId,
        int bagSlotIndex,
        int quantity,
        Wallet wallet,
        Bag bag,
        ShopState shopState,
        GameDataSet data,
        IEventBus? events,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(wallet);
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(shopState);
        ArgumentNullException.ThrowIfNull(data);

        if (quantity <= 0)
        {
            failureReason = "invalid_quantity";
            return false;
        }

        if (!data.Shops.TryGetValue(shopId, out var shop))
        {
            failureReason = "shop_not_found";
            return false;
        }

        var stack = bag.GetSlot(bagSlotIndex);
        if (stack is null || stack.Quantity < quantity)
        {
            failureReason = "insufficient_item_quantity";
            return false;
        }

        if (!data.Items.TryGetValue(stack.ItemId, out var item))
        {
            failureReason = "item_not_found";
            return false;
        }

        if (item.SellPriceAmber <= 0)
        {
            failureReason = "item_not_sellable";
            return false;
        }

        if (!bag.TryRemoveFromSlot(bagSlotIndex, quantity, out _))
        {
            failureReason = "remove_failed";
            return false;
        }

        int proceeds = checked(item.SellPriceAmber * quantity);
        wallet.Add(proceeds);
        RestockListingShops(shop, item.Id, quantity, shopState, data);
        events?.Publish(new ShopTransactionCompleted(shopId, item.Id, quantity, proceeds, IsPurchase: false));
        failureReason = null;
        return true;
    }

    /// <summary>
    /// A sold item goes back to the stock-limited shop that sold it, wherever the player sells it (W3 review S7): the
    /// hut the sale happens at first, then every other shop listing the item with a limit, in id order. Each shop gets
    /// back at most what it sold, so no stock ever rises above its limit. Unlimited entries (the V05 starting weapons at
    /// the village hut) have nothing to restock.
    /// </summary>
    private static void RestockListingShops(ShopDefinition sellingShop, string itemId, int quantity, ShopState shopState, GameDataSet data)
    {
        int remaining = Restock(sellingShop, itemId, quantity, shopState);
        if (remaining <= 0)
            return;

        foreach (var shop in data.Shops.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            if (ReferenceEquals(shop, sellingShop))
                continue;
            remaining = Restock(shop, itemId, remaining, shopState);
            if (remaining <= 0)
                return;
        }
    }

    /// <summary>Returns up to <paramref name="quantity"/> to one shop's limited entry; gives back what it could not take.</summary>
    private static int Restock(ShopDefinition shop, string itemId, int quantity, ShopState shopState)
    {
        if (FindEntry(shop, itemId) is not { StockLimit: not null })
            return quantity;

        int returned = Math.Min(quantity, shopState.GetPurchasedCount(shop.Id, itemId));
        if (returned > 0)
            shopState.RecordSale(shop.Id, itemId, returned);
        return quantity - returned;
    }

    private static ShopInventoryEntry? FindEntry(ShopDefinition shop, string itemId)
    {
        for (int i = 0; i < shop.Inventory.Count; i++)
        {
            if (string.Equals(shop.Inventory[i].ItemId, itemId, StringComparison.Ordinal))
                return shop.Inventory[i];
        }
        return null;
    }
}
