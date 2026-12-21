using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Builds the terrain mesh (§8.20.3): 32 x 32 m chunks at 1 m resolution, coloured by the painted ground materials, the
/// live ground layer (trampling, damp) and the season's water level. It only builds and recolours the chunks;
/// <see cref="Rendering.Terrain.TerrainRenderer"/> draws them (R7-12).
/// </summary>
internal sealed class TerrainMeshBuilder : IDisposable
{
    /// <summary>Edge of one terrain block and the quads along it; the water mesh splits its quads the same way.</summary>
    internal const float ChunkSizeMeters = 32f;
    internal const int ChunkQuads = 32;

    private readonly GraphicsDevice _device;
    private readonly WorldLayout _layout;
    private readonly TerrainField _terrain;
    private readonly WaterMeshBuilder _water;
    private readonly bool _hasTerrainTexture;
    private int _groundRefreshCursor;

    /// <param name="water">Smoothed water surface the bank and riverbed colours sample; build it first.</param>
    /// <param name="hasTerrainTexture">The authored ground albedo loaded (otherwise the procedural fallback palette is used).</param>
    public TerrainMeshBuilder(GraphicsDevice device, WorldLayout layout, TerrainField terrain, WaterMeshBuilder water, bool hasTerrainTexture)
    {
        _device = device;
        _layout = layout;
        _terrain = terrain;
        _water = water;
        _hasTerrainTexture = hasTerrainTexture;
    }

    /// <summary>The chunks built by <see cref="Build"/>, row by row.</summary>
    public TerrainChunk[] Chunks { get; private set; } = [];

    /// <summary>Macro variation of the ground colour: three FBM octave bands (75, 25 and 9 m) and their weights (D45).</summary>
    private const float PatchLargeMetres = 75f;
    private const float PatchMediumMetres = 25f;
    private const float PatchSmallMetres = 9f;
    private const float PatchLargeWeight = 0.55f;
    private const float PatchMediumWeight = 0.32f;
    private const float PatchSmallWeight = 0.13f;
    private const float CliffNoiseMetres = 45f;

    /// <summary>Steepness (1 − normal.y) where the ground starts and finishes turning to cliff rock.</summary>
    private const float CliffStartSteepness = 0.14f;
    private const float CliffFullSteepness = 0.36f;

    /// <summary>Live ground: how fast trampling wears the cover to bare trail, and the most it can.</summary>
    private const float WearToTrailGain = 1.15f;
    private const float MaxWearBlend = 0.85f;

    /// <summary>Live ground: damp darkening gain and cap, and the colour damp soil multiplies the ground by.</summary>
    private const float DampGain = 0.80f;
    private const float MaxDampBlend = 0.78f;
    private const float MinDampLevel = 0.01f;
    private static readonly Vector3 DampSoilFactor = new(0.52f, 0.46f, 0.38f);
    private static readonly Vector3 DampSoilFallback = new(0.21f, 0.17f, 0.12f);

    /// <summary>Banks: how deep the bed must be to read fully submerged, how high above water the wet band reaches, its falloff.</summary>
    private const float SubmergedFullDepthMetres = 0.32f;
    private const float WetBankHeightMetres = 0.60f;
    private const float WetBankFalloffPerMetre = 5.2f;
    private static readonly Vector3 SubmergedTint = new(0.72f, 0.70f, 0.62f);
    private static readonly Vector3 DampBankTint = new(0.68f, 0.66f, 0.58f);
    private const float SubmergedBedBlend = 0.82f;
    private const float WetBankBedShare = 0.35f;
    private const float WetBankBlend = 0.88f;

    /// <summary>
    /// Re-basing of the photographic ground albedo when the terrain started receiving the sun (R7-01, V18). The D45
    /// values had been pushed past 1.0 to make up for the unlit ground (which only ever got ~0.4 of its light); with
    /// the sun back, flat ground at noon gets ~2.4x more light, so the albedo is scaled down to keep the approved
    /// D45/D50 mood: noon reads slightly brighter (legibility), dusk darker, slopes gain relief shading, and every
    /// albedo stays within 0..1. The single knob for recalibrating the ground brightness. Owner decision V60
    /// ("Equilibrar"): 0.48 -> 0.56, so dusk looks close to before the lighting fix and noon reads ~15% brighter.
    /// </summary>
    internal const float TexturedGroundExposure = 0.56f;

