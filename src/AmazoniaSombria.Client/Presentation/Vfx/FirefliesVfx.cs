using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Procedural;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Draws the firefly colonies of <see cref="FireflySwarm"/> (D46 (c)): a tiny bright yellow-white core of 8 cm and a
/// diffuse lime-green bioluminescent halo of 26 cm, in the Additive pass. Nothing is queued in daylight or for colonies
/// faded out by distance.
/// </summary>
public sealed class FirefliesVfx : IDisposable
{
    /// <summary>D46 (c): diameters of the core and the halo, in metres.</summary>
    public const float CoreDiameterMeters = 0.08f;
    public const float HaloDiameterMeters = 0.26f;

    private const float MinVisibleIntensity = 0.02f;

    private static readonly Color HaloColor = new(165, 255, 75);
    private static readonly Color CoreColor = new(245, 255, 205);

    private readonly Texture2D _discTex;

    public FirefliesVfx(GraphicsDevice device, FireflySwarm swarm)
    {
        ArgumentNullException.ThrowIfNull(device);
        Swarm = swarm ?? throw new ArgumentNullException(nameof(swarm));
        _discTex = ProceduralTextures.SoftDisc(device, 128, 0.35f);
    }

    public FireflySwarm Swarm { get; }

    public void Queue(IBillboardSink batch, TopDownCamera cam) => Queue(batch, cam, _discTex, Swarm);

    /// <summary>Queues every visible firefly as a halo and a core (additive).</summary>
    internal static void Queue(IBillboardSink batch, TopDownCamera cam, Texture2D disc, FireflySwarm swarm)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(cam);
        if (swarm.NightVisibility <= 0f)
            return;

        var habitats = swarm.Habitats;
        for (int h = 0; h < habitats.Count; h++)
        {
            if (swarm.ColonyFade(h) <= 0f)
                continue;

            var colony = habitats[h];
            int end = colony.StartIndex + colony.Count;
            for (int i = colony.StartIndex; i < end; i++)
            {
                float intensity = swarm.IntensityOf(h, i);
                if (intensity < MinVisibleIntensity)
                    continue;

                Vector3 pos = swarm.PositionOf(i);
                float breathe = 0.90f + 0.10f * intensity;
                float halo = HaloDiameterMeters * breathe;
                float core = CoreDiameterMeters * breathe;
                batch.AddBillboard(disc, null, pos, halo, halo, HaloColor * (intensity * 0.70f), cam, additive: true);
                batch.AddBillboard(disc, null, pos, core, core, CoreColor * (intensity * 0.95f), cam, additive: true);
            }
        }
    }

    public void Dispose() => _discTex.Dispose();
}
