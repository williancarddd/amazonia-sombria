using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Loads the textures particles draw from (GPU side of <see cref="ParticleSheets"/>, main thread only, I-9). A missing or
/// broken sheet is reported through <see cref="VfxAssetGuard"/> (fail fast in DEBUG, warning in release) and replaced by
/// a soft procedural puff, so every particle still shows something.
/// </summary>
public static class ParticleSheetsLoader
{
    public static ParticleSheets Load(
        GraphicsDevice device,
        string? impactAtlasPath,
        SkillVfxAtlas skillAtlas,
        Texture2D softGlow,
        ICollection<IDisposable> owned,
        ILog? log)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(skillAtlas);
        ArgumentNullException.ThrowIfNull(softGlow);
        ArgumentNullException.ThrowIfNull(owned);

        var sheets = new ParticleSheets();
        sheets.Assign(ParticleSprite.SoftGlow, softGlow, null);
        AssignImpactSprites(device, impactAtlasPath, sheets, owned, log);
        AssignSkillSprites(skillAtlas, sheets, log);
        return sheets;
    }

    private static void AssignImpactSprites(GraphicsDevice device, string? atlasPath, ParticleSheets sheets,
        ICollection<IDisposable> owned, ILog? log)
    {
        Texture2D? atlas = null;
        VfxSpriteSheet? metadata = null;
        if (string.IsNullOrWhiteSpace(atlasPath) || !File.Exists(atlasPath))
        {
            VfxAssetGuard.Report(log, $"Particle atlas 'vfx_impact_particles' is missing ('{atlasPath ?? "not catalogued"}'); every particle falls back to one soft puff.");
        }
        else
        {
            try
            {
                metadata = VfxSpriteSheet.Load(Path.ChangeExtension(atlasPath, ".json"));
                atlas = TextureLoader.LoadPremultiplied(device, atlasPath);
                owned.Add(atlas);
            }
            catch (InvalidDataException ex)
            {
                VfxAssetGuard.Report(log, $"Particle atlas 'vfx_impact_particles' is unusable: {ex.Message}");
                metadata = null;
            }
        }

        if (atlas is null || metadata is null)
        {
            var puff = ProceduralTextures.Puff(device, 48, 29);
            owned.Add(puff);
            foreach (var sprite in ImpactSprites)
                sheets.Assign(sprite, puff, null);
            return;
        }

        foreach (var sprite in ImpactSprites)
        {
            string id = ParticleSheets.CellIds[sprite];
            if (metadata.TryGetCell(id, out var cell))
                sheets.Assign(sprite, atlas, cell);
            else
                VfxAssetGuard.Report(log, $"Particle atlas 'vfx_impact_particles' has no '{id}' cell; that particle kind is not drawn.");
        }
    }

    private static void AssignSkillSprites(SkillVfxAtlas skillAtlas, ParticleSheets sheets, ILog? log)
    {
        // The skill atlas reports its own absence; without it the skill particles are simply not drawn.
        if (skillAtlas.AtlasTexture is not { } texture || skillAtlas.Sheet is not { } metadata)
            return;

        foreach (var sprite in SkillSprites)
        {
            string id = ParticleSheets.CellIds[sprite];
            if (metadata.TryGetCell(id, out var cell))
                sheets.Assign(sprite, texture, cell);
            else
                VfxAssetGuard.Report(log, $"Skill VFX atlas has no '{id}' cell; that skill particle is not drawn.");
        }

        Span<Rectangle> frames = stackalloc Rectangle[ParticleSheets.BubbleFrameIds.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            if (!metadata.TryGetCell(ParticleSheets.BubbleFrameIds[i], out frames[i]))
            {
                VfxAssetGuard.Report(log, $"Skill VFX atlas has no '{ParticleSheets.BubbleFrameIds[i]}' cell; zone bubbles are not drawn.");
                return;
            }
        }
        sheets.AssignBubbleFrames(texture, frames);
    }

    private static readonly ParticleSprite[] ImpactSprites =
    [
        ParticleSprite.Puff, ParticleSprite.Spark, ParticleSprite.Leaf, ParticleSprite.Shard,
        ParticleSprite.Ring, ParticleSprite.StarFlash, ParticleSprite.Mote, ParticleSprite.Petal,
    ];

    private static readonly ParticleSprite[] SkillSprites =
    [
        ParticleSprite.RainStreak, ParticleSprite.WaterRipple, ParticleSprite.OzoneSmoke,
        ParticleSprite.ElectricArc, ParticleSprite.GlowCore,
    ];
}
