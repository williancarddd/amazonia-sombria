using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;

namespace AmazoniaSombria.Core.Inventory;

public enum EquipmentSlot
{
    Weapon,
    Outfit,
    Talisman,
}

public enum WeaponCombatRange
{
    Melee,
    Ranged,
}

public static class WeaponCombatRangeParser
{
    public static bool TryParse(string? raw, out WeaponCombatRange range)
    {
        if (string.Equals(raw, "melee", StringComparison.OrdinalIgnoreCase))
        {
            range = WeaponCombatRange.Melee;
            return true;
        }
        if (string.Equals(raw, "ranged", StringComparison.OrdinalIgnoreCase))
        {
            range = WeaponCombatRange.Ranged;
            return true;
        }

        range = default;
        return false;
    }
}

public static class EquipmentSlotParser
{
    public static bool TryParse(string? raw, out EquipmentSlot slot)
    {
        if (string.Equals(raw, "weapon", StringComparison.OrdinalIgnoreCase))
        {
            slot = EquipmentSlot.Weapon;
            return true;
        }
        if (string.Equals(raw, "outfit", StringComparison.OrdinalIgnoreCase))
        {
            slot = EquipmentSlot.Outfit;
            return true;
        }
        if (string.Equals(raw, "talisman", StringComparison.OrdinalIgnoreCase))
        {
            slot = EquipmentSlot.Talisman;
            return true;
        }

        slot = default;
        return false;
    }
}

public sealed class ItemStack
{
    public string ItemId { get; }
    public int Quantity { get; internal set; }
    public int CurrentDurability { get; internal set; }

    public ItemStack(string itemId, int quantity, int currentDurability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(quantity, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(currentDurability);

        ItemId = itemId;
        Quantity = quantity;
        CurrentDurability = currentDurability;
    }

    public ItemStack Clone() => new(ItemId, Quantity, CurrentDurability);
}

public readonly record struct EquipmentBonuses(
    int Strength,
    int Dexterity,
    int Vitality,
    int Spirit,
    float AttackPower,
    float Defense);

/// <summary>
/// 20-slot bag enforcing R-3 (fill compatible stacks before allocating empty slots, atomic overflow failure).
/// </summary>
public sealed class Bag
{
    public const int DefaultCapacity = 20;

    private readonly ItemStack?[] _slots;

    public int Capacity => _slots.Length;
    public IReadOnlyList<ItemStack?> Slots => _slots;

    public Bag(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _slots = new ItemStack?[capacity];
    }

    public ItemStack? GetSlot(int index) =>
        index >= 0 && index < _slots.Length ? _slots[index] : null;