    /// <summary>Material borders blend over neighbours this far apart, in metres.</summary>
    private const float MaterialBlendStepMetres = 0.9f;

    /// <summary>Chunks whose static colour inputs stay cached (~70 KB each); the oldest cache is dropped beyond this.</summary>
    private const int MaxCachedColourChunks = 24;

    private readonly Queue<TerrainChunk> _cachedColourChunks = new(MaxCachedColourChunks + 1);

    /// <summary>Samples the relief and the ground colour of every chunk and uploads them.</summary>
    public void Build()
    {
        int chunksX = (int)MathF.Ceiling(_layout.Width / ChunkSizeMeters);
        int chunksZ = (int)MathF.Ceiling(_layout.Depth / ChunkSizeMeters);
        var list = new TerrainChunk[chunksX * chunksZ];
        int vertsPerSide = ChunkQuads + 1;
        float step = ChunkSizeMeters / ChunkQuads;
        int idx = 0;

        var indices = new short[ChunkQuads * ChunkQuads * 6];
        int k = 0;
        for (int iz = 0; iz < ChunkQuads; iz++)
        for (int ix = 0; ix < ChunkQuads; ix++)
        {
            short tl = (short)(iz * vertsPerSide + ix);
            short tr = (short)(tl + 1);
            short bl = (short)(tl + vertsPerSide);
            short br = (short)(bl + 1);
            indices[k++] = tl; indices[k++] = tr; indices[k++] = bl;
            indices[k++] = tr; indices[k++] = br; indices[k++] = bl;
        }

        for (int cz = 0; cz < chunksZ; cz++)
        for (int cx = 0; cx < chunksX; cx++)
        {
            float x0 = cx * ChunkSizeMeters;
            float z0 = cz * ChunkSizeMeters;
            var cverts = new TerrainVertex[vertsPerSide * vertsPerSide];
            float minY = float.MaxValue, maxY = float.MinValue;

            for (int iz = 0; iz < vertsPerSide; iz++)
            for (int ix = 0; ix < vertsPerSide; ix++)
            {
                float wx = MathF.Min(x0 + ix * step, _layout.Width);
                float wz = MathF.Min(z0 + iz * step, _layout.Depth);
                float wy = _terrain.GetGroundHeight(wx, wz);
                minY = MathF.Min(minY, wy);
                maxY = MathF.Max(maxY, wy);

                var n = _terrain.GetGroundNormal(wx, wz);
                var colour = StaticColourInputs(wx, wz, n);
                cverts[iz * vertsPerSide + ix] = new TerrainVertex(
                    new Vector3(wx, wy, wz), n,
                    ComposeColour(colour, wy, _terrain.GetTrailWear(wx, wz), _terrain.GetMudLevel(wx, wz), _terrain.SeasonWaterOffset),
                    new Vector2(colour.QuarryStoneShare, colour.CraterAshShare));
            }

            var vb = new VertexBuffer(_device, TerrainVertex.Declaration, cverts.Length, BufferUsage.WriteOnly);
            vb.SetData(cverts);
            var ib = new IndexBuffer(_device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
            ib.SetData(indices);

            list[idx++] = new TerrainChunk
            {
                Vb = vb,
                Ib = ib,
                Bounds = new BoundingBox(new Vector3(x0, minY - 1f, z0), new Vector3(x0 + ChunkSizeMeters, maxY + 1f, z0 + ChunkSizeMeters)),
                PrimitiveCount = ChunkQuads * ChunkQuads * 2,
                Verts = cverts,
                CentreXZ = new Vector2(x0 + ChunkSizeMeters * 0.5f, z0 + ChunkSizeMeters * 0.5f),
            };
        }
        Chunks = list;
    }

    /// <summary>The colour inputs of one ground point that never change during play.</summary>
    private readonly record struct StaticColour(
        Vector3 Base, Vector3 Trail, bool PaintedTrail, Vector3 Cliff, float CliffWeight,
        Vector3 WetBed, float WaterY, float WaterCoverage, float IgapoMudShare, float QuarryStoneShare, float CraterAshShare);

    /// <summary>
    /// The static part of the ground colour (§8.20.5, D45): the painted materials blended over the 3 x 3 neighbouring
    /// cells so borders read soft, multi-frequency macro variation, cliff rock on steep slopes and the wet-bed colour.
    /// </summary>
    private StaticColour StaticColourInputs(float x, float z, Vector3 n)
    {
        float patchLarge = ProceduralTextures.Fbm(Wrap01(x / PatchLargeMetres), Wrap01(z / PatchLargeMetres), 4, 4, 3, 55);
        float patchMed = ProceduralTextures.Fbm(Wrap01(x / PatchMediumMetres), Wrap01(z / PatchMediumMetres), 3, 3, 3, 89);
        float patchSmall = ProceduralTextures.Fbm(Wrap01(x / PatchSmallMetres), Wrap01(z / PatchSmallMetres), 3, 3, 3, 143);
        float patch = patchLarge * PatchLargeWeight + patchMed * PatchMediumWeight + patchSmall * PatchSmallWeight;

        var c = Vector3.Zero;
        float weights = 0f;
        float igapoMudWeight = 0f;
        float quarryStoneWeight = 0f;
        float craterAshWeight = 0f;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            float w = (dx == 0 ? 2f : 1f) * (dz == 0 ? 2f : 1f);
            var material = _terrain.GetGroundMaterial(x + dx * MaterialBlendStepMetres, z + dz * MaterialBlendStepMetres);
            c += MaterialColor(material, patch) * w;
            if (material == GroundMaterial.IgapoMud)
                igapoMudWeight += w;
            if (material == GroundMaterial.QuarryStone)
                quarryStoneWeight += w;
            if (material == GroundMaterial.CraterAsh)
                craterAshWeight += w;
            weights += w;
        }
        c /= weights;
        igapoMudWeight /= weights;
        quarryStoneWeight /= weights;
        craterAshWeight /= weights;

        float rockNoise = ProceduralTextures.Fbm(Wrap01(x / CliffNoiseMetres), Wrap01(z / CliffNoiseMetres), 4, 4, 3, 107);
        var cliff = _hasTerrainTexture
            ? Vector3.Lerp(new Vector3(0.68f, 0.70f, 0.70f), new Vector3(0.88f, 0.90f, 0.88f), rockNoise) * TexturedGroundExposure
            : Vector3.Lerp(new Vector3(0.24f, 0.26f, 0.26f), new Vector3(0.38f, 0.40f, 0.38f), rockNoise);
        float cliffWeight = ProceduralTextures.SmoothStep(CliffStartSteepness, CliffFullSteepness, 1f - n.Y);

        var wetBed = _hasTerrainTexture
            ? Vector3.Lerp(new Vector3(0.58f, 0.60f, 0.52f), new Vector3(0.72f, 0.74f, 0.64f), patch) * TexturedGroundExposure
            : Vector3.Lerp(new Vector3(0.26f, 0.28f, 0.22f), new Vector3(0.34f, 0.35f, 0.26f), patch);
        bool hasWater = _water.TrySampleSmoothed(x, z, out float waterY, out float coverage);

        return new StaticColour(c, MaterialColor(GroundMaterial.TrailDirt, patch),
            _terrain.GetGroundMaterial(x, z) == GroundMaterial.TrailDirt,
            cliff, cliffWeight, wetBed, hasWater ? waterY : float.NaN, hasWater ? coverage : 0f,
            igapoMudWeight, quarryStoneWeight, craterAshWeight);
    }

