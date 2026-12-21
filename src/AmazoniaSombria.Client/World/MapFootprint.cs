using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// One placed prop as a map reader sees it from above: where it stands and how wide it covers.
/// The kind only classifies; the palette belongs to whoever draws the map.
/// </summary>
public readonly record struct MapFootprint(Vector2 CenterXZ, float RadiusMetres, MapFootprintKind Kind);

public enum MapFootprintKind
{
    /// <summary>Tree crowns, which hide the ground under them.</summary>
    Canopy,

    /// <summary>Boulders and outcrops.</summary>
    Rock,

    /// <summary>Bushes, ferns and flowers: ground cover that tints without hiding.</summary>
    Undergrowth,
}