    public int CountOf(string itemId)
    {
        int total = 0;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } stack && string.Equals(stack.ItemId, itemId, StringComparison.Ordinal))
                total += stack.Quantity;
        }
        return total;
    }

    public int FindFirstSlot(string itemId)
    {
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } stack && string.Equals(stack.ItemId, itemId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    public bool CanAdd(ItemDefinition item, int quantity, int? durabilityOverride = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (quantity <= 0)
            return false;

        int maxStack = Math.Max(1, item.MaxStack);
        int durability = durabilityOverride ?? item.MaxDurability;
        int remaining = quantity;

        if (maxStack > 1)
        {
            for (int i = 0; i < _slots.Length && remaining > 0; i++)
            {
                if (_slots[i] is { } existing &&
                    string.Equals(existing.ItemId, item.Id, StringComparison.Ordinal) &&
                    existing.CurrentDurability == durability &&
                    existing.Quantity < maxStack)
                {
                    int space = maxStack - existing.Quantity;
                    remaining -= Math.Min(space, remaining);
                }
            }
        }

        if (remaining <= 0)
            return true;

        int emptySlots = 0;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is null)
                emptySlots++;
        }

        int neededSlots = (remaining + maxStack - 1) / maxStack;
        return emptySlots >= neededSlots;
    }

    /// <summary>
    /// Checks whether every item in <paramref name="items"/> can fit into the bag together (R-3), simulating
    /// stack merging and new slot allocation without mutating the bag.
    /// </summary>
    public bool CanAddBatch(IReadOnlyList<(ItemDefinition Item, int Quantity)> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
            return false;

        int emptySlots = 0;
        var simSlots = new List<(string ItemId, int Durability, int Qty, int MaxStack)>(_slots.Length);
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } s)
                simSlots.Add((s.ItemId, s.CurrentDurability, s.Quantity, 0));
            else
                emptySlots++;
        }

        for (int k = 0; k < items.Count; k++)
        {
            var (item, quantity) = items[k];
            ArgumentNullException.ThrowIfNull(item);
            if (quantity <= 0)
                return false;

            int maxStack = Math.Max(1, item.MaxStack);
            int durability = item.MaxDurability;
            int remaining = quantity;

            if (maxStack > 1)
            {
                for (int i = 0; i < simSlots.Count && remaining > 0; i++)
                {
                    var slot = simSlots[i];
                    if (string.Equals(slot.ItemId, item.Id, StringComparison.Ordinal) &&
                        slot.Durability == durability &&
                        slot.Qty < maxStack)
                    {
                        int add = Math.Min(maxStack - slot.Qty, remaining);
                        simSlots[i] = (slot.ItemId, slot.Durability, slot.Qty + add, maxStack);
                        remaining -= add;
                    }
                }
            }

            while (remaining > 0)
            {
                if (emptySlots <= 0)
                    return false;
                emptySlots--;
                int add = Math.Min(maxStack, remaining);
                if (add < maxStack)
                    simSlots.Add((item.Id, durability, add, maxStack));
                remaining -= add;
            }
        }

        return true;
    }

    /// <summary>
    /// Adds items atomically (R-3): returns false without mutating the bag if full quantity cannot fit.
    /// </summary>
    public bool TryAdd(ItemDefinition item, int quantity, int? durabilityOverride = null)
    {
        if (!CanAdd(item, quantity, durabilityOverride))
            return false;

        Compact();

        int maxStack = Math.Max(1, item.MaxStack);
        int durability = durabilityOverride ?? item.MaxDurability;
        int remaining = quantity;

        if (maxStack > 1)
        {
            for (int i = 0; i < _slots.Length && remaining > 0; i++)
            {
                if (_slots[i] is { } existing &&
                    string.Equals(existing.ItemId, item.Id, StringComparison.Ordinal) &&
                    existing.CurrentDurability == durability &&
                    existing.Quantity < maxStack)
                {
                    int add = Math.Min(maxStack - existing.Quantity, remaining);
                    existing.Quantity += add;
                    remaining -= add;
                }
            }
        }

        for (int i = 0; i < _slots.Length && remaining > 0; i++)
        {
            if (_slots[i] is null)
            {
                int add = Math.Min(maxStack, remaining);
                _slots[i] = new ItemStack(item.Id, add, durability);
                remaining -= add;
            }
        }

        return true;
    }

    public bool TryRemove(string itemId, int quantity)
    {
        if (quantity <= 0 || CountOf(itemId) < quantity)
            return false;

        int remaining = quantity;
        for (int i = _slots.Length - 1; i >= 0 && remaining > 0; i--)
        {
            if (_slots[i] is { } stack && string.Equals(stack.ItemId, itemId, StringComparison.Ordinal))
            {
                int take = Math.Min(stack.Quantity, remaining);
                stack.Quantity -= take;
                remaining -= take;
                if (stack.Quantity <= 0)
                    _slots[i] = null;
            }
        }

        Compact();
        return true;
    }

    public bool TryRemoveFromSlot(int slotIndex, int quantity, out ItemStack? removed)
    {
        removed = null;
        if (slotIndex < 0 || slotIndex >= _slots.Length || quantity <= 0)
            return false;

        var stack = _slots[slotIndex];
        if (stack is null || stack.Quantity < quantity)
            return false;

        removed = new ItemStack(stack.ItemId, quantity, stack.CurrentDurability);
        stack.Quantity -= quantity;
        if (stack.Quantity <= 0)
            _slots[slotIndex] = null;
        Compact();
        return true;
    }

    /// <summary>Moves every occupied slot toward index zero while preserving stack order.</summary>
    public void Compact()
    {
        int write = 0;
        for (int read = 0; read < _slots.Length; read++)
        {
            if (_slots[read] is not { } stack)
                continue;
            if (write != read)
            {
                _slots[write] = stack;
                _slots[read] = null;
            }
            write++;
        }
    }

    internal void SetSlotDirect(int slotIndex, ItemStack? stack) => _slots[slotIndex] = stack;

    public void Clear() => Array.Clear(_slots);

    public void RestoreSlot(int slotIndex, ItemStack stack)
    {
        if (slotIndex >= 0 && slotIndex < _slots.Length)
            _slots[slotIndex] = stack;
    }
}

/// <summary>
/// Path restriction on weapons (R-5, D30): a weapon with <c>required_class_id</c> fits only that class, so the
/// path's attack/cast sheet always shows a matching weapon. Items without it (outfits, talismans, the
/// any-path relic) fit every class.
/// </summary>
public static class EquipmentRules
{
    public static bool IsWearableBy(ItemDefinition item, string? classId)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.IsNullOrEmpty(item.RequiredClassId) ||
            string.Equals(item.RequiredClassId, classId, StringComparison.Ordinal);
    }
}

