using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>
/// The part of the camera that game feel may touch: screen-shake trauma and a short directional kick. A port, so
/// <see cref="FeedbackDirector"/> drives the camera without owning it and its decisions are testable headless.
/// </summary>
public interface ICameraFeedback
{
    /// <summary>Adds screen-shake trauma in [0, 1] (the camera squares and decays it).</summary>
    void AddTrauma(float amount);

    /// <summary>Nudges the view along <paramref name="worldDirection"/> by up to <paramref name="strengthMeters"/>.</summary>
    void AddDirectionalKick(Vector3 worldDirection, float strengthMeters);
}

/// <summary>Adapts the scene's <see cref="TopDownCamera"/> to <see cref="ICameraFeedback"/>.</summary>
public sealed class TopDownCameraFeedback(TopDownCamera camera) : ICameraFeedback
{
    private readonly TopDownCamera _camera = camera ?? throw new ArgumentNullException(nameof(camera));

    public void AddTrauma(float amount) => _camera.AddTrauma(amount);

    public void AddDirectionalKick(Vector3 worldDirection, float strengthMeters) =>
        _camera.AddDirectionalKick(worldDirection, strengthMeters);
}
