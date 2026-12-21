using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// A pulsing red light pool under a Fear Trace still to be investigated (V96), so a low body or a clue among fungi is
/// found in the world and not only on the minimap. Kept close to the ground, quieter than the golden beacon of quest
/// pickups. Drawn as additive quads in the Additive pass.
/// </summary>
public sealed class FearTraceGlowVfx
{
    private const float PoolRadiusMeters = 1.7f; // the rooted body is about 2.2 m long
    private static readonly Color TraceRed = new(196, 48, 64);

    private float _time;

    public void Update(float dt) => _time += dt;

    public void Queue(IBillboardSink batch, Texture2D glow, TopDownCamera cam, Vector3 feet)
    {
        float pulse = 0.80f + 0.20f * MathF.Sin(_time * 2.4f);
        batch.AddGroundDecal(glow, feet + Vector3.Up * 0.06f, PoolRadiusMeters * pulse, PoolRadiusMeters * pulse,
            VfxColor.Light(TraceRed, 0.9f * pulse), cam, additive: true);
        batch.AddBillboard(glow, null, feet + Vector3.Up * 0.55f, 1.3f * pulse, 1.3f * pulse,
            VfxColor.Light(TraceRed, 0.55f * pulse), cam, additive: true);
    }
}