    /// <summary>
    /// Blends the static inputs with the live ground layer (wear to bare trail, damp darkening) and the season's water
    /// level (submerged bed, wet bank). Every input stays within 0..1, so the byte vertex colour never clips (R7-06).
    /// </summary>
    private Color ComposeColour(in StaticColour s, float groundY, float wear, float damp, float seasonWaterOffset, float? igapoMudShare = null)
    {
        var c = s.Base;
        float painted = s.PaintedTrail ? 1f : 0f;
        if (wear > painted)
            c = Vector3.Lerp(c, s.Trail, MathF.Min((wear - painted) * WearToTrailGain, MaxWearBlend));
        if (damp > MinDampLevel)
            c = Vector3.Lerp(c, _hasTerrainTexture ? c * DampSoilFactor : DampSoilFallback, MathF.Min(damp * DampGain, MaxDampBlend));

        c = Vector3.Lerp(c, s.Cliff, s.CliffWeight);

        // Capillary wet-bank & submerged riverbed transition: blends submerged ground into wet silt/riverbed and
        // smoothly darkens the damp bank above the waterline without any abrupt edge at the water grid rim.
        if (!float.IsNaN(s.WaterY))
        {
            float aboveWater = groundY - (s.WaterY + seasonWaterOffset);
            if (aboveWater <= 0f)
            {
                float submerge = ProceduralTextures.SmoothStep(0.0f, SubmergedFullDepthMetres, -aboveWater) * s.WaterCoverage;
                c = Vector3.Lerp(c * SubmergedTint, s.WetBed, submerge * SubmergedBedBlend);
            }
            else if (aboveWater < WetBankHeightMetres)
            {
                float wetBank = MathF.Exp(-aboveWater * WetBankFalloffPerMetre) * s.WaterCoverage;
                var dampSoil = Vector3.Lerp(c * DampBankTint, s.WetBed, WetBankBedShare);
                c = Vector3.Lerp(c, dampSoil, wetBank * WetBankBlend);
            }
        }

        float mudShare = igapoMudShare ?? s.IgapoMudShare;
        mudShare *= 1f - s.CliffWeight;
        return new Color(new Vector4(Vector3.Clamp(c, Vector3.Zero, Vector3.One), mudShare));
    }

