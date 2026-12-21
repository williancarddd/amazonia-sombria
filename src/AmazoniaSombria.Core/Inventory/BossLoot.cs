namespace AmazoniaSombria.Core.Inventory;

/// <summary>One slot of what a fallen boss left behind.</summary>
public readonly record struct LootStack(string ItemId, int Quantity);

/// <summary>
/// The chance drop of a boss rematch (V102): with probability <c>chance</c>, one to <c>maxStacks</c> different items
/// found in the forest, one to <c>maxQuantity</c> of each. Otherwise nothing.
/// </summary>
public static class BossLoot
{
    public static List<LootStack> Roll(Random rng, IReadOnlyList<string> forestItemIds, float chance, int maxStacks, int maxQuantity)
    {
        var loot = new List<LootStack>();
        if (forestItemIds.Count == 0 || rng.NextSingle() >= chance)
            return loot;

        var pool = forestItemIds.ToList();
        int stacks = rng.Next(1, Math.Clamp(maxStacks, 1, pool.Count) + 1);
        for (int i = 0; i < stacks; i++)
        {
            int pick = rng.Next(pool.Count);
            loot.Add(new LootStack(pool[pick], rng.Next(1, Math.Max(1, maxQuantity) + 1)));
            pool.RemoveAt(pick);
        }
        return loot;
    }
}
