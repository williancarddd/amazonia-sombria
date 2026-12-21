using AmazoniaSombria.Client.Animation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation;

/// <summary>
/// Presentation of an NPC from its directional spritesheet (docs/prompts/02_npcs.md):
/// plays "talk" while speaking, "walk" while moving when the sheet provides it, and "idle" otherwise.
/// The sheet is owned by the scene's asset scope.
/// </summary>
public sealed class NpcView
{
    private readonly SpriteAnimator _animator;
    private readonly DirectionResolver _direction = new();

    public NpcView(string npcId, SpriteSheet sheet)
    {
        NpcId = npcId;
        Sheet = sheet;
        _animator = new SpriteAnimator(sheet);
    }

    public string NpcId { get; }
    public SpriteSheet Sheet { get; }
    public Texture2D Texture => Sheet.Texture;
    public Rectangle SourceRectangle => _animator.GetCurrentSourceRectangle();
    public bool FlipX { get; private set; }
    public float WidthMeters => Sheet.CellWorldWidth;
    public float HeightMeters => Sheet.CellWorldHeight;
    public bool HasFrame => _animator.CurrentClipName is not null;

    public void Update(float simulatedDeltaSeconds, float facingYawRadians, bool talking, bool walking = false, bool hurt = false, bool dead = false)
    {
        var (row, flip) = _direction.Resolve(facingYawRadians, Sheet.Directions);
        FlipX = flip;

        string baseName = dead ? "death" : hurt ? "hurt" : talking ? "talk" : walking ? "walk" : "idle";
        string clip = _direction.ClipName(baseName, row, Sheet.Directions);
        if (!Sheet.HasClip(clip))
            clip = _direction.ClipName(dead ? "idle" : talking ? "talk" : "idle", row, Sheet.Directions);
        if (!Sheet.HasClip(clip))
            clip = _direction.ClipName("idle", row, Sheet.Directions);

        _animator.Play(clip);
        _animator.Update(simulatedDeltaSeconds);
    }
}
