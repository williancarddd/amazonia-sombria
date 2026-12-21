using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Core.Actors;

namespace AmazoniaSombria.Client.UI.Hud;

/// <summary>What a hotbar cell shows.</summary>
public enum HotbarCellKind
{
    /// <summary>Keyboard skill slot (<see cref="HotbarCell.SkillSlot"/>).</summary>
    Skill,
}

/// <summary>One cell of the bottom hotbar; <see cref="SkillSlot"/> is the ability slot it casts.</summary>
public readonly record struct HotbarCell(HotbarCellKind Kind, int SkillSlot, GameAction Action);

/// <summary>
/// The bottom hotbar as data: 7 skill-only slots mapped to keys 1–7, in screen order.
/// Both HUD styles (sculpted atlas and procedural fallback) draw from this one list, and every screen that shows the
/// hotbar uses <see cref="SkillSlotCount"/>.
/// </summary>
public static class HotbarModel
{
    /// <summary>Keyboard skill slots shown and assignable: the ability hotbar's size (7).</summary>
    public const int SkillSlotCount = AbilitySetComponent.HotbarSize;

    private static readonly GameAction[] SkillActions =
    [
        GameAction.Skill1, GameAction.Skill2, GameAction.Skill3, GameAction.Skill4,
        GameAction.Skill5, GameAction.Skill6, GameAction.Skill7,
    ];

    public static IReadOnlyList<HotbarCell> Cells { get; } =
    [
        new HotbarCell(HotbarCellKind.Skill, 0, GameAction.Skill1),
        new HotbarCell(HotbarCellKind.Skill, 1, GameAction.Skill2),
        new HotbarCell(HotbarCellKind.Skill, 2, GameAction.Skill3),
        new HotbarCell(HotbarCellKind.Skill, 3, GameAction.Skill4),
        new HotbarCell(HotbarCellKind.Skill, 4, GameAction.Skill5),
        new HotbarCell(HotbarCellKind.Skill, 5, GameAction.Skill6),
        new HotbarCell(HotbarCellKind.Skill, 6, GameAction.Skill7),
    ];

    /// <summary>Key action that casts keyboard skill slot <paramref name="slot"/> (0-based).</summary>
    public static GameAction SkillAction(int slot) => SkillActions[Math.Clamp(slot, 0, SkillSlotCount - 1)];

    /// <summary>Skill slot whose key was pressed this frame, or -1.</summary>
    public static int PressedSkillSlot(in InputFrame input)
    {
        for (int i = 0; i < SkillSlotCount; i++)
        {
            if (input.IsPressed(SkillActions[i]))
                return i;
        }
        return -1;
    }

    /// <summary>Next keyboard slot for "click to cycle": the first empty slot, else the one after the current.</summary>
    public static int NextCycleSlot(int currentSlot, Func<int, bool> isEmpty)
    {
        ArgumentNullException.ThrowIfNull(isEmpty);
        if (currentSlot is >= 0 and < SkillSlotCount)
            return (currentSlot + 1) % SkillSlotCount;
        for (int i = 0; i < SkillSlotCount; i++)
        {
            if (isEmpty(i))
                return i;
        }
        return 0;
    }
}
