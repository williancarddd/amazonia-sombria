using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

/// <summary>
/// Amber ring that blooms where the player clicks (generated 4-frame strip "click_burst" in the 'ui_cursors' folder),
/// drawn above every scene in UI space. Purely cosmetic; does nothing when the art is missing.
/// </summary>
public sealed class ClickBurstOverlay : IDisposable
{
    private const string AssetId = "ui_cursors";
    private const float FramesPerSecond = 14f;
    private const int DrawSize = 44;     // virtual px (1280x720 UI space)
    private const int MaxBursts = 6;

    private readonly UiAtlas? _atlas;
    private readonly List<UiAtlasRegion> _frames = [];
    private readonly List<(Vector2 Center, float Age)> _bursts = [];

    public ClickBurstOverlay(GraphicsDevice device, AssetCatalog? assets, ILog? log)
    {
        if (assets is null || !assets.Entries.ContainsKey(AssetId))
            return;

        string path = assets.ResolveInFolder(AssetId, "click_burst.png");
        if (!File.Exists(path))
            return;

        try
        {
            _atlas = UiAtlas.Load(device, path, mipmaps: true);
            for (int i = 0; _atlas.TryGet($"burst_{i}", out var frame); i++)
                _frames.Add(frame);
        }
        catch (Exception ex)
        {
            log?.Warn("UI", $"Click burst unavailable: {ex.Message}");
        }
    }

    public void Trigger(Point virtualPosition)
    {
        if (_frames.Count == 0)
            return;
        if (_bursts.Count >= MaxBursts)
            _bursts.RemoveAt(0);
        _bursts.Add((virtualPosition.ToVector2(), 0f));
    }

    public void Update(float realDeltaSeconds)
    {
        float lifetime = _frames.Count / FramesPerSecond;
        for (int i = _bursts.Count - 1; i >= 0; i--)
        {
            var (center, age) = _bursts[i];
            age += realDeltaSeconds;
            if (age >= lifetime)
                _bursts.RemoveAt(i);
            else
                _bursts[i] = (center, age);
        }
    }

    public void Draw(SpriteBatch sb, DisplayService display)
    {
        if (_bursts.Count == 0)
            return;

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);
        foreach (var (center, age) in _bursts)
        {
            var frame = _frames[Math.Min(_frames.Count - 1, (int)(age * FramesPerSecond))];
            var dest = new Rectangle((int)center.X - DrawSize / 2, (int)center.Y - DrawSize / 2, DrawSize, DrawSize);
            sb.Draw(frame.Texture, dest, frame.Source, Color.White);
        }
        sb.End();
    }

    public void Dispose() => _atlas?.Dispose();
}
