namespace AmazoniaSombria.Core.World;

/// <summary>
/// Single owner of "which region is the player in" (§4.4, §8.20.1): point in the region rectangles of the .world.
/// </summary>
public sealed class RegionMap
{
    private readonly IReadOnlyList<RegionLayout> _regions;

    public RegionMap(IReadOnlyList<RegionLayout> regions) => _regions = regions;

    public IReadOnlyList<RegionLayout> Regions => _regions;

    /// <summary>Zone id of the region containing the point, or null outside the world.</summary>
    public string? ZoneAt(float x, float z)
    {
        foreach (var region in _regions)
        {
            if (region.Bounds.Contains(x, z))
                return region.ZoneId;
        }
        return null;
    }
}
