namespace AmazoniaSombria.Core.World;

/// <summary>Ground material per 1 m cell over the whole world (§8.20.5, I-14).</summary>
public sealed class GroundMaterialGrid
{
    private readonly GroundMaterial[] _cells;

    public GroundMaterialGrid(int width, int depth, GroundMaterial[] cells)
    {
        if (cells.Length != width * depth)
            throw new ArgumentException($"Expected {width * depth} cells, got {cells.Length}.", nameof(cells));
        Width = width;
        Depth = depth;
        _cells = cells;
    }

    public int Width { get; }
    public int Depth { get; }

    public GroundMaterial At(float x, float z) =>
        _cells[Math.Clamp((int)MathF.Floor(z), 0, Depth - 1) * Width + Math.Clamp((int)MathF.Floor(x), 0, Width - 1)];
}
