using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>How a static 3D scenery model answers the wind (D42).</summary>
public enum SceneryMotion
{
    /// <summary>Never moves: structures, Root Seals, rocks, lilies, fungi, ferns and flowers.</summary>
    Rigid,

    /// <summary>A tree: trunk planted, crown bends through the wind shader and sheds leaves.</summary>
    Canopy,

    /// <summary>A bush: the whole plant rocks with the wind.</summary>
    Bush,
}

/// <summary>The role of a model inside the reusable nature pack (<c>nat_reusable_base_pack</c>), whose catalog entry is a folder.</summary>
public enum NaturePackPart
{
    None,
    Tree,
    Rock,
    Bush,
    Fern,
    Flower,
}

/// <summary>What the catalog says about a model, plus its object-space bounds.</summary>
/// <param name="Category">The catalog <c>category</c> (e.g. <c>model_3d_structure</c>, <c>model_3d_nature</c>).</param>
/// <param name="AssetId">The catalog asset id (never a file path).</param>
/// <param name="PackPart">For the reusable nature pack: which of its models this is.</param>
/// <param name="Bounds">Object-space bounding box of the whole model.</param>
/// <param name="GroundFootprint">Object-space box of the geometry touching the ground.</param>
/// <param name="HasFoliage">True when the model has alpha-cutout foliage parts (leaves to shed).</param>
public readonly record struct SceneryModelInfo(
    string Category,
    string AssetId,
    NaturePackPart PackPart,
    BoundingBox Bounds,
    BoundingBox GroundFootprint,
    bool HasFoliage);

/// <summary>The decision for one model: how it moves, whether it sheds leaves and whether it casts a blob shadow.</summary>
public readonly record struct SceneryClass(SceneryMotion Motion, bool ShedsLeaves, bool CastsGroundShadow);

/// <summary>
/// The one place that decides how a scenery model behaves (R7-02, R7-04, V7 N1): rigid structure, swaying canopy or
/// rocking bush. The decision uses the catalog category and asset id, never a file path, so where the game is installed
/// can never turn a hut into a tree. <c>model_3d_structure</c> is always rigid; tree and palm species, the pack trees and
/// the landmark tree are canopies; bush, shrub and vine species are bushes (a dense thorn bush fills its footprint like a
/// rock, so its shape alone would make it a rigid, indestructible rock: W8 review N1); everything else falls back to its
/// shape.
/// </summary>
public static class SceneryClassifier
{
    public const string StructureCategory = "model_3d_structure";
    public const string NatureCategory = "model_3d_nature";

    /// <summary>Nature models taller than this (model metres) that do not fill their footprint are canopies.</summary>
    public const float CanopyMinHeightMetres = 2.0f;

    /// <summary>Nature models taller than this that are not canopies rock as bushes; lower ones stay still.</summary>
    public const float BushMinHeightMetres = 0.35f;

    /// <summary>A model whose ground footprint covers at least this share of its plan is blocky (rock, ruin, lily): rigid.</summary>
    public const float RigidFootprintFill = 0.6f;

    /// <summary>Rigid models taller than this (model metres) cast a ground blob shadow.</summary>
    public const float ShadowMinHeightMetres = 2.0f;

    private static readonly string[] CanopyTokens = ["tree", "palm"];
    private static readonly string[] BushTokens = ["bush", "shrub", "vine"];
    private static readonly string[] RigidTokens = ["rock", "rocks", "stone", "stones", "wood", "log", "stump", "anthill", "termite", "mound", "roots"];

    public static SceneryClass Classify(in SceneryModelInfo model)
    {
        var motion = MotionOf(model);
        float height = model.Bounds.Max.Y - model.Bounds.Min.Y;
        // Trees, pack rocks and tall rigid catalog models (structures, quarry rocks) cast a blob; undergrowth never does.
        bool castsShadow = motion == SceneryMotion.Canopy
                           || model.PackPart == NaturePackPart.Rock
                           || (motion == SceneryMotion.Rigid && model.PackPart == NaturePackPart.None && height > ShadowMinHeightMetres);
        return new SceneryClass(motion, ShedsLeaves: motion == SceneryMotion.Canopy && model.HasFoliage, castsShadow);
    }

    private static SceneryMotion MotionOf(in SceneryModelInfo model)
    {
        if (string.Equals(model.Category, StructureCategory, StringComparison.Ordinal))
            return SceneryMotion.Rigid;
        if (!string.Equals(model.Category, NatureCategory, StringComparison.Ordinal))
            return SceneryMotion.Rigid; // unknown kinds never sway

        switch (model.PackPart)
        {
            case NaturePackPart.Tree: return SceneryMotion.Canopy;
            case NaturePackPart.Bush: return SceneryMotion.Bush;
            case NaturePackPart.Rock or NaturePackPart.Fern or NaturePackPart.Flower: return SceneryMotion.Rigid;
        }

        if (HasToken(model.AssetId, CanopyTokens))
            return SceneryMotion.Canopy;
        if (HasToken(model.AssetId, BushTokens))
            return SceneryMotion.Bush;
        if (HasToken(model.AssetId, RigidTokens))
            return SceneryMotion.Rigid;

        var b = model.Bounds;
        var f = model.GroundFootprint;
        float boundsArea = MathF.Max((b.Max.X - b.Min.X) * (b.Max.Z - b.Min.Z), 1e-3f);
        float footArea = MathF.Max(f.Max.X - f.Min.X, 0f) * MathF.Max(f.Max.Z - f.Min.Z, 0f);
        if (footArea / boundsArea >= RigidFootprintFill)
            return SceneryMotion.Rigid;

        float height = b.Max.Y - b.Min.Y;
        if (height > CanopyMinHeightMetres)
            return SceneryMotion.Canopy;
        return height > BushMinHeightMetres ? SceneryMotion.Bush : SceneryMotion.Rigid;
    }

    /// <summary>True when one of the '_'-separated words of the asset id is one of <paramref name="tokens"/>.</summary>
    private static bool HasToken(string assetId, string[] tokens)
    {
        foreach (var word in assetId.Split('_', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var token in tokens)
            {
                if (string.Equals(word, token, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }
}
