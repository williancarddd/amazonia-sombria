namespace AmazoniaSombria.Client.Assets;

/// <summary>
/// The fixed runtime files under Content/ that have no catalog id of their own: the databases, the localization
/// table, the audio folders the cue pool scans, the Tiled world folder and the presentation parameter files
/// (<c>Content/Rendering</c>). Catalogued art (the UI font and emblem included: <c>font_ui</c>, <c>app_icon</c>, the
/// <c>ui_surface_textures</c> folder) is resolved by <see cref="AssetCatalog"/>; between the two, no code outside
/// Client/Assets builds a path into Content (§4.4, §9.2, I-19).
/// </summary>
public static class ContentFiles
{
    public static string Localization(string contentRoot) => Path.Combine(contentRoot, "Localization", "pt-BR.json");

    public static string GameDataDatabase(string contentRoot) => Path.Combine(contentRoot, "Data", "game_data.db");

    /// <summary>Copy of docs/GDD_ASSETS.json placed next to the content database at build time.</summary>
    public static string AssetCatalogFile(string contentRoot) => Path.Combine(contentRoot, "Data", "GDD_ASSETS.json");

    /// <summary>Folder the sound-effect cues are scanned in (every .wav below it, by file-name prefix).</summary>
    public static string SfxDirectory(string contentRoot) => Path.Combine(contentRoot, "Audio", "Sfx");

    /// <summary>Folder of the voice onomatopoeia cues.</summary>
    public static string VoicesDirectory(string contentRoot) => Path.Combine(contentRoot, "Audio", "Voices");

    /// <summary>Folder of the ambience loops and positional emitter sounds.</summary>
    public static string AmbienceDirectory(string contentRoot) => Path.Combine(contentRoot, "Audio", "Ambience");

    /// <summary>The shipped Tiled world: <c>amazonia.world</c>, the project, tilesets and the generated terrain heightfield.</summary>
    public static string WorldDirectory(string contentRoot) => Path.Combine(contentRoot, "World");

    /// <summary>Camera and zoom parameters (D15, V15).</summary>
    public static string CameraConfigFile(string contentRoot) => Path.Combine(contentRoot, "Rendering", "camera.json");

    /// <summary>Atmosphere presets cited by the Tiled <c>Atmosphere</c> areas (§8.20.11).</summary>
    public static string AtmospheresFile(string contentRoot) => Path.Combine(contentRoot, "Rendering", "atmospheres.json");

    /// <summary>Which map props host firefly colonies (D46, V22).</summary>
    public static string FirefliesFile(string contentRoot) => Path.Combine(contentRoot, "Rendering", "fireflies.json");
}
