using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Golden glow over the quest pickups lying on the map (e.g. the M2 hunters' belongings), so the player spots them in
/// the world itself: a pulsing light pool on the ground, a halo around the item, a vertical light column and a few motes
/// drifting up it. The faint outer column and the motes skip the depth test, so a basket under a palm or behind a trunk
/// still shows its beacon. Drawn as additive quads in the Additive pass, only while <see cref="CollectibleSet"/> says the
/// pickup is on the ground.
/// </summary>
public sealed class QuestPickupGlowVfx
{
    private const int MotesPerItem = 6;
    private const float ColumnHeightMeters = 3.6f;

    private static readonly Color CoreGold = new(255, 228, 150);
    private static readonly Color HaloGold = new(255, 184, 70);

    private readonly List<(PickupPlacement Pickup, Vector3 Feet)> _items = [];
    private float _time;

    /// <param name="isQuestPickup">Picks which pickups glow (quest items and mission-bound pickups).</param>
    public QuestPickupGlowVfx(IReadOnlyList<PickupPlacement> pickups, ITerrainQuery terrain, Func<PickupPlacement, bool> isQuestPickup)
    {
        ArgumentNullException.ThrowIfNull(pickups);
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(isQuestPickup);

        foreach (var pickup in pickups)
        {
            if (!isQuestPickup(pickup))
                continue;
            var p = pickup.Position;
            _items.Add((pickup, new Vector3(p.X, terrain.GetHeight(p.X, p.Y), p.Y)));
        }
    }

    /// <summary>Number of quest pickups that can glow (for the debug overlay and logs).</summary>
    public int Count => _items.Count;

    public void Update(float dt) => _time += dt;

    public void Queue(IBillboardSink batch, Texture2D glow, TopDownCamera cam, Func<PickupPlacement, bool> pickupVisible)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            var (pickup, feet) = _items[i];
            if (!pickupVisible(pickup))
                continue;

            float phase = i * 1.9f;
            float pulse = 0.80f + 0.20f * MathF.Sin(_time * 3.2f + phase);

            // Light pool on the ground around the item.
            batch.AddGroundDecal(glow, feet + Vector3.Up * 0.05f, 1.6f * pulse, 1.6f * pulse,
                VfxColor.Light(HaloGold, 0.85f * pulse), cam, additive: true);

            // Halo wrapping the item and a hot core on it.
            batch.AddBillboard(glow, null, feet + Vector3.Up * 0.35f, 1.5f * pulse, 1.5f * pulse,
                VfxColor.Light(HaloGold, 0.95f * pulse), cam, additive: true);
            batch.AddBillboard(glow, null, feet + Vector3.Up * 0.3f, 0.55f, 0.55f,
                VfxColor.Light(CoreGold, 1f), cam, additive: true);

            // Vertical light column standing on the item: a bright inner beam where it is in the open and a faint
            // outer beam drawn through foliage, so the spot reads from afar even when the item itself is hidden.
            var columnCenter = feet + Vector3.Up * (ColumnHeightMeters * 0.5f);
            var halfUp = Vector3.Up * (ColumnHeightMeters * 0.5f);
            batch.AddOrientedQuad(glow, columnCenter, cam.BillboardRight * 0.22f, halfUp,
                VfxColor.Light(CoreGold, 0.75f * pulse), cam, additive: true);
            batch.AddOrientedQuad(glow, columnCenter, cam.BillboardRight * 0.4f, halfUp,
                VfxColor.Light(HaloGold, 0.32f * pulse), cam, additive: true, throughGeometry: true);

            // Motes drifting up the column, fading in and out (also seen through foliage).
            for (int k = 0; k < MotesPerItem; k++)
            {
                float u = Fraction(_time * 0.45f + k / (float)MotesPerItem + phase * 0.13f);
                float angle = k * 2.4f + phase + _time * 0.8f;
                float radius = 0.3f * (1f - u * 0.5f);
                var offset = new Vector3(MathF.Cos(angle) * radius, 0.15f + u * (ColumnHeightMeters - 0.4f), MathF.Sin(angle) * radius);
                float fade = MathF.Sin(u * MathF.PI);
                batch.AddBillboard(glow, null, feet + offset, 0.17f, 0.17f, VfxColor.Light(CoreGold, fade), cam,
                    additive: true, throughGeometry: true);
            }
        }
    }

    private static float Fraction(float value) => value - MathF.Floor(value);

}