/// <summary>
/// 3-slot equipment set (weapon, outfit, talisman — R-5) honoring R-18 (durability 0 grants zero bonus).
/// <see cref="TryEquipDirect"/> restores trusted state (starting weapon, save load) and skips the path check;
/// player-driven equipping goes through <see cref="TryEquipFromBag"/>.
/// </summary>
public sealed class Equipment
{
    private readonly Dictionary<EquipmentSlot, ItemStack?> _equipped = new()
    {
        [EquipmentSlot.Weapon] = null,
        [EquipmentSlot.Outfit] = null,
        [EquipmentSlot.Talisman] = null,
    };

    public ItemStack? Get(EquipmentSlot slot) => _equipped[slot];

    public IEnumerable<KeyValuePair<EquipmentSlot, ItemStack>> EquippedItems
    {
        get
        {
            foreach (var kv in _equipped)
            {
                if (kv.Value is not null)
                    yield return new KeyValuePair<EquipmentSlot, ItemStack>(kv.Key, kv.Value);
            }
        }
    }

    public bool TryEquipDirect(ItemStack stack, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(data);

        if (!data.Items.TryGetValue(stack.ItemId, out var def) ||
            !EquipmentSlotParser.TryParse(def.EquipmentSlot, out var slot))
            return false;

        _equipped[slot] = stack;
        return true;
    }

    public bool TryEquipFromBag(Bag bag, int bagSlotIndex, GameDataSet data, string? classId)
    {
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(data);

        var stack = bag.GetSlot(bagSlotIndex);
        if (stack is null || stack.Quantity != 1)
            return false;

        if (!data.Items.TryGetValue(stack.ItemId, out var def) ||
            !EquipmentSlotParser.TryParse(def.EquipmentSlot, out var slot) ||
            !EquipmentRules.IsWearableBy(def, classId))
            return false;

        var previous = _equipped[slot];
        _equipped[slot] = stack;
        bag.SetSlotDirect(bagSlotIndex, previous);
        bag.Compact();
        return true;
    }

    public bool TryUnequipToBag(EquipmentSlot slot, Bag bag, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(data);

        var current = _equipped[slot];
        if (current is null)
            return false;

        if (!data.Items.TryGetValue(current.ItemId, out var def))
            return false;

        if (!bag.TryAdd(def, current.Quantity, current.CurrentDurability))
            return false;

        _equipped[slot] = null;
        return true;
    }

    /// <summary>
    /// Aggregates active equipment bonuses, excluding broken items (CurrentDurability == 0, R-18).
    /// </summary>
    public EquipmentBonuses ComputeActiveBonuses(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);

        int str = 0, dex = 0, vit = 0, spi = 0;
        float atk = 0f, def = 0f;

        foreach (var (_, stack) in EquippedItems)
        {
            if (!data.Items.TryGetValue(stack.ItemId, out var item))
                continue;

            // R-18: equipment with durability 0 remains equipped but contributes 0 stat bonus.
            if (item.MaxDurability > 0 && stack.CurrentDurability <= 0)
                continue;

            str += item.BonusStrength;
            dex += item.BonusDexterity;
            vit += item.BonusVitality;
            spi += item.BonusSpirit;
            atk += item.BonusAttackPower;
            def += item.BonusDefense;
        }

        return new EquipmentBonuses(str, dex, vit, spi, atk, def);
    }

    public void SyncAttributes(AttributesComponent attributes, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var bonuses = ComputeActiveBonuses(data);
        attributes.BonusStrength = bonuses.Strength;
        attributes.BonusDexterity = bonuses.Dexterity;
        attributes.BonusVitality = bonuses.Vitality;
        attributes.BonusSpirit = bonuses.Spirit;
    }
}

/// <summary>
/// Dedicated progression tool belt separate from the 20-slot Bag (e.g. lantern, climbing vine).
/// </summary>
public sealed class ToolBelt
{
    private readonly HashSet<string> _tools = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Tools => _tools;
    public bool Has(string itemId) => _tools.Contains(itemId);
    public bool Add(string itemId) => _tools.Add(itemId);
    public bool Remove(string itemId) => _tools.Remove(itemId);
}

/// <summary>
/// Enforces R-11 (death durability loss on equipped and bagged equipment) and R-12 (repair scroll).
/// </summary>
public static class DurabilityRules
{
    public static int DegradeAllOnDeath(
        Equipment equipment,
        Bag bag,
        GameDataSet data,
        DifficultyPresetDefinition difficulty,
        IEventBus? events = null,
        int deathCount = 1)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(difficulty);

        int affected = 0;

        foreach (var (_, stack) in equipment.EquippedItems)
        {
            if (TryDegradeStack(stack, data, difficulty.DeathDurabilityLoss))
                affected++;
        }

