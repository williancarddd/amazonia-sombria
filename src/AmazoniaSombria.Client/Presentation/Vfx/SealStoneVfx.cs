using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// The Pedras-Selo in the world (V99, V100). Dormant, a stone stands turned away from its alignment with a few pale
/// motes rising beside it; when it is aligned it trembles and turns into place, then glows with many motes. The turn
/// plays only for an alignment that happens now: a stone already aligned (a loaded save) is shown in place at once.
/// </summary>
public sealed class SealStoneVfx
{
    public const string AssetId = "prop_seal_stones";
    public const float TurnSeconds = 1.6f;

    private const float TrembleMeters = 0.045f;
    private const int DormantMotes = 4;
    private const int AlignedMotes = 14;
    private const float ColumnMeters = 2.9f;

    /// <summary>How far each stone stands turned while dormant (radians), by its order on the map.</summary>
    private static readonly float[] DormantTurns = [1.9f, -2.25f, 2.6f];

    private static readonly Color Pale = new(102, 238, 255);
    private static readonly Color Core = new(214, 250, 255);

    private sealed class Stone(PropPlacement prop, int handle, Vector3 feet, float dormantTurn)
    {
        public readonly PropPlacement Prop = prop;
        public readonly int Handle = handle;
        public readonly Vector3 Feet = feet;
        public readonly float DormantTurn = dormantTurn;
        public float Progress;
        public bool Seen;
    }

    private readonly List<Stone> _stones = [];
    private float _time;

    public void Clear() => _stones.Clear();

    /// <param name="handle">The structure instance to turn (see <c>WorldBuilder.SetStructurePose</c>).</param>
    public void Add(PropPlacement prop, int handle, Vector3 feet) =>
        _stones.Add(new Stone(prop, handle, feet, DormantTurns[_stones.Count % DormantTurns.Length]));

    /// <param name="pose">Receives the handle, position, yaw and scale each stone must be drawn with.</param>
    public void Update(float dt, Func<PropPlacement, bool> isAligned, Action<int, Vector3, float, float> pose)
    {
        _time += dt;
        for (int i = 0; i < _stones.Count; i++)
        {
            var stone = _stones[i];
            bool aligned = isAligned(stone.Prop);
            if (!aligned)
                stone.Progress = 0f;
            else if (!stone.Seen)
                stone.Progress = 1f;
            else
                stone.Progress = MathF.Min(1f, stone.Progress + dt / TurnSeconds);
            stone.Seen = true;

            float eased = MathHelper.SmoothStep(0f, 1f, stone.Progress);
            float shake = TrembleMeters * MathF.Sin(stone.Progress * MathF.PI);
            var position = stone.Feet + new Vector3(shake * MathF.Sin(_time * 53f), 0f, shake * MathF.Cos(_time * 41f));
            pose(stone.Handle, position, stone.Prop.YawRadians + stone.DormantTurn * (1f - eased), stone.Prop.Scale);
        }
    }

    /// <summary>Additive quads: the rising motes, and the pale glow of an aligned stone.</summary>
    public void Queue(IBillboardSink batch, Texture2D glow, TopDownCamera cam)
    {
        for (int i = 0; i < _stones.Count; i++)
        {
            var stone = _stones[i];
            float awake = stone.Progress;
            float phase = i * 2.1f;

            if (awake > 0f)
            {
                float pulse = 0.85f + 0.20f * MathF.Sin(_time * 4.2f + phase);
                // The glow's centre is inside the stone, so it is drawn through it.
                batch.AddBillboard(glow, null, stone.Feet + Vector3.Up * 1.2f, 1.8f * pulse, 1.8f * pulse,
                    VfxColor.Light(Pale, 0.55f * awake), cam, additive: true, throughGeometry: true);
                batch.AddGroundDecal(glow, stone.Feet + Vector3.Up * 0.06f, 1.5f * pulse, 1.5f * pulse,
                    VfxColor.Light(Pale, 0.8f * awake), cam, additive: true);
            }

            int motes = awake > 0f ? AlignedMotes : DormantMotes;
            float speed = awake > 0f ? 0.40f : 0.18f;
            for (int k = 0; k < motes; k++)
            {
                float u = _time * speed + k / (float)motes + phase * 0.13f;
                u -= MathF.Floor(u);
                float angle = k * 2.4f + phase + _time * (0.5f + 0.7f * awake);
                float radius = 0.75f * (1f - u * 0.45f);
                var at = stone.Feet + new Vector3(MathF.Cos(angle) * radius, 0.1f + u * ColumnMeters, MathF.Sin(angle) * radius);
                float fade = MathF.Sin(u * MathF.PI) * (awake > 0f ? 1f : 0.7f);
                float size = awake > 0f ? 0.18f : 0.13f;
                batch.AddBillboard(glow, null, at, size, size, VfxColor.Light(Core, fade), cam, additive: true);
            }
        }
    }
}
