using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Scenes;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>§8.4 invariants: only the top scene gets input, one Exit per Enter, and R6-02 (no same-frame replay).</summary>
public sealed class SceneStackTests
{
    private static readonly FrameTime Frame = new(1f / 60f, GameClock.FixedDeltaSeconds, 1, 0f, 0d);

    private static InputFrame Pressed(GameAction action) =>
        new(Vector2.Zero, Point.Zero, InputFrame.Bit(action), InputFrame.Bit(action), 0);

    private static readonly InputFrame Idle = new(Vector2.Zero, Point.Zero, 0, 0, 0);

    [Fact]
    public void SceneStack_PushedDuringUpdate_GetsNoInputThatFrame()
    {
        var stack = new SceneStack();
        var settings = new RecordingScene("settings");
        var menu = new RecordingScene("menu") { OnUpdate = (s, input) =>
        {
            if (input.IsPressed(GameAction.Attack))
                s.Push(settings);
        } };
        menu.Stack = stack;
        stack.Push(menu);

        // The click that opens Settings must not reach Settings (it used to change a slider under the cursor).
        stack.Update(in Frame, Pressed(GameAction.Attack));
        Assert.Equal(0, settings.UpdateCount);
        Assert.Equal(1, settings.EnterCount);

        stack.Update(in Frame, in Idle);
        Assert.Equal(1, settings.UpdateCount);
        Assert.DoesNotContain(settings.ReceivedPresses, p => p != 0);
    }

    [Fact]
    public void SceneStack_OnlyTopSceneReceivesInput()
    {
        var stack = new SceneStack();
        var below = new RecordingScene("below");
        var overlay = new RecordingScene("overlay") { BlocksUpdateBelow = false };
        stack.Push(below);
        stack.Push(overlay);

        stack.Update(in Frame, Pressed(GameAction.Confirm));

        Assert.Equal(1, below.UpdateCount);
        Assert.Equal(1, overlay.UpdateCount);
        Assert.Equal(0UL, below.ReceivedPresses[0]);
        Assert.Equal(InputFrame.Bit(GameAction.Confirm), overlay.ReceivedPresses[0]);
    }

    [Fact]
    public void SceneStack_BlockingSceneStopsUpdatesBelow()
    {
        var stack = new SceneStack();
        var below = new RecordingScene("below");
        var top = new RecordingScene("top") { BlocksUpdateBelow = true };
        stack.Push(below);
        stack.Push(top);

        stack.Update(in Frame, in Idle);

        Assert.Equal(0, below.UpdateCount);
        Assert.Equal(1, top.UpdateCount);
    }

    [Fact]
    public void SceneStack_PopDuringUpdate_RevealedSceneStartsNextFrame()
    {
        var stack = new SceneStack();
        var below = new RecordingScene("gameplay");
        var settings = new RecordingScene("settings") { OnUpdate = (s, input) =>
        {
            if (input.IsPressed(GameAction.Cancel))
                s.Pop();
        } };
        settings.Stack = stack;
        stack.Push(below);
        stack.Push(settings);

        // Esc closes Settings; the same Esc must not also pause the game underneath.
        stack.Update(in Frame, Pressed(GameAction.Cancel));
        Assert.Equal(0, below.UpdateCount);

        stack.Update(in Frame, in Idle);
        Assert.Equal(1, below.UpdateCount);
    }

    [Fact]
    public void SceneStack_ExitIsCalledExactlyOncePerEnter()
    {
        var stack = new SceneStack();
        var a = new RecordingScene("a");
        var b = new RecordingScene("b");
        var c = new RecordingScene("c");

        stack.Push(a);
        stack.Push(b);
        stack.Pop();
        stack.Pop();
        stack.Pop(); // popping an empty stack is a no-op
        stack.Push(a);
        stack.ReplaceAll(c);
        stack.Dispose();

        Assert.Equal(a.EnterCount, a.ExitCount);
        Assert.Equal(b.EnterCount, b.ExitCount);
        Assert.Equal(c.EnterCount, c.ExitCount);
        Assert.Equal(2, a.EnterCount);
        Assert.Equal(1, c.ExitCount);
        Assert.Equal(0, stack.Count);
    }

