using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Fauna;

/// <summary>
/// Draws the ambient fauna of <see cref="AmbientFaunaSimulation"/> (V110): one spritesheet per species, one animator per
/// animal. A species whose sheet did not load is simply not drawn. Flyers cast a soft shadow on the ground below them.
/// </summary>
public sealed class AmbientFaunaView
{
    private sealed class AnimalState
    {
        public SpriteAnimator? Animator;
        public int ClipSequence = -1;
        public readonly DirectionResolver Direction = new();
        public bool FlipX;
        public int Stamp;
    }

    private readonly Dictionary<FaunaSpecies, SpriteSheet> _sheets;
    private readonly Dictionary<int, AnimalState> _states = new();
    private readonly List<int> _gone = new();
    private int _updateStamp;

    public AmbientFaunaView(Dictionary<FaunaSpecies, SpriteSheet> sheets)
    {
        _sheets = sheets ?? throw new ArgumentNullException(nameof(sheets));
    }

    /// <summary>The species that have a sheet (the simulation raises the others too, they just are not drawn).</summary>
    public bool Has(FaunaSpecies species) => _sheets.ContainsKey(species);

    public void Update(float dt, IReadOnlyList<FaunaAnimal> animals)
    {
        _updateStamp++;
        foreach (var animal in animals)
        {
            if (!_sheets.TryGetValue(animal.Species, out var sheet))
                continue;
            if (!_states.TryGetValue(animal.Id, out var state))
                _states[animal.Id] = state = new AnimalState { Animator = new SpriteAnimator(sheet) };
            state.Stamp = _updateStamp;

            var (row, flip) = state.Direction.Resolve(animal.Yaw, sheet.Directions);
            state.FlipX = flip;
            string clip = state.Direction.ClipName(animal.Clip, row, sheet.Directions);
            bool changedClip = state.ClipSequence != animal.ClipSequence;
            if (state.Animator!.Play(clip, restart: changedClip, preserveTime: !changedClip))
                state.ClipSequence = animal.ClipSequence;
            state.Animator.Update(dt);
        }

        // Forget the animals that left the simulation.
        _gone.Clear();
        foreach (var (id, state) in _states)
            if (state.Stamp != _updateStamp)
                _gone.Add(id);
        foreach (int id in _gone)
            _states.Remove(id);
    }

    /// <summary>The soft shadow of each flyer on the ground below it; queued with the other ground decals.</summary>
    public void QueueShadows(
        BillboardBatch billboards,
        TopDownCamera camera,
        IReadOnlyList<FaunaAnimal> animals,
        Func<float, float, float> groundHeight,
        Texture2D shadow)
    {
        foreach (var animal in animals)
        {
            if (animal.Altitude <= 0.5f || !_sheets.TryGetValue(animal.Species, out var sheet)
                || !_states.TryGetValue(animal.Id, out var state) || state.Animator?.CurrentClipName is null)
                continue;

            float ground = groundHeight(animal.Position.X, animal.Position.Y);
            float spread = MathHelper.Clamp(1f - animal.Altitude / 40f, 0.4f, 1f);
            billboards.AddGroundDecal(shadow, new Vector3(animal.Position.X, ground + 0.04f, animal.Position.Y),
                sheet.CellWorldWidth * 0.3f * spread, sheet.CellWorldWidth * 0.2f * spread, Color.Black * 0.3f, camera);
        }
    }

    public void Queue(
        BillboardBatch billboards,
        TopDownCamera camera,
        IReadOnlyList<FaunaAnimal> animals,
        Func<float, float, float> groundHeight,
        Color lightTint)
    {
        foreach (var animal in animals)
        {
            if (!_sheets.TryGetValue(animal.Species, out var sheet) || !_states.TryGetValue(animal.Id, out var state)
                || state.Animator?.CurrentClipName is null)
                continue;

            float ground = groundHeight(animal.Position.X, animal.Position.Y);
            var feet = new Vector3(animal.Position.X, ground + animal.Altitude, animal.Position.Y);
            billboards.AddTiltedActorSprite(
                sheet.Texture,
                state.Animator.GetCurrentSourceRectangle(),
                feet,
                sheet.CellWorldWidth,
                sheet.CellWorldHeight,
                lightTint,
                camera,
                flipX: state.FlipX);
        }
    }
}
