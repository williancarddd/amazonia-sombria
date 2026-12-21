using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// V63: when a dialogue opens, the advance presses (Enter, Space, interact, click) wait out a short real-time grace, so a
/// Space pressed to jump never skips an unseen line; Esc closes at once, and the grace restarts with each new dialogue.
/// </summary>
public sealed class DialogueInputGateTests
{
    private const float Grace = 0.30f;
    private const float Frame = 1f / 60f;

    private static readonly GameDataSet Data = new(
        [], [], [], [], [], [], [],
        dialogues:
        [
            new DialogueDefinition("dlg_a", null, "npc_ambient", null,
            [
                new DialogueLineDefinition(1, null, "neutral", "line one", null),
                new DialogueLineDefinition(2, null, "neutral", "line two", null),
                new DialogueLineDefinition(3, null, "neutral", "line three", null),
            ]),
        ]);

    private static MouseState Mouse(bool left = false) =>
        new(0, 0, 0, left ? ButtonState.Pressed : ButtonState.Released, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released);

    /// <summary>Real device frames through the real bindings, so Space presses Jump and MenuConfirm together.</summary>
    private sealed class Keyboard
    {
        private readonly InputService _service = new(new InputBindings());

        public Keyboard() => _service.Build(new KeyboardState(), Mouse());

        public InputFrame Press(params Keys[] keys) => _service.Build(new KeyboardState(keys), Mouse());

        public InputFrame Click() => _service.Build(new KeyboardState(), Mouse(left: true));

        public InputFrame Idle() => _service.Build(new KeyboardState(), Mouse());
    }

    private static DialogueRunner OpenDialogue()
    {
        var runner = new DialogueRunner();
        Assert.True(runner.TryStart("dlg_a", Data));
        return runner;
    }

    [Fact]
    public void SpaceOnTheOpeningFrameAndWithinTheGrace_DoesNotAdvance()
    {
        var gate = new DialogueInputGate(Grace);
        var runner = OpenDialogue();
        var keys = new Keyboard();

        var space = keys.Press(Keys.Space);
        Assert.True(space.IsPressed(GameAction.Jump)); // the jump press the player meant
        Assert.Equal(DialogueInputAction.None, gate.Read(runner, in space, Frame));
        Assert.True(gate.IsHoldingBack);

        // Pressed again (and clicked, and interact) inside the 0.3 s of real time: still held back.
        float elapsed = 0f;
        for (int i = 0; i < 16; i++)
        {
            var frame = (i % 4) switch
            {
                0 => keys.Press(Keys.Space),
                1 => keys.Press(Keys.Enter),
                2 => keys.Click(),
                _ => keys.Press(Keys.E),
            };
            elapsed += Frame;
            Assert.Equal(DialogueInputAction.None, gate.Read(runner, in frame, Frame));
            keys.Idle();
        }

        Assert.True(elapsed < Grace);
        Assert.Equal(0, runner.CurrentIndex);
    }

    [Fact]
    public void AfterTheGrace_SpaceAdvances()
    {
        var gate = new DialogueInputGate(Grace);
        var runner = OpenDialogue();
        var keys = new Keyboard();

        var idle = keys.Idle();
        gate.Read(runner, in idle, Frame); // the frame the dialogue appears
        for (float t = 0f; t < Grace; t += Frame)
            gate.Read(runner, in idle, Frame);

        Assert.False(gate.IsHoldingBack);
        var space = keys.Press(Keys.Space);
        Assert.Equal(DialogueInputAction.Advance, gate.Read(runner, in space, Frame));
    }

    [Fact]
    public void EscDuringTheGrace_ClosesAtOnce()
    {
        var gate = new DialogueInputGate(Grace);
        var runner = OpenDialogue();
        var keys = new Keyboard();

        var esc = keys.Press(Keys.Escape);
        Assert.Equal(DialogueInputAction.Close, gate.Read(runner, in esc, Frame));
    }

    [Fact]
    public void AKeyHeldSinceBeforeTheDialogueOpened_NeverAdvancesIt()
    {
        var gate = new DialogueInputGate(Grace);
        var keys = new Keyboard();
        keys.Press(Keys.Space); // pressed to jump, the dialogue opens while it is still held
        var runner = OpenDialogue();

        for (int i = 0; i < 40; i++)
        {
            var held = keys.Press(Keys.Space);
            Assert.True(held.IsHeld(GameAction.MenuConfirm));
            Assert.Equal(DialogueInputAction.None, gate.Read(runner, in held, Frame));
        }
        Assert.False(gate.IsHoldingBack);
    }

    [Fact]
    public void LinesAfterTheGraceAdvanceNormally_AndANewDialogueRestartsIt()
    {
        var gate = new DialogueInputGate(Grace);
        var runner = OpenDialogue();
        var keys = new Keyboard();
        var idle = keys.Idle();
        gate.Read(runner, in idle, Frame);
        for (float t = 0f; t < Grace; t += Frame)
            gate.Read(runner, in idle, Frame);

        // Each later line advances on the very next press: the grace belongs to the opening only.
        var space = keys.Press(Keys.Space);
        Assert.Equal(DialogueInputAction.Advance, gate.Read(runner, in space, Frame));
        Assert.True(runner.Advance());
        keys.Idle();
        var enter = keys.Press(Keys.Enter);
        Assert.Equal(DialogueInputAction.Advance, gate.Read(runner, in enter, Frame));
        Assert.True(runner.Advance());
        keys.Idle();
        Assert.False(runner.Advance()); // finished

        // The same dialogue opened again is a new opening: the grace starts over.
        Assert.True(runner.TryStart("dlg_a", Data));
        var again = keys.Press(Keys.Space);
        Assert.Equal(DialogueInputAction.None, gate.Read(runner, in again, Frame));
        Assert.True(gate.IsHoldingBack);
    }

    [Fact]
    public void AStalledFrame_DoesNotSpendTheWholeGrace()
    {
        var gate = new DialogueInputGate(Grace);
        var runner = OpenDialogue();
        var keys = new Keyboard();
        var idle = keys.Idle();
        gate.Read(runner, in idle, Frame);

        // A 0.5 s hitch (a portrait loading) counts as at most MaxGraceStepSeconds.
        var space = keys.Press(Keys.Space);
        Assert.Equal(DialogueInputAction.None, gate.Read(runner, in space, 0.5f));
        Assert.True(gate.IsHoldingBack);
    }

    [Fact]
    public void Grace_ComesFromBalanceConstants()
    {
        var data = new GameDataSet([], [], [], [], [], [], [new BalanceConstantDefinition(BalanceKeys.DialogueAdvanceGraceSeconds, 0.30f, "seconds", "")]);
        Assert.Equal(0.30f, DialogueInputGate.FromData(data).GraceSeconds, 5);

        var missing = new GameDataSet([], [], [], [], [], [], []);
        Assert.ThrowsAny<Exception>(() => DialogueInputGate.FromData(missing));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DialogueInputGate(-0.1f));
    }
}
