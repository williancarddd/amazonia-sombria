using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>§8.3: a synthetic device state gives the expected frame; one-shot presses survive frames with no fixed step.</summary>
public sealed class InputFrameTests
{
    private static MouseState Mouse(int x = 0, int y = 0, bool left = false) =>
        new(x, y, 0, left ? ButtonState.Pressed : ButtonState.Released, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released);

    [Fact]
    public void Build_WKey_MovesAndNavigates()
    {
        var service = new InputService(new InputBindings());
        service.Build(new KeyboardState(), Mouse());

        var frame = service.Build(new KeyboardState(Keys.W), Mouse());

        Assert.True(frame.IsPressed(GameAction.MoveUp));
        Assert.True(frame.IsPressed(GameAction.NavigateUp));
        Assert.Equal(-1f, frame.Move.Y);
    }

    [Fact]
    public void Build_AfterRebindingMoveUp_WStillNavigatesButNoLongerMoves()
    {
        var bindings = new InputBindings();
        bindings.TryRebind(GameAction.MoveUp, Keys.I);
        var service = new InputService(bindings);
        service.Build(new KeyboardState(), Mouse());

        var frame = service.Build(new KeyboardState(Keys.W), Mouse());

        Assert.False(frame.IsHeld(GameAction.MoveUp));
        Assert.True(frame.IsPressed(GameAction.NavigateUp));

        var arrow = service.Build(new KeyboardState(Keys.Up), Mouse());
        Assert.True(arrow.IsHeld(GameAction.MoveUp)); // arrows always move
    }

    [Fact]
    public void Build_SpaceConfirmsOnlyTheFrontEndMenus_EnterConfirmsEverywhere()
    {
        // V52: Space is Jump in the world (D32) and a confirm only in the menus and dialogue (MenuConfirm); the
        // in-game modals read Confirm, which Space never presses.
        var service = new InputService(new InputBindings());
        service.Build(new KeyboardState(), Mouse());

        var space = service.Build(new KeyboardState(Keys.Space), Mouse());
        Assert.True(space.IsPressed(GameAction.MenuConfirm));
        Assert.False(space.IsPressed(GameAction.Confirm));
        Assert.True(space.IsPressed(GameAction.Jump));

        service.Build(new KeyboardState(), Mouse());
        var enter = service.Build(new KeyboardState(Keys.Enter), Mouse());
        Assert.True(enter.IsPressed(GameAction.Confirm));
        Assert.True(enter.IsPressed(GameAction.MenuConfirm));
        Assert.False(enter.IsPressed(GameAction.Jump));
    }

    [Fact]
    public void Build_SpaceStillConfirmsMenusAfterJumpIsRebound()
    {
        var bindings = new InputBindings();
        bindings.TryRebind(GameAction.Jump, Keys.V);
        var service = new InputService(bindings);
        service.Build(new KeyboardState(), Mouse());

        var space = service.Build(new KeyboardState(Keys.Space), Mouse());

        Assert.True(space.IsPressed(GameAction.MenuConfirm));
        Assert.False(space.IsPressed(GameAction.Jump));
    }

    [Fact]
    public void Build_DeleteKey_IsTheDeleteEntryAction()
    {
        var service = new InputService(new InputBindings());
        service.Build(new KeyboardState(), Mouse());

        Assert.True(service.Build(new KeyboardState(Keys.Delete), Mouse()).IsPressed(GameAction.DeleteEntry));
    }

    [Fact]
    public void Build_PointerMoved_OnlyWhenThePositionChanges()
    {
        var service = new InputService(new InputBindings());

        Assert.False(service.Build(new KeyboardState(), Mouse(100, 100)).PointerMoved); // first sample: no history
        Assert.False(service.Build(new KeyboardState(), Mouse(100, 100)).PointerMoved);
        Assert.True(service.Build(new KeyboardState(), Mouse(101, 100)).PointerMoved);
        Assert.False(service.Build(new KeyboardState(), Mouse(101, 100, left: true)).PointerMoved);
    }

