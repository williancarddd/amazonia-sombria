using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Water;

/// <summary>
/// Compact GPU vertex format for realistic water meshes: carries world position, river flow &amp; shore/waterfall
/// attributes, and exact riverbed elevation so wave swell, seasonal flood feathering, Beer-Lambert depth absorption,
/// refraction and foam are evaluated entirely on the GPU without per-frame CPU vertex uploads.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct WaterVertex : IVertexType
{
    public readonly Vector3 Position;

    /// <summary>X, Y = normalized river flow XZ (0 for pools); Z = shore factor [0..1]; W = waterfall factor [0..1].</summary>
    public readonly Vector4 FlowAndShore;

    /// <summary>X = terrain riverbed Y; Y = 1 for seasonal flood-band vertices, 0 for authored water; Z = 1 for river, 0 for pool; W = reserved.</summary>
    public readonly Vector4 BedAndBand;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(28, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));

    VertexDeclaration IVertexType.VertexDeclaration => Declaration;

    public WaterVertex(Vector3 position, Vector4 flowAndShore, Vector4 bedAndBand)
    {
        Position = position;
        FlowAndShore = flowAndShore;
        BedAndBand = bedAndBand;
    }
}

/// <summary>Static GPU geometry for one water pool or river chain, built by WorldBuilder and drawn by WaterRenderer.</summary>
public sealed class WaterMeshData : IDisposable
{
    public required VertexBuffer Vb { get; init; }
    public required IndexBuffer Ib { get; init; }
    public required BoundingBox Bounds { get; init; }
    public required int PrimitiveCount { get; init; }

    public void Dispose()
    {
        Vb.Dispose();
        Ib.Dispose();
    }
}
