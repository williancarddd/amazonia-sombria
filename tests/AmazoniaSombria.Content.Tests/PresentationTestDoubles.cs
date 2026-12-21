using System.Runtime.CompilerServices;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;

namespace AmazoniaSombria.Content.Tests;

/// <summary>Headless stand-ins for the presentation tests: a recording billboard sink, a camera port, a log.</summary>
internal static class PresentationTestDoubles
{
    /// <summary>
    /// A texture handle that never touches a GPU: the recording sink only counts quads, it never reads the texture.
    /// The finalizer is suppressed because the object was never initialised by a GraphicsDevice.
    /// </summary>
    public static Texture2D DummyTexture()
    {
        var tex = (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
#pragma warning disable CA1816 // The handle was never created by a device, so its finalizer must not run.
        GC.SuppressFinalize(tex);
#pragma warning restore CA1816
        return tex;
    }

    public static TopDownCamera Camera() => new(new CameraConfig(), Vector3.Zero);

    /// <summary>Sheets where every particle sprite resolves to the dummy texture.</summary>
    public static ParticleSheets AllSprites()
    {
        var sheets = new ParticleSheets();
        var tex = DummyTexture();
        foreach (var sprite in Enum.GetValues<ParticleSprite>())
            sheets.Assign(sprite, tex, null);
        sheets.AssignBubbleFrames(tex, [Rectangle.Empty, Rectangle.Empty, Rectangle.Empty, Rectangle.Empty]);
        return sheets;
    }

    private static GameDataSet? _gameData;

    /// <summary>The generated content database the game ships (Content/Data/game_data.db).</summary>
    public static GameDataSet GameData() =>
        _gameData ??= new SqliteGameDataSource(Path.Combine(FindRepoRoot(), "Content", "Data", "game_data.db")).Load();
}

/// <summary>
/// Counts what was queued into each billboard list, the way <see cref="BillboardBatch"/> routes it, and keeps the centre
/// of every billboard, decal and oriented quad (where an effect is anchored).
/// </summary>
internal sealed class RecordingBillboardSink : IBillboardSink
{
    public int Alpha { get; private set; }
    public int Additive { get; private set; }
    public int Overlay { get; private set; }
    public int Pending => Alpha + Additive + Overlay;
    public List<Vector3> Centers { get; } = [];

    public void FlushAlpha() => Alpha = 0;

    public void FlushAdditive()
    {
        Additive = 0;
        Overlay = 0;
    }

    private void Route(bool additive, bool throughGeometry, int count = 1)
    {
        if (additive && throughGeometry) Overlay += count;
        else if (additive) Additive += count;
        else Alpha += count;
    }

    public void AddBillboard(Texture2D tex, Rectangle? src, Vector3 center, float width, float height, Color color, TopDownCamera cam,
        float rotation = 0f, bool flipX = false, bool additive = false, bool throughGeometry = false)
    {
        Centers.Add(center);
        Route(additive, throughGeometry);
    }

    public void AddGroundDecal(Texture2D tex, Vector3 center, float radiusX, float radiusZ, Color color, TopDownCamera cam,
        float rotation = 0f, bool additive = false, Rectangle? src = null)
    {
        Centers.Add(center);
        Route(additive, false);
    }

    public void AddTerrainGroundDecal(Texture2D tex, Vector3 center, float radiusX, float radiusZ, Color color, TopDownCamera cam,
        Func<float, float, float> sampleHeight, float liftY = 0.12f, float rotation = 0f, int gridCols = 10, int gridRows = 10,
        bool additive = false, Rectangle? src = null) => Route(additive, false, Math.Clamp(gridCols, 1, 16) * Math.Clamp(gridRows, 1, 16));

    public void AddOrientedQuad(Texture2D tex, Vector3 center, Vector3 halfRight, Vector3 halfUp, Color color, TopDownCamera cam,
        bool additive = false, bool flipX = false, bool flipY = false, Rectangle? src = null, bool throughGeometry = false)
    {
        Centers.Add(center);
        Route(additive, throughGeometry);
    }

    public void AddQuad3D(Texture2D tex, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2,
        Vector2 uv3, Color color, TopDownCamera cam, bool additive = false) => Route(additive, false);
}

internal sealed class RecordingCamera : ICameraFeedback
{
    public float Trauma { get; private set; }
    public int Kicks { get; private set; }

    public void AddTrauma(float amount) => Trauma += amount;

    public void AddDirectionalKick(Vector3 worldDirection, float strengthMeters) => Kicks++;
}

internal sealed class RecordingLog : ILog
{
    public List<string> Warnings { get; } = [];

    public void Write(LogLevel level, string category, string message)
    {
        if (level >= LogLevel.Warn)
            Warnings.Add(message);
    }
}
