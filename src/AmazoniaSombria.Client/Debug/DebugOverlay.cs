#if DEBUG
using System.Diagnostics;
using System.Globalization;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Scenes.Gameplay;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Debug;

/// <summary>
/// Lightweight F3 performance overlay and F12 on-demand screenshot capture (DEBUG builds only).
/// </summary>
public sealed class DebugOverlay
{
    /// <summary>NFR-1 asks for the p99 over a 600-frame window.</summary>
    private const int SampleCount = 600;
    private readonly float[] _frameMs = new float[SampleCount];
    private readonly float[] _sorted = new float[SampleCount];
    private long _lastTimestamp;
    private int _cursor;
    private int _filled;

    public bool Visible { get; set; }

    /// <summary>
    /// Records the wall-clock time since the previous call, measured with <see cref="Stopwatch"/> rather than
    /// taken from GameTime, so the overlay shows the real frame pacing whatever the host loop reports (R6-01).
    /// Call once per frame.
    /// </summary>
    public void RecordFrame()
    {
        long now = Stopwatch.GetTimestamp();
        if (_lastTimestamp != 0)
        {
            _frameMs[_cursor] = (float)Stopwatch.GetElapsedTime(_lastTimestamp, now).TotalMilliseconds;
            _cursor = (_cursor + 1) % SampleCount;
            if (_filled < SampleCount) _filled++;
        }
        _lastTimestamp = now;
    }

    public void Draw(RenderContext ctx, BitmapFont font, Texture2D pixel, AudioService audio, GameplayScene? gameplay, bool devModeEnabled)
    {
        if (!Visible || _filled == 0) return;

        Array.Copy(_frameMs, _sorted, _filled);
        Array.Sort(_sorted, 0, _filled);
        float avgMs = 0f;
        for (int i = 0; i < _filled; i++) avgMs += _sorted[i];
        avgMs /= _filled;
        float p99Ms = _sorted[Math.Min(_filled - 1, (int)(_filled * 0.99f))];
        float fps = avgMs > 0.01f ? 1000f / avgMs : 0f;

        long memMb = GC.GetTotalMemory(false) / (1024 * 1024);
        string[] lines =
        [
            $"FPS: {fps:F0}  avg: {avgMs:F2} ms  p99: {p99Ms:F2} ms",
            $"GC: {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}  Heap: {memMb} MB",
            $"Audio: {audio.LoadedCueCount} cues  voices: {audio.ActiveVoiceCount}  loops: {audio.ActiveLoopCount}",
            gameplay is not null
                ? $"Ambience: {gameplay.AmbientVoices}/{gameplay.AmbientEmitters} positional emitters playing"
                : "Press F3 to hide | F12 screenshot",
            gameplay is not null
                ? $"Pos: ({gameplay.PlayerPosition.X:F1}, {gameplay.PlayerPosition.Y:F2}, {gameplay.PlayerPosition.Z:F1})  Surface: {gameplay.PlayerSurface}"
                : "Scene: Menu",
            gameplay is not null
                ? $"Nature: {gameplay.NatureInstances}  Blockers: {gameplay.StaticBlockers}  Time: {gameplay.FormattedTime}"
                : "Press F3 to hide | F12 screenshot",
            gameplay is not null
                ? $"Ground: live cells {gameplay.SurfaceLiveCells}  wear {gameplay.SurfaceTrailWear:F2}  mud {gameplay.SurfaceMudLevel:F2}"
                : "Press F3 to hide | F12 screenshot",
            gameplay is not null
                ? $"Feet: mud load {gameplay.FootMudLoad:F2}  prints {gameplay.FootprintCount}  flora {gameplay.FloraDamagedCount}/{gameplay.FloraCount} damaged"
                : "Press F3 to hide | F12 screenshot",
            gameplay is not null
                ? $"Season: {gameplay.CurrentSeason}  water {gameplay.SeasonWaterOffset:+0.00;-0.00} m  rain {gameplay.RainIntensity:F2}"
                : "Press F3 to hide | F12 screenshot",
            gameplay is not null
                ? $"Water GPU: NS={(gameplay.WaterNavierStokes ? "ON" : "OFF")}  Refract={(gameplay.WaterRefraction ? "ON" : "OFF")}  sim {gameplay.WaterSimCpuMs:F2} ms  disturbers {gameplay.WaterDisturbers}"
                : "Press F3 to hide | F12 screenshot",
            $"DevMode: {((gameplay?.IsDevMode ?? devModeEnabled) ? "ON (all zones/skills/tools; K -> switch path)" : "OFF (story progression)")}",
        ];

        var sb = ctx.SpriteBatch;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, ctx.Display.UiTransform);

        sb.Draw(pixel, new Rectangle(14, 52, 560, lines.Length * 22 + 16), new Color(8, 12, 10, 195));
        for (int i = 0; i < lines.Length; i++)
            font.Draw(sb, lines[i], new Vector2(24f, 60f + i * 22f), new Color(185, 240, 195), 0.56f, shadow: false);

        sb.End();
    }
}

public static class ScreenshotCapture
{
    public static string SaveBackbuffer(GraphicsDevice device, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        int w = device.PresentationParameters.BackBufferWidth;
        int h = device.PresentationParameters.BackBufferHeight;
        var data = new Color[w * h];
        device.GetBackBufferData(data);

        using var tex = new Texture2D(device, w, h, false, SurfaceFormat.Color);
        tex.SetData(data);

        string name = $"shot_{DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture)}.png";
        string path = Path.Combine(outputDirectory, name);
        using var fs = File.Create(path);
        tex.SaveAsPng(fs, w, h);
        return path;
    }
}
#endif
