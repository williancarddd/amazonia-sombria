using System.Text.Json;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.Input;

/// <summary>What the pointer is over, requested by the top scene each frame (IScene.Cursor).</summary>
public enum CursorState
{
    Default,
    Hover,
    Blocked,
    Interact,
    Attack,
}

/// <summary>
/// Hardware mouse cursor from the generated cursor set (catalog folder 'ui_cursors', D19): one sheet per pixel size
/// ("cursors_&lt;size&gt;.png" + .json with a normalized hotspot per cursor). Picks the size closest to 32 px × UI scale,
/// shows "pressed" while the left button is held over a default/hover pointer, and keeps the system arrow when the
/// art is missing. Owned by Client/Input because only this namespace may touch <see cref="Mouse"/> (I-3).
/// </summary>
public sealed class CursorService : IDisposable
{
    private const string AssetId = "ui_cursors";
    private const int BaseSizePx = 32;
    private static readonly int[] Sizes = [32, 48, 64, 96];

    private readonly Dictionary<(string Id, int Size), MouseCursor> _cursors = new();
    private (string Id, int Size)? _applied;
    private (string Id, int Wanted)? _lastRequest;

    public CursorService(GraphicsDevice device, AssetCatalog? assets, ILog? log)
    {
        if (assets is null || !assets.Entries.ContainsKey(AssetId))
            return;

        foreach (int size in Sizes)
        {
            try
            {
                LoadSheet(device, assets.ResolveInFolder(AssetId, $"cursors_{size}.png"), size);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                log?.Warn("Input", $"Cursor sheet {size}px unavailable, keeping the system cursor: {ex.Message}");
            }
        }
        if (_cursors.Count > 0)
            log?.Info("Input", $"Loaded {_cursors.Count} hardware cursors.");
    }

    /// <param name="primaryHeld">Left button state from this frame's <see cref="InputFrame"/> (no second device poll).</param>
    public void Apply(CursorState requested, float uiScale, bool primaryHeld)
    {
        if (_cursors.Count == 0)
            return;

        string id = requested switch
        {
            CursorState.Hover => "hover",
            CursorState.Blocked => "blocked",
            CursorState.Interact => "interact",
            CursorState.Attack => "attack",
            _ => "default",
        };
        if (id is "default" or "hover" && primaryHeld)
            id = "pressed";

        int wanted = (int)MathF.Round(BaseSizePx * Math.Max(1f, uiScale));
        if (_lastRequest == (id, wanted))
            return; // same pointer as last frame: nothing to look up or apply
        _lastRequest = (id, wanted);

        int size = 0;
        int bestDistance = int.MaxValue;
        foreach (int candidate in Sizes)
        {
            int distance = Math.Abs(candidate - wanted);
            if (distance < bestDistance && _cursors.ContainsKey((id, candidate)))
            {
                size = candidate;
                bestDistance = distance;
            }
        }
        if (size == 0 || _applied == (id, size))
            return;

        Mouse.SetCursor(_cursors[(id, size)]);
        _applied = (id, size);
    }

    public void Dispose()
    {
        if (_applied is not null)
            Mouse.SetCursor(MouseCursor.Arrow);
        foreach (var cursor in _cursors.Values)
            cursor.Dispose();
        _cursors.Clear();
    }

    private void LoadSheet(GraphicsDevice device, string pngPath, int size)
    {
        if (!File.Exists(pngPath))
            return;

        using var doc = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(pngPath, ".json")));
        using var stream = File.OpenRead(pngPath);
        using var sheet = Texture2D.FromStream(device, stream); // straight alpha, as the OS cursor expects
        int cw = doc.RootElement.GetProperty("cell_width").GetInt32();
        int ch = doc.RootElement.GetProperty("cell_height").GetInt32();
        var pixels = new Color[cw * ch];

        foreach (var icon in doc.RootElement.GetProperty("icons").EnumerateArray())
        {
            var src = new Rectangle(icon.GetProperty("col").GetInt32() * cw, icon.GetProperty("row").GetInt32() * ch, cw, ch);
            sheet.GetData(0, src, pixels, 0, pixels.Length);
            using var cell = new Texture2D(device, cw, ch);
            cell.SetData(pixels);

            var hotspot = icon.GetProperty("hotspot");
            int hx = Math.Clamp((int)MathF.Round(hotspot[0].GetSingle() * (cw - 1)), 0, cw - 1);
            int hy = Math.Clamp((int)MathF.Round(hotspot[1].GetSingle() * (ch - 1)), 0, ch - 1);
            _cursors[(icon.GetProperty("id").GetString()!, size)] = MouseCursor.FromTexture2D(cell, hx, hy);
        }
    }
}