    /// <summary>
    /// Albedo of each painted ground material between its dark and light macro-variation ends (D45 palette).
    /// With the photographic texture the table is the D45 colour as it was actually shown (each value clipped at 1.0,
    /// R7-06) times <see cref="TexturedGroundExposure"/>. The untextured fallback was tuned under correct lighting
    /// (BasicEffect) and is unchanged.
    /// </summary>
    internal Vector3 MaterialColor(GroundMaterial material, float patch) => MaterialAlbedo(material, patch, _hasTerrainTexture);

    internal static Vector3 MaterialAlbedo(GroundMaterial material, float patch, bool textured)
    {
        if (!textured)
        {
            return material switch
            {
                GroundMaterial.Grass => Vector3.Lerp(new Vector3(0.20f, 0.28f, 0.16f), new Vector3(0.26f, 0.34f, 0.20f), patch),
                GroundMaterial.TrailDirt => Vector3.Lerp(new Vector3(0.40f, 0.29f, 0.18f), new Vector3(0.46f, 0.34f, 0.22f), patch),
                GroundMaterial.IgapoMud => Vector3.Lerp(new Vector3(0.22f, 0.20f, 0.14f), new Vector3(0.30f, 0.27f, 0.17f), patch),
                GroundMaterial.Riverbed => Vector3.Lerp(new Vector3(0.28f, 0.30f, 0.24f), new Vector3(0.38f, 0.38f, 0.30f), patch),
                GroundMaterial.QuarryStone => Vector3.Lerp(new Vector3(0.34f, 0.35f, 0.33f), new Vector3(0.44f, 0.45f, 0.42f), patch),
                GroundMaterial.CraterAsh => Vector3.Lerp(new Vector3(0.24f, 0.22f, 0.26f), new Vector3(0.32f, 0.29f, 0.34f), patch),
                _ => Vector3.Lerp(new Vector3(0.15f, 0.22f, 0.14f), new Vector3(0.22f, 0.30f, 0.18f), patch),
            };
        }

        // D45 photographic ground (brown_mud_leaves_01) with macro-organic soil variation: dark damp humus under the
        // canopy to warm golden-amber leaf litter in clearings. Values are the D45 table as it was shown (clipped at 1.0).
        var d45 = material switch
        {
            GroundMaterial.Grass => Vector3.Lerp(new Vector3(0.76f, 0.74f, 0.66f), new Vector3(1.00f, 1.00f, 0.94f), patch),
            GroundMaterial.TrailDirt => Vector3.Lerp(new Vector3(1.00f, 0.90f, 0.65f), new Vector3(1.00f, 1.00f, 0.76f), patch),
            GroundMaterial.IgapoMud => Vector3.Lerp(new Vector3(0.52f, 0.48f, 0.40f), new Vector3(0.66f, 0.60f, 0.48f), patch),
            GroundMaterial.Riverbed => Vector3.Lerp(new Vector3(0.68f, 0.70f, 0.62f), new Vector3(0.82f, 0.82f, 0.72f), patch),
            GroundMaterial.QuarryStone => Vector3.Lerp(new Vector3(0.82f, 0.88f, 0.90f), new Vector3(1.00f, 1.00f, 1.00f), patch),
            GroundMaterial.CraterAsh => Vector3.Lerp(new Vector3(0.58f, 0.52f, 0.60f), new Vector3(0.72f, 0.68f, 0.76f), patch),
            _ => Vector3.Lerp(new Vector3(0.76f, 0.72f, 0.65f), new Vector3(1.00f, 1.00f, 0.94f), patch),
        };
        return d45 * TexturedGroundExposure;
    }

