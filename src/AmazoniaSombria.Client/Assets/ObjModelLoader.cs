using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Assets;

/// <summary>
/// Static 3D Wavefront .obj model split into opaque (BasicEffect) and alpha-cutout (AlphaTestEffect) submeshes.
/// Used for selected 3D environment objects (trees, rocks, structures — D2).
/// </summary>
public sealed class StaticObjModel : IDisposable
{
    public readonly record struct OpaquePart(VertexBuffer Vb, IndexBuffer Ib, int PrimitiveCount, Texture2D Texture);
    public readonly record struct CutoutPart(VertexBuffer Vb, IndexBuffer Ib, int PrimitiveCount, Texture2D Texture, bool Tintable);
    public readonly record struct MaterialSpec(Texture2D Texture, bool IsCutout, Color ShadowColor, Color LitColor, bool Tintable = true);

    public IReadOnlyList<OpaquePart> OpaqueParts { get; }
    public IReadOnlyList<CutoutPart> CutoutParts { get; }
    public BoundingBox LocalBounds { get; }

    /// <summary>Bounds of the geometry within 1.2 m of the base: trunk and roots, posts, walls (collision footprint).</summary>
    public BoundingBox GroundFootprint { get; }
    public float MaxDrawDistance { get; }

    internal StaticObjModel(
        List<OpaquePart> opaqueParts,
        List<CutoutPart> cutoutParts,
        BoundingBox localBounds,
        BoundingBox groundFootprint,
        float maxDrawDistance)
    {
        OpaqueParts = opaqueParts;
        CutoutParts = cutoutParts;
        LocalBounds = localBounds;
        GroundFootprint = groundFootprint;
        MaxDrawDistance = maxDrawDistance;
    }

    public void Dispose()
    {
        foreach (var p in OpaqueParts)
        {
            p.Vb.Dispose();
            p.Ib.Dispose();
        }
        foreach (var p in CutoutParts)
        {
            p.Vb.Dispose();
            p.Ib.Dispose();
        }
    }
}

public static class ObjModelLoader
{
    public static StaticObjModel LoadTree(
        GraphicsDevice device,
        string objPath,
        Texture2D barkTexture,
        Texture2D leafTexture,
        Color leafShadowColor,
        Color leafLitColor,
        float maxDrawDistance = 999f)
    {
        var barkSpec = new StaticObjModel.MaterialSpec(barkTexture, IsCutout: false, Color.White, Color.White);
        var leafSpec = new StaticObjModel.MaterialSpec(leafTexture, IsCutout: true, leafShadowColor, leafLitColor, Tintable: true);
        return Load(device, objPath, mtl =>
            mtl.Contains("Leaf", StringComparison.OrdinalIgnoreCase) ||
            mtl.Contains("Leaves", StringComparison.OrdinalIgnoreCase)
                ? leafSpec
                : barkSpec,
            maxDrawDistance);
    }

