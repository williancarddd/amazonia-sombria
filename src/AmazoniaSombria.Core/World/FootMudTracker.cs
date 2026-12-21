using AmazoniaSombria.Core.Events;

namespace AmazoniaSombria.Core.World;

/// <summary>What one footstep did to the ground and to the boot that took it.</summary>
/// <param name="DepositedToGround">Mud written into <see cref="SurfaceChannel.MudLoad"/>, normalised.</param>
/// <param name="LoadAfter">Mud still on the foot after the step, normalised.</param>
/// <param name="LeavesPrint">Whether the step is dirty or soft enough to be worth stamping a print.</param>
public readonly record struct FootstepMark(float DepositedToGround, float LoadAfter, bool LeavesPrint);

/// <summary>
/// Mud carried on one actor's feet. Stepping in water or mud loads the boot up; every step taken
/// afterwards on drier ground leaves a share of that load behind, so a creek crossing trails out across
/// the forest floor and fades as the actor walks it off.
/// </summary>
/// <remarks>
/// One instance per actor. The pickup is asymptotic (a boot cannot get more than fully muddy) and the
/// deposit is a fixed share of what is left, which makes the load decay geometrically: the first steps
/// out of the creek are the dirtiest and the track thins out naturally without needing a step counter.
/// </remarks>
public sealed class FootMudTracker
{
    private readonly FootMudProfile _profile;

    public FootMudTracker(FootMudProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    /// <summary>Mud currently on the feet, in [0, 1].</summary>
    public float Load { get; private set; }

    /// <summary>True once the feet are dirty enough to leave something behind.</summary>
    public bool IsDirty => Load >= _profile.MinVisibleLoad;

    /// <summary>
    /// Processes one footstep at <paramref name="x"/>, <paramref name="z"/> on
    /// <paramref name="surface"/>, writing any mud left behind into <paramref name="state"/>.
    /// </summary>
    public FootstepMark Step(SurfaceMaterial surface, float x, float z, SurfaceState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        bool onWetGround = surface is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater or SurfaceMaterial.Mud;
        if (onWetGround)
        {
            // Asymptotic pickup towards a fully loaded boot.
            Load += _profile.PickupPerStep * (1f - Load);
            Load = Math.Clamp(Load, 0f, 1f);

            // A print in mud or water reads from its shape, not from carried dirt.
            return new FootstepMark(0f, Load, true);
        }

        if (Load < _profile.MinVisibleLoad)
        {
            Load = 0f;
            return new FootstepMark(0f, 0f, false);
        }

        float deposited = Load * _profile.DepositFraction;
        Load -= deposited;
        if (Load < _profile.MinVisibleLoad)
            Load = 0f;

        state.Deposit(SurfaceChannel.MudLoad, x, z, deposited, _profile.DepositRadiusMetres);
        return new FootstepMark(deposited, Load, true);
    }

    /// <summary>Wipes the feet clean, for a teleport, a respawn or a loaded save.</summary>
    public void Reset() => Load = 0f;
}
