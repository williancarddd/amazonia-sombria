using AmazoniaSombria.Client.Assets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.World;

/// <summary>Terrain/solid vertex: position, normal, RGB albedo, alpha material blend weight, and UV.</summary>
internal readonly struct TerrainVertex(Vector3 pos, Vector3 normal, Color color, Vector2 uv) : IVertexType
{
    public readonly Vector3 Position = pos;
    public readonly Vector3 Normal = normal;
    public readonly Color Color = color;
    public readonly Vector2 TextureCoordinate = uv;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(24, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(28, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

    VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>One 32 x 32 m block of the terrain mesh (§8.20.3), with its CPU copy for the live ground recolour.</summary>
internal sealed class TerrainChunk
{
    public required VertexBuffer Vb;
    public required IndexBuffer Ib;
    public required BoundingBox Bounds;
    public int PrimitiveCount;

    /// <summary>Sampled vertices, kept so the chunk can be recoloured from the live ground layer without re-sampling the relief.</summary>
    public required TerrainVertex[] Verts;

    /// <summary>Centre on the XZ plane, for deciding which chunks are near enough to refresh.</summary>
    public Vector2 CentreXZ;

    /// <summary>The colour inputs that never change, cached on the first live refresh (R7-13); null until then.</summary>
    public TerrainColourCache? ColourCache;
}

/// <summary>
/// Per-vertex inputs of the terrain colour that do not depend on the live ground layer or the season (R7-13): the
/// blended material colour, the trail colour, the cliff colour and its weight, the wet-bed colour and the smoothed
/// water. A refresh only re-blends these with the live wear, damp and water level, and skips chunks where those did
/// not change.
/// </summary>
internal sealed class TerrainColourCache(int vertexCount)
{
    public readonly Vector3[] Base = new Vector3[vertexCount];
    public readonly Vector3[] Trail = new Vector3[vertexCount];
    public readonly Vector3[] Cliff = new Vector3[vertexCount];
    public readonly float[] CliffWeight = new float[vertexCount];
    public readonly Vector3[] WetBed = new Vector3[vertexCount];
    public readonly float[] WaterY = new float[vertexCount];      // NaN when no water nearby
    public readonly float[] WaterCoverage = new float[vertexCount];
    public readonly bool[] PaintedTrail = new bool[vertexCount];

    /// <summary>Live inputs last applied, quantised to bytes: wear, damp.</summary>
    public readonly byte[] AppliedWear = new byte[vertexCount];
    public readonly byte[] AppliedDamp = new byte[vertexCount];
    public float AppliedSeasonOffset = float.NaN;
}

/// <summary>Lit, vertex-coloured solid geometry: bridge decks and procedural Root Seal walls.</summary>
internal sealed class SolidMesh
{
    public required VertexBuffer Vb;
    public required IndexBuffer Ib;
    public required BoundingBox Bounds;
    public int PrimitiveCount;
    public string? SealZoneId;
    public BoundingBox? SealBlocker;
    public int SealHandle = -1;
    public bool Visible = true;
}

/// <param name="World">Placement (scale · yaw · translation).</param>
/// <param name="Bounds">World bounds of the model as placed (collision, shadows, map).</param>
/// <param name="CullBounds"><see cref="Bounds"/> grown by the farthest the wind can move it (R7-07).</param>
/// <param name="StageScale">Life-stage scale of a plant relative to its placement (1 when whole).</param>
internal readonly record struct PropInstance(Matrix World, BoundingBox Bounds, BoundingBox CullBounds,
    Vector3 BarkTint, Vector3 LeafTint, float StageScale = 1f, bool Visible = true);

/// <summary>
/// One instance that survived culling. <paramref name="World"/> draws the opaque parts (trunk, branches, rock) and
/// <paramref name="LeafWorld"/> the cutout parts, so a tree keeps its trunk planted while its canopy leans with the
/// wind when the wind shader is missing (D42). They are the same matrix otherwise.
/// </summary>
internal readonly record struct VisibleProp(Matrix World, Matrix LeafWorld, Vector3 BarkTint, Vector3 LeafTint);

/// <summary>
/// One loaded scenery model, how it behaves (<see cref="SceneryClassifier"/>) and every placed instance of it.
/// Replaces the parallel index sets the world builder used to keep per behaviour (R7-02, R7-12).
/// </summary>
internal sealed class SceneryBatch
{
    private const float MinCrownMetres = 0.2f;

    public SceneryBatch(StaticObjModel model, in SceneryModelInfo info, bool isStructure, int capacity, bool walkableTop = false)
    {
        Model = model;
        Info = info;
        Class = SceneryClassifier.Classify(info);
        IsStructure = isStructure;
        WalkableTop = walkableTop;
        Instances = new List<PropInstance>(capacity);
        Visible = new List<VisibleProp>(capacity);

        var b = model.LocalBounds;
        ModelHeight = b.Max.Y - b.Min.Y;
        if (Class.Motion == SceneryMotion.Canopy)
        {
            float pivotY = b.Min.Y + ModelHeight * WindField.CanopyPivotFraction;
            float crownRadius = MathF.Max(MathF.Max(b.Max.X - b.Min.X, b.Max.Z - b.Min.Z) * 0.5f, MinCrownMetres);
            CrownShape = new Vector3(pivotY, MathF.Max(b.Max.Y - pivotY, MinCrownMetres), crownRadius);
            SwayReach = WindField.MaxCanopyDisplacement(CrownShape.Y);
        }
        else if (Class.Motion == SceneryMotion.Bush)
        {
            SwayReach = WindField.MaxBushDisplacement(ModelHeight);
        }
    }

    public StaticObjModel Model { get; }
    public SceneryModelInfo Info { get; }
    public SceneryClass Class { get; }

    /// <summary>Placed as a catalogued structure or landmark (not part of the scattered vegetation).</summary>
    public bool IsStructure { get; }

    /// <summary>True when actors can step or jump onto the top surface of this model's blocker.</summary>
    public bool WalkableTop { get; }

    /// <summary>Unscaled model height, in model metres.</summary>
    public float ModelHeight { get; }

    /// <summary>Canopy crown in object space: (pivot Y, crown height, crown radius). Zero for non-canopies.</summary>
    public Vector3 CrownShape { get; }

    /// <summary>Farthest the wind can move a vertex, in object space. Zero for rigid models.</summary>
    public Vector3 SwayReach { get; }

    public List<PropInstance> Instances { get; }

    /// <summary>Per-frame scratch: the instances that survived culling.</summary>
    public List<VisibleProp> Visible { get; }

    public int Add(Matrix world, Vector3 barkTint, Vector3 leafTint)
    {
        var bounds = TransformBounds(Model.LocalBounds, world);
        Instances.Add(new PropInstance(world, bounds, Inflate(bounds, world), barkTint, leafTint));
        return Instances.Count - 1;
    }

    public void SetWorld(int index, Matrix world, float stageScale)
    {
        var bounds = TransformBounds(Model.LocalBounds, world);
        Instances[index] = Instances[index] with
        {
            World = world,
            Bounds = bounds,
            CullBounds = Inflate(bounds, world),
            StageScale = stageScale,
        };
    }

    public void SetVisible(int index, bool visible) =>
        Instances[index] = Instances[index] with { Visible = visible };

    private BoundingBox Inflate(BoundingBox bounds, Matrix world)
    {
        if (SwayReach == Vector3.Zero)
            return bounds;
        var grow = SwayReach * world.Right.Length(); // uniform placement scale
        return new BoundingBox(bounds.Min - grow, bounds.Max + grow);
    }

    public static BoundingBox TransformBounds(BoundingBox local, Matrix world)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? local.Min.X : local.Max.X,
                (i & 2) == 0 ? local.Min.Y : local.Max.Y,
                (i & 4) == 0 ? local.Min.Z : local.Max.Z);
            var w = Vector3.Transform(corner, world);
            min = Vector3.Min(min, w);
            max = Vector3.Max(max, w);
        }
        return new BoundingBox(min, max);
    }
}