    [Fact]
    public void SceneStack_ReplaceAllDuringUpdate_StopsTheFrame()
    {
        var stack = new SceneStack();
        var next = new RecordingScene("next");
        var loading = new RecordingScene("loading") { OnUpdate = (s, _) => s.ReplaceAll(next) };
        loading.Stack = stack;
        stack.Push(loading);

        stack.Update(in Frame, Pressed(GameAction.Confirm));

        Assert.Equal(1, loading.ExitCount);
        Assert.Equal(0, next.UpdateCount);
        Assert.Same(next, stack.Top);
    }

    [Fact]
    public void SceneStack_HandOver_EntersTheNewSceneBeforeTheOnesBelowExit()
    {
        var log = new List<string>();
        var stack = new SceneStack();
        var menu = new RecordingScene("menu") { Log = log };
        var loading = new RecordingScene("loading") { Log = log };
        var gameplay = new RecordingScene("gameplay") { Log = log };
        stack.Push(menu);
        stack.Push(loading);

        stack.HandOver(gameplay);

        Assert.Equal(["enter menu", "enter loading", "enter gameplay", "exit loading", "exit menu"], log);
        Assert.Same(gameplay, stack.Top);
        Assert.Equal(1, stack.Count);
    }

    [Fact]
    public void SceneStack_HandOver_WhenEnterThrows_LeavesTheStackAsItWas()
    {
        var stack = new SceneStack();
        var loading = new RecordingScene("loading");
        var broken = new RecordingScene("gameplay") { OnEnter = () => throw new InvalidOperationException("enter failed") };
        stack.Push(loading);

        Assert.Throws<InvalidOperationException>(() => stack.HandOver(broken));

        // The loading screen is still up (it shows the error) and the scene that never entered gets no Exit.
        Assert.Same(loading, stack.Top);
        Assert.Equal(1, stack.Count);
        Assert.Equal(0, loading.ExitCount);
        Assert.Equal(0, broken.ExitCount);

        // A hand-over requested from inside Update stops the frame like any other stack change.
        var next = new RecordingScene("next");
        var other = new RecordingScene("other") { OnUpdate = (s, _) => s.HandOver(next) };
        other.Stack = stack;
        stack.Push(other);
        stack.Update(in Frame, in Idle);
        Assert.Same(next, stack.Top);
        Assert.Equal(0, next.UpdateCount);
        Assert.Equal(1, loading.ExitCount);
    }

    private sealed class RecordingScene(string name) : IScene
    {
        public string Name { get; } = name;
        public SceneStack? Stack { get; set; }
        public Action<SceneStack, InputFrame>? OnUpdate { get; init; }
        public Action? OnEnter { get; init; }
        public List<string>? Log { get; init; }
        public bool BlocksUpdateBelow { get; init; } = true;
        public bool BlocksDrawBelow => true;
        public int EnterCount { get; private set; }
        public int ExitCount { get; private set; }
        public int UpdateCount { get; private set; }
        public List<ulong> ReceivedPresses { get; } = [];

        public void Enter()
        {
            EnterCount++;
            Log?.Add("enter " + Name);
            OnEnter?.Invoke();
        }

        public void Exit()
        {
            ExitCount++;
            Log?.Add("exit " + Name);
        }

        public void Update(in FrameTime time, in InputFrame input)
        {
            UpdateCount++;
            ReceivedPresses.Add(input.PressedMask);
            if (Stack is not null)
                OnUpdate?.Invoke(Stack, input);
        }

        public void Draw(RenderContext context)
        {
        }

        public override string ToString() => Name;
    }
}
