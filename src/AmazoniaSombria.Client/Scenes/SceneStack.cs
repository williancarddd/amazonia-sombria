using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Core.Time;

namespace AmazoniaSombria.Client.Scenes;

public interface IScene
{
    bool BlocksUpdateBelow { get; }
    bool BlocksDrawBelow { get; }
    void Enter();
    void Exit();
    void Update(in FrameTime time, in InputFrame input);
    void Draw(RenderContext context);

    /// <summary>Pointer state for what is under the mouse, read by GameHost after Update (hover, blocked, ...).</summary>
    CursorState Cursor => CursorState.Default;

    /// <summary>
    /// Music asset (<c>audio_music</c>) this scene wants playing, or null for no opinion; read by GameHost through
    /// <see cref="SceneStack.MusicCue"/>, so a menu pushed over gameplay keeps the active music.
    /// </summary>
    string? MusicCue => null;
}

/// <summary>
/// Pushdown automaton scene stack (§8.4): only the top scene receives input,
/// and scenes below update/draw while unobstructed.
/// </summary>
public sealed class SceneStack : IDisposable
{
    private readonly List<IScene> _stack = new();

    // Bumped by every push/pop, so Update notices a scene changing the stack from inside its own Update.
    private int _structureVersion;

    public IScene? Top => _stack.Count > 0 ? _stack[^1] : null;
    public int Count => _stack.Count;

    /// <summary>The music the topmost scene with an opinion asks for (<see cref="IScene.MusicCue"/>), or null.</summary>
    public string? MusicCue
    {
        get
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
            {
                if (_stack[i].MusicCue is { } cue)
                    return cue;
            }
            return null;
        }
    }

    public void Push(IScene scene)
    {
        _stack.Add(scene);
        _structureVersion++;
        scene.Enter();
    }

    public void Pop()
    {
        if (_stack.Count == 0) return;
        var top = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        _structureVersion++;
        top.Exit();
    }

    public void ReplaceAll(IScene scene)
    {
        Clear();
        Push(scene);
    }

    /// <summary>
    /// Replaces every scene with <paramref name="scene"/>, entering it first: it is pushed on top and, only once its
    /// <see cref="IScene.Enter"/> returned, the scenes below exit (top-down). If Enter throws, the scene is taken off the
    /// stack again (it never entered, so it gets no Exit) and the stack is left as it was, so the scene that asked for
    /// the hand-over can still show the failure (the loading screen's error state, R2 review).
    /// </summary>
    /// <exception cref="AggregateException">One or more of the scenes below failed to exit (all of them were removed).</exception>
    public void HandOver(IScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _stack.Add(scene);
        _structureVersion++;
        try
        {
            scene.Enter();
        }
        catch
        {
            int failed = _stack.LastIndexOf(scene);
            if (failed >= 0)
                _stack.RemoveAt(failed);
            _structureVersion++;
            throw;
        }

        List<Exception>? failures = null;
        for (int i = _stack.LastIndexOf(scene) - 1; i >= 0; i--)
        {
            var below = _stack[i];
            _stack.RemoveAt(i);
            _structureVersion++;
            try
            {
                below.Exit();
            }
            catch (Exception ex)
            {
                (failures ??= []).Add(ex);
            }
        }

        if (failures is not null)
            throw new AggregateException("One or more scenes failed to exit.", failures);
    }

    public void Clear()
    {
        List<Exception>? failures = null;
        while (_stack.Count > 0)
        {
            try
            {
                Pop();
            }
            catch (Exception ex)
            {
                (failures ??= []).Add(ex);
            }
        }

        if (failures is not null)
            throw new AggregateException("One or more scenes failed to exit.", failures);
    }

    /// <summary>
    /// Updates the unblocked scenes from the bottom up; the top one gets <paramref name="input"/>. The top is fixed
    /// before the loop: a scene pushed (or revealed) during this frame starts next frame, so the click or Enter that
    /// opened Settings is never replayed into Settings itself (R6-02).
    /// </summary>
    public void Update(in FrameTime time, in InputFrame input)
    {
        if (_stack.Count == 0) return;

        int top = _stack.Count - 1;
        int firstUpdate = top;
        while (firstUpdate > 0 && !_stack[firstUpdate].BlocksUpdateBelow)
            firstUpdate--;

        int version = _structureVersion;
        var emptyInput = new InputFrame(default, input.CursorPosition, 0, 0, 0);
        for (int i = firstUpdate; i <= top; i++)
        {
            var scene = _stack[i];
            if (i == top)
                scene.Update(in time, in input);
            else
                scene.Update(in time, in emptyInput);
            if (_structureVersion != version)
                break;
        }
    }

    public void Draw(RenderContext context)
    {
        if (_stack.Count == 0) return;

        int firstDraw = _stack.Count - 1;
        while (firstDraw > 0 && !_stack[firstDraw].BlocksDrawBelow)
            firstDraw--;

        for (int i = firstDraw; i < _stack.Count; i++)
            _stack[i].Draw(context);
    }

    public void Dispose() => Clear();
}