    /// <summary>
    /// Loads a model written by tools/import_model.py: the .mtl next to the .obj gives one texture per material
    /// (`map_Kd`, relative path); materials whose name ends in "_cutout" are alpha-tested with a soft top-light
    /// gradient, the others are opaque. Textures come from <paramref name="scope"/>'s path cache: models that share a
    /// texture (bark, leaves) upload it once, and the scope disposes it (R6-16).
    /// </summary>
    public static StaticObjModel LoadWithMaterials(GraphicsDevice device, string objPath, AssetScope scope,
        float maxDrawDistance = 999f)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return LoadWithMaterials(device, objPath,
            (path, cutout) => TextureLoader.LoadWithMipmaps(device, path, scope, true, cutout), maxDrawDistance);
    }

    private static StaticObjModel LoadWithMaterials(GraphicsDevice device, string objPath,
        Func<string, bool, Texture2D> loadTexture, float maxDrawDistance)
    {
        string dir = Path.GetDirectoryName(objPath) ?? ".";
        var specs = new Dictionary<string, StaticObjModel.MaterialSpec>(StringComparer.OrdinalIgnoreCase);
        string? material = null;
        foreach (string raw in File.ReadLines(Path.ChangeExtension(objPath, ".mtl")))
        {
            string line = raw.Trim();
            if (line.StartsWith("newmtl ", StringComparison.Ordinal))
            {
                material = line[7..].Trim();
            }
            else if (line.StartsWith("map_Kd ", StringComparison.Ordinal) && material is not null)
            {
                bool cutout = material.EndsWith("_cutout", StringComparison.OrdinalIgnoreCase);
                var texture = loadTexture(Path.Combine(dir, line[7..].Trim()), cutout);
                specs[material] = cutout
                    ? new StaticObjModel.MaterialSpec(texture, IsCutout: true, ImportedCutoutShadow, Color.White, Tintable: false)
                    : new StaticObjModel.MaterialSpec(texture, IsCutout: false, Color.White, Color.White);
            }
        }
        return Load(device, objPath, name => specs.TryGetValue(name, out var spec) ? spec : null, maxDrawDistance);
    }

    /// <summary>True when the model has a material file with textures (imported by tools/import_model.py).</summary>
    public static bool HasMaterialFile(string objPath)
    {
        string mtl = Path.ChangeExtension(objPath, ".mtl");
        return File.Exists(mtl) && File.ReadLines(mtl).Any(l => l.TrimStart().StartsWith("map_Kd ", StringComparison.Ordinal));
    }

    private static readonly Color ImportedCutoutShadow = new(150, 158, 150);

    /// <summary>
    /// Untextured-material mesh for effects drawn with their own shader (skill VFX pillars, rings, vortex, dome): every
    /// face of the file in one buffer, positions and UVs only, white vertex colour. Same parser as <see cref="Load"/>.
    /// </summary>
    public static UnlitObjMesh LoadUnlitMesh(GraphicsDevice device, string objPath)
    {
        var parsed = Parse(objPath);
        var vertMap = new Dictionary<(int, int, int), int>(256);
        var verts = new List<VertexPositionColorTexture>(256);
        var indices = new List<int>(768);
        foreach (var faces in parsed.FacesByMaterial.Values)
        {
            foreach (var key in faces)
            {
                if (!vertMap.TryGetValue(key, out int idx))
                {
                    idx = verts.Count;
                    vertMap[key] = idx;
                    var uv = key.T >= 0 ? parsed.Uvs[key.T] : Vector2.Zero;
                    verts.Add(new VertexPositionColorTexture(parsed.Positions[key.P], Color.White, uv));
                }
                indices.Add(idx);
            }
        }

        if (verts.Count == 0 || indices.Count < 3)
            throw new InvalidDataException($"OBJ '{objPath}' has no triangles.");

        var vb = new VertexBuffer(device, VertexPositionColorTexture.VertexDeclaration, verts.Count, BufferUsage.WriteOnly);
        vb.SetData(verts.ToArray());
        var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Count, BufferUsage.WriteOnly);
        ib.SetData(indices.ToArray());
        return new UnlitObjMesh(vb, ib, verts.Count, indices.Count / 3);
    }

    private sealed record ParsedObj(
        List<Vector3> Positions,
        List<Vector2> Uvs,
        List<Vector3> Normals,
        Dictionary<string, List<(int P, int T, int N)>> FacesByMaterial,
        Vector3 Min,
        Vector3 Max);

    public static StaticObjModel Load(
        GraphicsDevice device,
        string objPath,
        Func<string, StaticObjModel.MaterialSpec?> resolveMaterial,
        float maxDrawDistance = 999f)
    {
        var parsed = Parse(objPath);
        var positions = parsed.Positions;
        var uvs = parsed.Uvs;
        var normals = parsed.Normals;
        var facesByMtl = parsed.FacesByMaterial;
        var minP = parsed.Min;
        var maxP = parsed.Max;

        var opaqueParts = new List<StaticObjModel.OpaquePart>();
        var cutoutParts = new List<StaticObjModel.CutoutPart>();
        var sunHint = Vector3.Normalize(new Vector3(0.35f, 0.88f, -0.32f));

        foreach (var (mtlName, faces) in facesByMtl)
        {
            if (faces.Count == 0) continue;
            var specOpt = resolveMaterial(mtlName);
            if (specOpt is null) continue;
            var spec = specOpt.Value;

            if (!spec.IsCutout)
            {
                var vertMap = new Dictionary<(int, int, int), int>(faces.Count / 2);
                var verts = new List<VertexPositionNormalTexture>(faces.Count / 2);
                var indices = new int[faces.Count];

                for (int i = 0; i < faces.Count; i++)
                {
                    var key = faces[i];
                    if (!vertMap.TryGetValue(key, out int idx))
                    {
                        idx = verts.Count;
                        vertMap[key] = idx;
                        var p = positions[key.P];
                        var uv = key.T >= 0 ? uvs[key.T] : Vector2.Zero;
                        var n = key.N >= 0 ? normals[key.N] : Vector3.Up;
                        verts.Add(new VertexPositionNormalTexture(p, n, uv));
                    }
                    indices[i] = idx;
                }

                var vb = new VertexBuffer(device, typeof(VertexPositionNormalTexture), verts.Count, BufferUsage.WriteOnly);
                vb.SetData(verts.ToArray());
                var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly);
                ib.SetData(indices);
                opaqueParts.Add(new StaticObjModel.OpaquePart(vb, ib, indices.Length / 3, spec.Texture));
            }
            else
            {
                var partMin = new Vector3(float.MaxValue);
                var partMax = new Vector3(float.MinValue);
                foreach (var f in faces)
                {
                    var p = positions[f.P];
                    partMin = Vector3.Min(partMin, p);
                    partMax = Vector3.Max(partMax, p);
                }
                var crownCenter = (partMin + partMax) * 0.5f;
                float crownHeight = MathF.Max(partMax.Y - partMin.Y, 0.25f);
                float crownRadius = MathF.Max(Vector3.Distance(partMin, partMax) * 0.5f, 0.25f);
                var cShadow = spec.ShadowColor.ToVector3();
                var cLit = spec.LitColor.ToVector3();

                var vertMap = new Dictionary<(int, int, int), int>(faces.Count / 2);
                var verts = new List<VertexPositionColorTexture>(faces.Count / 2);
                var indices = new int[faces.Count];

                for (int i = 0; i < faces.Count; i++)
                {
                    var key = faces[i];
                    if (!vertMap.TryGetValue(key, out int idx))
                    {
                        idx = verts.Count;
                        vertMap[key] = idx;
                        var p = positions[key.P];
                        var uv = key.T >= 0 ? uvs[key.T] : Vector2.Zero;
                        var n = key.N >= 0 ? normals[key.N] : Vector3.Up;

                        float hT = Math.Clamp((p.Y - partMin.Y) / crownHeight, 0f, 1f);
                        var fromCenter = p - crownCenter;
                        float distT = Math.Clamp(fromCenter.Length() / crownRadius, 0f, 1f);
                        var sphereN = fromCenter.LengthSquared() > 1e-4f
                            ? Vector3.Normalize(fromCenter)
                            : Vector3.Up;

                        float sunDot = Vector3.Dot(sphereN, sunHint) * 0.5f + 0.5f;
                        float cardSun = MathF.Abs(Vector3.Dot(n, sunHint)) * 0.16f;
                        float shade = Math.Clamp(hT * 0.50f + sunDot * 0.34f + distT * 0.16f + cardSun - 0.08f, 0f, 1f);
                        float jitter = 0.94f + 0.12f * Hash01(p.X * 13.7f + p.Y * 7.3f + p.Z * 19.1f);
                        var col = Vector3.Lerp(cShadow, cLit, shade) * jitter;

                        verts.Add(new VertexPositionColorTexture(p, new Color(col), uv));
                    }
                    indices[i] = idx;
                }

                var vb = new VertexBuffer(device, typeof(VertexPositionColorTexture), verts.Count, BufferUsage.WriteOnly);
                vb.SetData(verts.ToArray());
                var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly);
                ib.SetData(indices);
                cutoutParts.Add(new StaticObjModel.CutoutPart(vb, ib, indices.Length / 3, spec.Texture, spec.Tintable));
            }
        }

        var footprint = GroundFootprintOf(positions, minP, maxP);
        return new StaticObjModel(opaqueParts, cutoutParts, new BoundingBox(minP, maxP), footprint, maxDrawDistance);
    }

    /// <summary>Object-space bounds and ground footprint of a model, read on the CPU only (classification tests, tools).</summary>
    public static (BoundingBox Bounds, BoundingBox GroundFootprint) ReadBounds(string objPath)
    {
        var parsed = Parse(objPath);
        return (new BoundingBox(parsed.Min, parsed.Max), GroundFootprintOf(parsed.Positions, parsed.Min, parsed.Max));
    }

    /// <summary>Height above the model's base, in metres, under which geometry counts as touching the ground.</summary>
    private const float GroundFootprintHeightMetres = 1.2f;

    private static BoundingBox GroundFootprintOf(List<Vector3> positions, Vector3 minP, Vector3 maxP)
    {
        var footMin = new Vector3(float.MaxValue);
        var footMax = new Vector3(float.MinValue);
        foreach (var p in positions)
        {
            if (p.Y > minP.Y + GroundFootprintHeightMetres)
                continue;
            footMin = Vector3.Min(footMin, p);
            footMax = Vector3.Max(footMax, p);
        }
        return footMin.X <= footMax.X ? new BoundingBox(footMin, footMax) : new BoundingBox(minP, maxP);
    }

    private static ParsedObj Parse(string objPath)
    {
        var positions = new List<Vector3>(4096);
        var uvs = new List<Vector2>(4096);
        var normals = new List<Vector3>(4096);

        var facesByMtl = new Dictionary<string, List<(int P, int T, int N)>>(StringComparer.OrdinalIgnoreCase);
        List<(int P, int T, int N)>? currentList = null;

        var minP = new Vector3(float.MaxValue);
        var maxP = new Vector3(float.MinValue);

        var inv = CultureInfo.InvariantCulture;
        var faceCorners = new List<(int P, int T, int N)>(8);

        foreach (string rawLine in File.ReadLines(objPath))
        {
            var line = rawLine.AsSpan().Trim();
            if (line.IsEmpty || line[0] == '#') continue;

            if (line.StartsWith("v "))
            {
                var parts = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var p = new Vector3(
                    float.Parse(parts[1], inv),
                    float.Parse(parts[2], inv),
                    float.Parse(parts[3], inv));
                positions.Add(p);
                minP = Vector3.Min(minP, p);
                maxP = Vector3.Max(maxP, p);
            }
            else if (line.StartsWith("vt "))
            {
                var parts = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                // Flip V from Blender bottom-origin to MonoGame top-origin.
                uvs.Add(new Vector2(
                    float.Parse(parts[1], inv),
                    1f - float.Parse(parts[2], inv)));
            }
            else if (line.StartsWith("vn "))
            {
                var parts = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var n = new Vector3(
                    float.Parse(parts[1], inv),
                    float.Parse(parts[2], inv),
                    float.Parse(parts[3], inv));
                normals.Add(n.LengthSquared() > 1e-6f ? Vector3.Normalize(n) : Vector3.Up);
            }
            else if (line.StartsWith("usemtl "))
            {
                string mtl = rawLine[7..].Trim();
                if (!facesByMtl.TryGetValue(mtl, out currentList))
                {
                    currentList = new List<(int, int, int)>(2048);
                    facesByMtl[mtl] = currentList;
                }
            }
            else if (line.StartsWith("f "))
            {
                if (currentList is null)
                {
                    if (!facesByMtl.TryGetValue("default", out currentList))
                    {
                        currentList = new List<(int, int, int)>(2048);
                        facesByMtl["default"] = currentList;
                    }
                }

                var parts = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                faceCorners.Clear();
                for (int i = 1; i < parts.Length; i++)
                    faceCorners.Add(ParseFaceToken(parts[i], positions.Count, uvs.Count, normals.Count));

                // Fan-triangulate reversing winding (Blender CCW -> MonoGame CW for CullCounterClockwise).
                for (int i = 1; i < faceCorners.Count - 1; i++)
                {
                    currentList.Add(faceCorners[0]);
                    currentList.Add(faceCorners[i + 1]);
                    currentList.Add(faceCorners[i]);
                }
            }
        }

        return new ParsedObj(positions, uvs, normals, facesByMtl, minP, maxP);
    }

    private static (int P, int T, int N) ParseFaceToken(string token, int pCount, int tCount, int nCount)
    {
        var segs = token.Split('/');
        int p = ResolveIndex(int.Parse(segs[0], CultureInfo.InvariantCulture), pCount);
        int t = segs.Length > 1 && segs[1].Length > 0
            ? ResolveIndex(int.Parse(segs[1], CultureInfo.InvariantCulture), tCount)
            : -1;
        int n = segs.Length > 2 && segs[2].Length > 0
            ? ResolveIndex(int.Parse(segs[2], CultureInfo.InvariantCulture), nCount)
            : -1;
        return (p, t, n);
    }

    private static int ResolveIndex(int raw, int count) => raw > 0 ? raw - 1 : count + raw;

    private static float Hash01(float x)
    {
        float s = MathF.Sin(x * 12.9898f) * 43758.5453f;
        return s - MathF.Floor(s);
    }
}

/// <summary>GPU buffers of an <see cref="ObjModelLoader.LoadUnlitMesh"/> mesh.</summary>
public sealed record UnlitObjMesh(VertexBuffer Vb, IndexBuffer Ib, int VertexCount, int PrimitiveCount) : IDisposable
{
    public void Dispose()
    {
        Vb.Dispose();
        Ib.Dispose();
    }
}