        for (int i = 0; i < bag.Capacity; i++)
        {
            if (bag.GetSlot(i) is { } stack && TryDegradeStack(stack, data, difficulty.DeathDurabilityLoss))
                affected++;
        }

        events?.Publish(new EquipmentDegraded(affected, deathCount));
        return affected;
    }

    private static bool TryDegradeStack(ItemStack stack, GameDataSet data, float lossFraction)
    {
        if (lossFraction <= 0f || !data.Items.TryGetValue(stack.ItemId, out var def) || def.MaxDurability <= 0)
            return false;

        // Subtract a tiny epsilon before Ceiling to avoid IEEE-754 float overshoot (e.g. 0.15f * 100 = 15.000001 -> 16).
        double exact = (double)lossFraction * def.MaxDurability;
        int loss = (int)Math.Ceiling(Math.Max(0.0, exact - 1e-5));
        if (loss <= 0)
            return false;

        int next = Math.Max(0, stack.CurrentDurability - loss);
        bool changed = next != stack.CurrentDurability;
        stack.CurrentDurability = next;
        return changed;
    }

    /// <summary>
    /// Consumes one repair scroll to restore every broken equipped or bagged equipment item (R-12).
    /// </summary>
    public static bool TryRepairWithScroll(
        Bag bag,
        Equipment equipment,
        GameDataSet data,
        string scrollItemId,
        IEventBus? events = null)
    {
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(data);

        if (!data.Items.TryGetValue(scrollItemId, out var scrollDef) ||
            !string.Equals(scrollDef.ItemType, "repair", StringComparison.OrdinalIgnoreCase))
            return false;

        if (bag.CountOf(scrollItemId) < 1)
            return false;

        var targets = new List<ItemStack>();
        foreach (var (_, stack) in equipment.EquippedItems)
            if (IsBroken(stack, data)) targets.Add(stack);
        for (int i = 0; i < bag.Capacity; i++)
            if (bag.GetSlot(i) is { } stack && IsBroken(stack, data)) targets.Add(stack);
        if (targets.Count == 0)
            return false;

        if (!bag.TryRemove(scrollItemId, 1))
            return false;

        foreach (var target in targets)
        {
            int restored = data.Items[target.ItemId].MaxDurability - target.CurrentDurability;
            target.CurrentDurability = data.Items[target.ItemId].MaxDurability;
            events?.Publish(new ItemRepaired(target.ItemId, restored));
        }
        return true;
    }

    private static bool IsBroken(ItemStack stack, GameDataSet data) =>
        data.Items.TryGetValue(stack.ItemId, out var def) && def.MaxDurability > 0 && stack.CurrentDurability < def.MaxDurability;
}

/// <summary>
/// Enforces R-4: extracts restore health and/or sap gradually over HealDurationSeconds (3s), gated by the shared
/// extract cooldown (V04).
/// </summary>
public static class ConsumableService
{
    public static bool TryConsumeFromBag(
        Actor actor,
        Bag bag,
        int slotIndex,
        GameDataSet data,
        ConsumableCooldown cooldown,
        IEventBus? events = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(cooldown);

        if (actor.Health is not { IsAlive: true } || !cooldown.IsReady)
            return false;

        var stack = bag.GetSlot(slotIndex);
        if (stack is null || !data.Items.TryGetValue(stack.ItemId, out var def))
            return false;

        if (!string.Equals(def.ItemType, "consumable", StringComparison.OrdinalIgnoreCase))
            return false;

        if (def.HealHealthAmount <= 0f && def.HealSapAmount <= 0f)
            return false;

        // Read the tuning before mutating anything so a missing constant cannot eat the extract.
        float duration = def.HealDurationSeconds > 0f
            ? def.HealDurationSeconds
            : data.GetConstant(BalanceKeys.ConsumableHealDurationSeconds);
        float cooldownSeconds = data.GetConstant(BalanceKeys.ExtractCooldownSeconds);
        float healthPct = data.GetConstant(BalanceKeys.ConsumableHealthPercent);
        float sapPct = data.GetConstant(BalanceKeys.ConsumableSapPercent);

        if (!bag.TryRemoveFromSlot(slotIndex, 1, out _))
            return false;

        if (def.HealHealthAmount > 0f)
        {
            float totalHeal = def.HealHealthAmount + (actor.Health?.Max ?? 0f) * healthPct;
            actor.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.HealHealthOverTime, duration, totalHeal, def.Id));
        }

        if (def.HealSapAmount > 0f)
        {
            float totalSap = def.HealSapAmount + (actor.Sap?.Max ?? 0f) * sapPct;
            actor.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.HealSapOverTime, duration, totalSap, def.Id));
        }

        cooldown.Start(cooldownSeconds);
        events?.Publish(new ItemConsumed(def.Id));
        return true;
    }
}
