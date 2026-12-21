using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Billboards;

/// <summary>
/// What a presentation system needs to queue camera-facing quads, ground decals and ribbons: the queueing half of
/// <see cref="BillboardBatch"/> without its GPU flush. Effects queue into a sink so their routing (alpha or
/// additive list) can be checked headless, while the scene still owns which pass flushes which list (§6.3, I-8).
/// </summary>
public interface IBillboardSink
{
    void AddBillboard(
        Texture2D tex,
        Rectangle? src,
        Vector3 center,
        float width,
        float height,
        Color color,
        TopDownCamera cam,
        float rotation = 0f,
        bool flipX = false,
        bool additive = false,
        bool throughGeometry = false);

    void AddGroundDecal(
        Texture2D tex,
        Vector3 center,
        float radiusX,
        float radiusZ,
        Color color,
        TopDownCamera cam,
        float rotation = 0f,
        bool additive = false,
        Rectangle? src = null);

    void AddTerrainGroundDecal(
        Texture2D tex,
        Vector3 center,
        float radiusX,
        float radiusZ,
        Color color,
        TopDownCamera cam,
        Func<float, float, float> sampleHeight,
        float liftY = 0.12f,
        float rotation = 0f,
        int gridCols = 10,
        int gridRows = 10,
        bool additive = false,
        Rectangle? src = null);

    void AddOrientedQuad(
        Texture2D tex,
        Vector3 center,
        Vector3 halfRight,
        Vector3 halfUp,
        Color color,
        TopDownCamera cam,
        bool additive = false,
        bool flipX = false,
        bool flipY = false,
        Rectangle? src = null,
        bool throughGeometry = false);

    void AddQuad3D(
        Texture2D tex,
        Vector3 p0,
        Vector3 p1,
        Vector3 p2,
        Vector3 p3,
        Vector2 uv0,
        Vector2 uv1,
        Vector2 uv2,
        Vector2 uv3,
        Color color,
        TopDownCamera cam,
        bool additive = false);
}