    /// <summary>
    /// Refreshes the ground colour of chunks near a point so wetness, tracked-in mud and worn trails show on the
    /// terrain itself. One chunk per call, round robin among those in range. The static colour inputs are cached per
    /// chunk on its first refresh, and a chunk is re-uploaded only when its live wear, damp or the water level changed
    /// since the last upload (R7-13).
    /// </summary>
    public void RefreshGroundColoursNear(Vector3 centre, float radiusMetres)
    {
        var centreXZ = new Vector2(centre.X, centre.Z);
        float radiusSq = radiusMetres * radiusMetres;
        for (int probe = 0; probe < Chunks.Length; probe++)
        {
            int index = (_groundRefreshCursor + probe) % Chunks.Length;
            var chunk = Chunks[index];
            if (Vector2.DistanceSquared(chunk.CentreXZ, centreXZ) > radiusSq)
                continue;
            RefreshChunk(chunk);
            _groundRefreshCursor = index + 1;
            return;
        }
        _groundRefreshCursor = 0;
    }

    private void RefreshChunk(TerrainChunk chunk)
    {
        var verts = chunk.Verts;
        var cache = chunk.ColourCache;
        if (cache is null)
        {
            cache = new TerrainColourCache(verts.Length);
            for (int v = 0; v < verts.Length; v++)
            {
                var pos = verts[v].Position;
                var s = StaticColourInputs(pos.X, pos.Z, verts[v].Normal);
                cache.Base[v] = s.Base;
                cache.Trail[v] = s.Trail;
                cache.PaintedTrail[v] = s.PaintedTrail;
                cache.Cliff[v] = s.Cliff;
                cache.CliffWeight[v] = s.CliffWeight;
                cache.WetBed[v] = s.WetBed;
                cache.WaterY[v] = s.WaterY;
                cache.WaterCoverage[v] = s.WaterCoverage;
                cache.AppliedWear[v] = byte.MaxValue; // force the first comparison to differ
            }
            chunk.ColourCache = cache;
            _cachedColourChunks.Enqueue(chunk);
            if (_cachedColourChunks.Count > MaxCachedColourChunks)
                _cachedColourChunks.Dequeue().ColourCache = null; // the player has moved on; rebuilt if they return
        }

        float season = _terrain.SeasonWaterOffset;
        bool seasonChanged = !(MathF.Abs(season - cache.AppliedSeasonOffset) < 0.005f);
        bool changed = false;
        for (int v = 0; v < verts.Length; v++)
        {
            var pos = verts[v].Position;
            float wear = _terrain.GetTrailWear(pos.X, pos.Z);
            float damp = _terrain.GetMudLevel(pos.X, pos.Z);
            byte wearByte = (byte)(Math.Clamp(wear, 0f, 1f) * 254f);
            byte dampByte = (byte)(Math.Clamp(damp, 0f, 1f) * 254f);
            bool waterAffected = seasonChanged && !float.IsNaN(cache.WaterY[v]);
            if (wearByte == cache.AppliedWear[v] && dampByte == cache.AppliedDamp[v] && !waterAffected)
                continue;

            cache.AppliedWear[v] = wearByte;
            cache.AppliedDamp[v] = dampByte;
            var s = new StaticColour(cache.Base[v], cache.Trail[v], cache.PaintedTrail[v], cache.Cliff[v], cache.CliffWeight[v],
                cache.WetBed[v], cache.WaterY[v], cache.WaterCoverage[v], verts[v].Color.A / 255f,
                verts[v].TextureCoordinate.X, verts[v].TextureCoordinate.Y);
            verts[v] = new TerrainVertex(pos, verts[v].Normal, ComposeColour(s, pos.Y, wear, damp, season), verts[v].TextureCoordinate);
            changed = true;
        }
        cache.AppliedSeasonOffset = season;
        if (changed)
            chunk.Vb.SetData(verts);
    }

    private static float Wrap01(float x) => ((x % 1f) + 1f) % 1f;

    public void Dispose()
    {
        foreach (var chunk in Chunks)
        {
            chunk.Vb.Dispose();
            chunk.Ib.Dispose();
        }
    }
}
