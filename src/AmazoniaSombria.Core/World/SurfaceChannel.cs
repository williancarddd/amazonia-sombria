namespace AmazoniaSombria.Core.World;

/// <summary>
/// The four mutable ground channels that gameplay writes into <see cref="SurfaceState"/> and that an
/// <c>ITerrainQuery</c> implementation reads back when classifying a surface.
/// Each channel is stored as one byte per cell and is normalised to [0, 1] on read.
/// </summary>
public enum SurfaceChannel
{
    /// <summary>
    /// Water soaked into the ground: rain, splashes and shoreline spray. Reclassifies dry floor as mud
    /// and darkens it. Dries the fastest of the four channels.
    /// </summary>
    Wetness = 0,

    /// <summary>
    /// Mud picked up on a wet cell and dropped on a dry one (dirty feet). Independent of
    /// <see cref="Wetness"/> so a dried-out mud track still reads as mud until it weathers away.
    /// </summary>
    MudLoad = 1,

    /// <summary>
    /// Accumulated foot traffic. Once it passes the trail threshold the ground cover reads as a bare
    /// trail, which is how a path the player actually walks becomes visible instead of a hand-authored one.
    /// </summary>
    Trample = 2,

    /// <summary>
    /// Burns, blast marks and dug ground. The slowest channel; a zero decay rate makes it last the
    /// whole session.
    /// </summary>
    Scar = 3,
}