    [Fact]
    public void FirstSample_AlreadyHeldKeyOrMouseButton_DoesNotReportPressed()
    {
        var service = new InputService(new InputBindings());

        var first = service.Build(new KeyboardState(Keys.Escape), Mouse(696, 460, left: true));
        Assert.False(first.IsPressed(GameAction.UiClick));
        Assert.False(first.IsPressed(GameAction.Cancel));
        Assert.Null(first.FirstPressedKey);
        Assert.False(first.PointerMoved);
        Assert.True(first.IsHeld(GameAction.UiClick));
        Assert.True(first.IsHeld(GameAction.Cancel));

        var released = service.Build(new KeyboardState(), Mouse(696, 460, left: false));
        Assert.False(released.IsHeld(GameAction.UiClick));
        Assert.False(released.IsHeld(GameAction.Cancel));

        var pressedAgain = service.Build(new KeyboardState(Keys.Escape), Mouse(696, 460, left: true));
        Assert.True(pressedAgain.IsPressed(GameAction.UiClick));
        Assert.True(pressedAgain.IsPressed(GameAction.Cancel));
    }

    [Fact]
    public void Buffer_PressOnZeroStepFrame_ReachesTheNextStep()
    {
        var buffer = new FixedStepInputBuffer();
        var jump = new InputFrame(Vector2.Zero, Point.Zero, InputFrame.Bit(GameAction.Jump), InputFrame.Bit(GameAction.Jump), 0);
        var idle = new InputFrame(Vector2.Zero, Point.Zero, 0, 0, 0);

        buffer.ForFirstStep(in jump, fixedSteps: 0);
        Assert.True(buffer.HasPending);

        var first = buffer.ForFirstStep(in idle, fixedSteps: 1);
        Assert.True(first.IsPressed(GameAction.Jump));
        Assert.False(buffer.HasPending);

        Assert.False(buffer.ForFirstStep(in idle, fixedSteps: 1).IsPressed(GameAction.Jump));
    }

    [Fact]
    public void Buffer_Clear_DropsHeldPresses()
    {
        var buffer = new FixedStepInputBuffer();
        var dodge = new InputFrame(Vector2.Zero, Point.Zero, InputFrame.Bit(GameAction.Dodge), 0, 0);

        buffer.ForFirstStep(in dodge, fixedSteps: 0);
        buffer.Clear();

        Assert.False(buffer.ForFirstStep(new InputFrame(Vector2.Zero, Point.Zero, 0, 0, 0), fixedSteps: 1).IsPressed(GameAction.Dodge));
    }

    [Fact]
    public void Buffer_DodgeDuringHitStop_IsNotLost()
    {
        // R4-02: the player is hit (hit-stop) and dodges inside the freeze.
        var clock = new GameClock();
        var buffer = new FixedStepInputBuffer();
        var dodge = new InputFrame(Vector2.Zero, Point.Zero, InputFrame.Bit(GameAction.Dodge), InputFrame.Bit(GameAction.Dodge), 0);
        var idle = new InputFrame(Vector2.Zero, Point.Zero, 0, 0, 0);

        clock.HitStop(0.07f);
        int steps = clock.Advance(1f / 60f);
        Assert.Equal(0, steps);
        buffer.ForFirstStep(in dodge, steps);

        int dodgesSeen = 0;
        for (int frame = 0; frame < 10; frame++)
        {
            steps = clock.Advance(1f / 60f);
            var stepInput = buffer.ForFirstStep(in idle, steps);
            for (int s = 0; s < steps; s++)
            {
                if (stepInput.IsPressed(GameAction.Dodge))
                    dodgesSeen++;
                stepInput = stepInput.ConsumeOneShot();
            }
        }

        Assert.Equal(1, dodgesSeen);
    }

    [Fact]
    public void Buffer_At144Hz_EveryPressReachesExactlyOneStep()
    {
        // With the host loop no longer fixed (R6-01), most 144 Hz frames run no step.
        var clock = new GameClock();
        var buffer = new FixedStepInputBuffer();
        var press = new InputFrame(Vector2.Zero, Point.Zero, InputFrame.Bit(GameAction.Jump), InputFrame.Bit(GameAction.Jump), 0);
        var idle = new InputFrame(Vector2.Zero, Point.Zero, 0, 0, 0);

        int pressesSent = 0;
        int pressesSeen = 0;
        for (int frame = 0; frame < 288; frame++)
        {
            bool pressThisFrame = frame % 37 == 0; // presses far enough apart that each one is distinct
            if (pressThisFrame)
                pressesSent++;
            int steps = clock.Advance(1f / 144f);
            var stepInput = buffer.ForFirstStep(pressThisFrame ? press : idle, steps);
            for (int s = 0; s < steps; s++)
            {
                if (stepInput.IsPressed(GameAction.Jump))
                    pressesSeen++;
                stepInput = stepInput.ConsumeOneShot();
            }
        }

        Assert.Equal(pressesSent, pressesSeen);
    }
}
