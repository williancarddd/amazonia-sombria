using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Collision rules for Amazonian rocks and rigid forest floor props: computes tight rotated AABBs so actors
/// cannot walk inside props, and identifies flat/stepped rocks whose tops are walkable.
/// </summary>
public static class SceneryCollisionHelper
{
    private const float HorizontalShrink = 0.90f;
    private const float WalkableTopHeightFactor = 0.86f;
    private const float SolidTopHeightFactor = 0.96f;

    private static readonly string[] SolidRigidNatureAssets =
    [
        "nat_quarry_rocks",
        "nat_river_stones",
        "nat_fallen_wood",
        "nat_leafcutter_anthill",
        "nat_termite_mound",
        "nat_igapo_roots",
    ];

    private static readonly string[] NonClimbableRockStems =
    [
        "quarry_rock_01",
        "quarry_rock_04",
    ];

    public static bool IsSolidRigidNatureProp(string assetId)
    {
        foreach (string id in SolidRigidNatureAssets)
        {
            if (string.Equals(assetId, id, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public static bool IsClimbableRock(string assetId, string? modelPath)
    {
        if (string.Equals(assetId, "nat_river_stones", StringComparison.Ordinal))
            return true;

        if (!string.Equals(assetId, "nat_quarry_rocks", StringComparison.Ordinal))
            return false;

        if (string.IsNullOrWhiteSpace(modelPath))
            return false;

        string stem = Path.GetFileNameWithoutExtension(modelPath);
        foreach (string blocked in NonClimbableRockStems)
        {
            if (string.Equals(stem, blocked, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    public static BoundingBox ComputeRotatedBoundsBlocker(
        BoundingBox localBounds, Vector3 basePos, float scale, float yaw, float sinkY, bool walkableTop)
    {
        float minX = localBounds.Min.X * scale;
        float maxX = localBounds.Max.X * scale;
        float minZ = localBounds.Min.Z * scale;
        float maxZ = localBounds.Max.Z * scale;

        float cos = MathF.Cos(yaw);
        float sin = MathF.Sin(yaw);

        float worldMinX = float.MaxValue;
        float worldMaxX = float.MinValue;
        float worldMinZ = float.MaxValue;
        float worldMaxZ = float.MinValue;

        void Include(float lx, float lz)
        {
            float rx = lx * cos + lz * sin;
            float rz = -lx * sin + lz * cos;
            if (rx < worldMinX) worldMinX = rx;
            if (rx > worldMaxX) worldMaxX = rx;
            if (rz < worldMinZ) worldMinZ = rz;
            if (rz > worldMaxZ) worldMaxZ = rz;
        }

        Include(minX, minZ);
        Include(maxX, minZ);
        Include(minX, maxZ);
        Include(maxX, maxZ);

        float cx = (worldMinX + worldMaxX) * 0.5f;
        float cz = (worldMinZ + worldMaxZ) * 0.5f;
        float halfW = MathF.Max((worldMaxX - worldMinX) * 0.5f * HorizontalShrink, 0.15f);
        float halfD = MathF.Max((worldMaxZ - worldMinZ) * 0.5f * HorizontalShrink, 0.15f);

        float minY = basePos.Y - sinkY + localBounds.Min.Y * scale;
        float heightFactor = walkableTop ? WalkableTopHeightFactor : SolidTopHeightFactor;
        float maxY = basePos.Y - sinkY + localBounds.Max.Y * scale * heightFactor;
        if (maxY <= minY + 0.05f)
            maxY = minY + 0.05f;

        return new BoundingBox(
            new Vector3(basePos.X + cx - halfW, minY, basePos.Z + cz - halfD),
            new Vector3(basePos.X + cx + halfW, maxY, basePos.Z + cz + halfD));
    }
}
