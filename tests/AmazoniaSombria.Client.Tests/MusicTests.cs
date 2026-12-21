using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.Scenes;
using AmazoniaSombria.Core.Abstractions;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>Event-driven combat and boss music: crossfades, silence for missing files, and scene selection.</summary>
public sealed class MusicTests
{
    [Fact]
    public void A_new_cue_fades_in_while_the_old_one_fades_out_and_is_released()
    {
        var opened = new Dictionary<string, FakeVoice>();
        var director = new MusicDirector(cue => opened[cue] = new FakeVoice(), () => 0.8f);

        director.Update(MusicDirector.CrossfadeSeconds, "aud_mus_combat");
        Assert.Equal(0.8f, opened["aud_mus_combat"].Gain, 3);

        director.Update(MusicDirector.CrossfadeSeconds / 2f, "aud_mus_miniboss");
        Assert.Equal(0.4f, opened["aud_mus_miniboss"].Gain, 3);
        Assert.Equal(0.4f, opened["aud_mus_combat"].Gain, 3);
        Assert.Equal(1, director.FadingOutCount);

        director.Update(MusicDirector.CrossfadeSeconds / 2f, "aud_mus_miniboss");
        Assert.True(opened["aud_mus_combat"].Disposed);
        Assert.Equal(0, director.FadingOutCount);
        Assert.Equal(0.8f, opened["aud_mus_miniboss"].Gain, 3);
        Assert.Equal(2, opened["aud_mus_miniboss"].Updates); // fed every frame it plays
    }

    [Fact]
    public void No_cue_fades_the_music_out_and_the_bus_volume_applies_every_frame()
    {
        float bus = 1f;
        var voice = new FakeVoice();
        var director = new MusicDirector(_ => voice, () => bus);
        director.Update(MusicDirector.CrossfadeSeconds, "aud_mus_combat");

        bus = 0.25f;
        director.Update(0f, "aud_mus_combat");
        Assert.Equal(0.25f, voice.Gain, 3);

        director.Update(MusicDirector.CrossfadeSeconds, null);
        Assert.True(voice.Disposed);
        Assert.Null(director.CurrentCue);
    }

    [Fact]
    public void A_cue_without_a_file_plays_silence_and_is_logged_once()
    {
        var log = new ListLog();
        var open = MusicDirector.FileOpener(cue => Path.Combine(Path.GetTempPath(), $"missing_{cue}.ogg"), log);
        var director = new MusicDirector(open, () => 1f);

        director.Update(0.1f, "aud_mus_combat");
        director.Update(0.1f, null);
        director.Update(0.1f, "aud_mus_combat");

        Assert.Equal("aud_mus_combat", director.CurrentCue);
        Assert.Single(log.Messages);
    }

    [Fact]
    public void The_topmost_scene_with_an_opinion_chooses_the_music()
    {
        using var stack = new SceneStack();
        stack.Push(new MusicScene("aud_mus_combat"));
        stack.Push(new MusicScene(null)); // e.g. Configurações over gameplay
        Assert.Equal("aud_mus_combat", stack.MusicCue);

        stack.Push(new MusicScene("aud_mus_final_boss"));
        Assert.Equal("aud_mus_final_boss", stack.MusicCue);
    }

    private sealed class FakeVoice : IMusicVoice
    {
        public float Gain { get; set; }
        public int Updates { get; private set; }
        public bool Disposed { get; private set; }
        public void Update() => Updates++;
        public void Dispose() => Disposed = true;
    }

    private sealed class MusicScene(string? cue) : IScene
    {
        public bool BlocksUpdateBelow => false;
        public bool BlocksDrawBelow => false;
        public string? MusicCue => cue;
        public void Enter() { }
        public void Exit() { }
        public void Update(in Core.Time.FrameTime time, in Input.InputFrame input) { }
        public void Draw(Rendering.RenderContext context) { }
    }

    private sealed class ListLog : ILog
    {
        public List<string> Messages { get; } = new();
        public void Write(LogLevel level, string category, string message) => Messages.Add(message);
    }
}
