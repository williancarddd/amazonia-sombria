using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Loads and owns the elemental skill VFX atlas (<c>vfx_five_elements</c>: <c>elements_vfx_sheet.png/.json</c>), its
/// tileable noise (<c>vfx_noise_tile.png</c>) and the light VFX meshes the sheet lists (pillar, ring, vortex, dome).
/// Sprites are looked up by the ids the sheet declares; meshes go through <see cref="ObjModelLoader"/>. Anything missing
/// or broken is reported through <see cref="VfxAssetGuard"/> (fail fast in DEBUG, warning in release, R8-06).
/// </summary>
public sealed class SkillVfxAtlas : IDisposable
{
    public const int DefaultCellSize = 256;

    /// <summary>Mesh roles by the file name the sheet lists them under (asset metadata, not content ids).</summary>
    private static readonly Dictionary<string, string> MeshRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vfx_pillar.obj"] = nameof(PillarMesh),
        ["vfx_ring.obj"] = nameof(RingMesh),
        ["vfx_vortex.obj"] = nameof(VortexMesh),
        ["vfx_dome.obj"] = nameof(DomeMesh),
    };

    private readonly ILog? _log;
    private readonly HashSet<string> _reportedSprites = new(StringComparer.Ordinal);

    public Texture2D? AtlasTexture { get; }
    public Texture2D? NoiseTexture { get; }

    /// <summary>The sheet metadata, or null when the atlas could not be loaded.</summary>
    public VfxSpriteSheet? Sheet { get; }

    public int CellSize { get; } = DefaultCellSize;
    public int CellHeight { get; } = DefaultCellSize;
    public int Columns { get; } = 4;
    public int Rows { get; } = 4;

    public UnlitObjMesh? PillarMesh { get; }
    public UnlitObjMesh? RingMesh { get; }
    public UnlitObjMesh? VortexMesh { get; }
    public UnlitObjMesh? DomeMesh { get; }

    public SkillVfxAtlas(GraphicsDevice device, string? atlasPngPath, ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        _log = log;

        if (string.IsNullOrWhiteSpace(atlasPngPath) || !File.Exists(atlasPngPath))
        {
            VfxAssetGuard.Report(log, $"Skill VFX atlas 'vfx_five_elements' is missing ('{atlasPngPath ?? "not catalogued"}'); ground zones, telegraphs and strikes fall back to the plain area markers.");
            return;
        }

        try
        {
            Sheet = VfxSpriteSheet.Load(Path.ChangeExtension(atlasPngPath, ".json"));
        }
        catch (InvalidDataException ex)
        {
            VfxAssetGuard.Report(log, $"Skill VFX atlas 'vfx_five_elements' is unusable: {ex.Message}");
            return;
        }

        AtlasTexture = TextureLoader.LoadPremultiplied(device, atlasPngPath);
        CellSize = Sheet.CellWidth;
        CellHeight = Sheet.CellHeight;
        if (Sheet.Columns > 0)
            Columns = Sheet.Columns;
        if (Sheet.Rows > 0)
            Rows = Sheet.Rows;

        string baseDir = Path.GetDirectoryName(atlasPngPath) ?? string.Empty;
        if (Sheet.NoiseTile is { } noiseRelative)
        {
            string noisePath = Path.Combine(baseDir, noiseRelative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(noisePath))
            {
                // Noise is data for the shader, not a colour with alpha: load it as stored, not premultiplied.
                using var stream = File.OpenRead(noisePath);
                NoiseTexture = Texture2D.FromStream(device, stream);
            }
            else
                VfxAssetGuard.Report(log, $"Skill VFX noise tile '{noisePath}' is missing; zones use the flat fallback noise.");
        }

        foreach (string relative in Sheet.Meshes)
        {
            string full = Path.Combine(baseDir, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!MeshRoles.TryGetValue(Path.GetFileName(full), out string? role))
            {
                VfxAssetGuard.Report(log, $"Skill VFX sheet lists mesh '{relative}', which has no role in SkillVfxAtlas.");
                continue;
            }

            var mesh = TryLoadMesh(device, full);
            switch (role)
            {
                case nameof(PillarMesh): PillarMesh = mesh; break;
                case nameof(RingMesh): RingMesh = mesh; break;
                case nameof(VortexMesh): VortexMesh = mesh; break;
                default: DomeMesh = mesh; break;
            }
        }

        if (PillarMesh is null)
            VfxAssetGuard.Report(log, "Skill VFX sheet has no usable pillar mesh; line strikes draw without their lightning pillars.");
        if (RingMesh is null)
            VfxAssetGuard.Report(log, "Skill VFX sheet has no usable ring mesh; skills draw without their shockwave collars.");
    }

    /// <summary>Source rectangle of a sprite; a sprite the sheet does not declare is reported once and maps to cell (0, 0).</summary>
    public Rectangle GetSourceRect(string spriteId)
    {
        if (Sheet is not null && Sheet.TryGetCell(spriteId, out var cell))
            return cell;
        ReportMissingSprite(spriteId);
        return new Rectangle(0, 0, CellSize, CellHeight);
    }

    /// <summary>Normalised UV rectangle (x, y, width, height) of a sprite, for the surface shader.</summary>
    public Vector4 GetUvRect(string spriteId)
    {
        if (AtlasTexture is null)
            return new Vector4(0f, 0f, 1f, 1f);

        var rect = GetSourceRect(spriteId);
        float invW = 1f / Math.Max(1, AtlasTexture.Width);
        float invH = 1f / Math.Max(1, AtlasTexture.Height);
        return new Vector4(rect.X * invW, rect.Y * invH, rect.Width * invW, rect.Height * invH);
    }

    private void ReportMissingSprite(string spriteId)
    {
        if (Sheet is not null && _reportedSprites.Add(spriteId))
            VfxAssetGuard.Report(_log, $"Skill VFX atlas has no sprite '{spriteId}'.");
    }

    private UnlitObjMesh? TryLoadMesh(GraphicsDevice device, string path)
    {
        if (!File.Exists(path))
        {
            VfxAssetGuard.Report(_log, $"Skill VFX mesh '{path}' is missing.");
            return null;
        }

        try
        {
            return ObjModelLoader.LoadUnlitMesh(device, path);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or IOException
                                       or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            VfxAssetGuard.Report(_log, $"Skill VFX mesh '{path}' is unreadable: {ex.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        PillarMesh?.Dispose();
        RingMesh?.Dispose();
        VortexMesh?.Dispose();
        DomeMesh?.Dispose();
        NoiseTexture?.Dispose();
        AtlasTexture?.Dispose();
    }
}
