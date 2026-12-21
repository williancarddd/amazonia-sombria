using System.Reflection;
using System.Runtime.InteropServices;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Scenes;
using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Client.Scenes.Loading;
using AmazoniaSombria.Client.Scenes.MainMenu;
using AmazoniaSombria.Client.Scenes.Profiles;
using AmazoniaSombria.Client.Scenes.Epilogue;
using AmazoniaSombria.Client.Scenes.Prologue;
using AmazoniaSombria.Client.Scenes.Settings;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Time;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Logging;
using AmazoniaSombria.Infrastructure.Paths;
using AmazoniaSombria.Infrastructure.Settings;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Bootstrap;

/// <summary>
/// Single Composition Root and MonoGame Game host (I-5). Runs MonoGame's variable-step loop, feeds real frame time
/// to <see cref="GameClock"/> (the one fixed-step accumulator, §6.1) and owns the global lifetime scope.
/// </summary>
public sealed class GameHost : Game
{
    private const string DesktopAppId = "com.amazoniasombria.game";

    private readonly GraphicsDeviceManager _graphics;
    private readonly AppPaths _paths;
    private readonly DisplayService _display = new();
    private readonly GameClock _clock = new();
    private readonly EventBus _events = new();
    private readonly SceneStack _scenes = new();
    private readonly AssetScope _globalScope = new("Global");

    // VSync off: frames are capped instead of running unbounded (W7 review); VSync on: the display paces them.
    private readonly FrameLimiter _frameLimiter = new();

    private FileLog _log = null!;
    private JsonSettingsStore _settingsStore = null!;
    private UserSettings _currentSettings = new();
    private InputService _input = null!;
    private JsonTextProvider _text = null!;
    private AudioService _audio = null!;
    private MusicDirector? _music;
    private GameAudioRouter _audioRouter = null!;
    private SpriteBatch _spriteBatch = null!;
    private BitmapFont _font = null!;
    private Texture2D _pixel = null!;
    private AmazoniaUiTheme _uiTheme = null!;
    private CursorService? _cursor;
    private ClickBurstOverlay? _clickBursts;
    private GameDataSet? _gameData;
    private AssetCatalog? _assets;
    private SqliteSaveRepository? _saveRepository;
    private string? _playUnavailableMessageKey;
    private bool _saveOpenRetryable;
    private string _version = "0.1.0";
#if DEBUG
    private bool _devModeEnabled = DevMode.ResolveInitialEnabled();
#else
    private const bool _devModeEnabled = false;
#endif
    private readonly List<PosixSignalRegistration> _closeSignals = [];
    private volatile bool _systemCloseRequested;

    /// <summary>How long a crash on another thread waits for the game thread to close (and save) the session.</summary>
    private static readonly TimeSpan FatalCloseTimeout = TimeSpan.FromSeconds(5);
    private readonly int _gameThreadId = Environment.CurrentManagedThreadId;
    private readonly TaskCompletionSource _scenesClosed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _fatalErrorHandled;
#if DEBUG
    private readonly DebugOverlay _debugOverlay = new();
    private bool _pendingScreenshot;
    // AMAZONIA_AUTO_SCREENSHOT_S=<s>[,<s>...]: captures screenshots that long after boot (visual checks without a keyboard).
    private readonly Queue<float> _autoScreenshotTimes = new(
        (Environment.GetEnvironmentVariable("AMAZONIA_AUTO_SCREENSHOT_S") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => float.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : -1f)
            .Where(v => v > 0f)
            .Order());
    private float _debugClockSeconds;
#endif

    static GameHost()
    {
        if (OperatingSystem.IsLinux())
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SDL_VIDEODRIVER")) &&
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            {
                Environment.SetEnvironmentVariable("SDL_VIDEODRIVER", "wayland");
            }
            Environment.SetEnvironmentVariable("SDL_VIDEO_WAYLAND_WMCLASS", DesktopAppId);
            Environment.SetEnvironmentVariable("SDL_VIDEO_X11_WMCLASS", DesktopAppId);
        }
    }

    public GameHost()
    {
        _paths = new AppPaths();
        _paths.EnsureUserDirectoriesExist();

        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = DisplayService.VirtualWidth,
            PreferredBackBufferHeight = DisplayService.VirtualHeight,
            PreferredDepthStencilFormat = DepthFormat.Depth24,
            SynchronizeWithVerticalRetrace = true,
            // Use SDL_WINDOW_FULLSCREEN_DESKTOP so fullscreen hides OS docks/taskbars cleanly on Linux & Windows.
            HardwareModeSwitch = false,
        };
        // The window keeps the size chosen in Settings (UserSettings.SupportedResolutions); the player cannot drag or
        // maximize it to an arbitrary size.
        Window.AllowUserResizing = false;
        IsMouseVisible = true;

        // GameClock is the only fixed-step accumulator (§6.1). MonoGame's own fixed step would hand Update a constant
        // 1/60 s, cap drawing at 60 FPS, bypass the clock's spiral-of-death clamp and blind the FPS overlay (R6-01).
        // VSync (SynchronizeWithVerticalRetrace above / Settings) paces the frames, or FrameLimiter when it is off.
        IsFixedTimeStep = false;
    }

    protected override void Initialize()
    {
        _version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.0";
        _log = _globalScope.Track(new FileLog(_paths.LogsDirectory));
        _log.Info("Boot", $"Starting AmazoniaSombria v{_version} (Content={_paths.ContentRoot})");
        RegisterCloseSignals();

        _settingsStore = new JsonSettingsStore(_paths.SettingsPath, _log);
        _currentSettings = _settingsStore.Load();

        var bindings = new InputBindings();
        bindings.Import(_currentSettings.KeyBindings, _log);
        _input = new InputService(bindings);

        ApplyVideoSettings(_currentSettings);
#if DEBUG
        // AMAZONIA_DEBUG_OVERLAY=1 opens the FPS/frame-time overlay at boot (frame pacing checks without a keyboard).
        _debugOverlay.Visible = Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_OVERLAY") == "1";
#endif

        _text = new JsonTextProvider(ContentFiles.Localization(_paths.ContentRoot));
        // The window icon is the embedded Icon.bmp, which MonoGame's SDL window loads and sets by itself.
        Window.Title = _text.Get("ui.game.title");

        string dbPath = ContentFiles.GameDataDatabase(_paths.ContentRoot);
        if (File.Exists(dbPath))
        {
            _gameData = new SqliteGameDataSource(dbPath).Load();
            _log.Info("Data", $"Loaded game_data.db ({_gameData.Zones.Count} zones, {_gameData.Classes.Count} classes, {_gameData.Missions.Count} missions).");
            _currentSettings = _currentSettings.WithKnownDifficulty(_gameData.DifficultyPresets.Keys);
        }
        else
        {
            _log.Warn("Data", $"game_data.db not found at '{dbPath}'. Run tools/DataBuilder.");
        }

        string catalogPath = ContentFiles.AssetCatalogFile(_paths.ContentRoot);
        if (File.Exists(catalogPath))
            _assets = new AssetCatalog(catalogPath, _paths.ContentRoot);
        else
            _log.Warn("Assets", $"Asset catalog not found at '{catalogPath}'; sprites fall back to placeholders.");

        OpenSaveRepository();

        _audio = _globalScope.Track(new AudioService(ContentFiles.SfxDirectory(_paths.ContentRoot),
            ContentFiles.VoicesDirectory(_paths.ContentRoot), ContentFiles.AmbienceDirectory(_paths.ContentRoot), _log));
        ApplyAudioSettings(_currentSettings);
        var weaponSounds = WeaponSoundBook.FromItems(_gameData?.Items.Values ?? [], _log);
        _audioRouter = _globalScope.Track(new GameAudioRouter(_events, _audio, weaponSounds, _log, _gameData));
        if (_assets is { } musicAssets)
            _music = _globalScope.Track(new MusicDirector(MusicDirector.FileOpener(musicAssets.ResolvePath, _log), () => _audio.MusicGain));

        base.Initialize();
    }

    protected override void LoadContent()
    {
        _spriteBatch = _globalScope.Track(new SpriteBatch(GraphicsDevice));
        // §8.21 / RISK-3: report broken shaders at boot. A broken shader never stops the boot (renderers fall back).
        try
        {
            ShaderLoader.ValidateAll(GraphicsDevice, _paths.ContentRoot, _log);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.Error("Shaders", $"Shader validation could not run: {ex}");
        }
        _pixel = _globalScope.Track(ProceduralTextures.Pixel(GraphicsDevice));
        _uiTheme = _globalScope.Track(new AmazoniaUiTheme(GraphicsDevice, _pixel, _log, _assets));
        _font = _globalScope.Track(BitmapFont.Load(GraphicsDevice,
            (_assets ?? throw new InvalidOperationException("The asset catalog is missing; the UI font 'font_ui' cannot be resolved.")).ResolvePath("font_ui")));
        _cursor = _globalScope.Track(new CursorService(GraphicsDevice, _assets, _log));
        _clickBursts = _globalScope.Track(new ClickBurstOverlay(GraphicsDevice, _assets, _log));

        if (_currentSettings.Fullscreen)
            ApplyVideoSettings(_currentSettings, force: true);

        _display.UpdateFromViewport(GraphicsDevice.Viewport);
        ShowMainMenu();
#if DEBUG
        StartDebugScene(Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_START"));
#endif
    }

    protected override void Update(GameTime gameTime)
    {
        if (_systemCloseRequested)
        {
            Exit();
            return;
        }

        float realDt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _display.UpdateFromViewport(GraphicsDevice.Viewport);

        var input = _input.Poll(_display.UiScale);
#if DEBUG
        _debugOverlay.RecordFrame();
        if (input.IsPressed(GameAction.ToggleDebugOverlay))
            _debugOverlay.Visible = !_debugOverlay.Visible;
        if (input.IsPressed(GameAction.CaptureScreenshot))
            _pendingScreenshot = true;
        _debugClockSeconds += realDt;
        if (_autoScreenshotTimes.Count > 0 && _debugClockSeconds >= _autoScreenshotTimes.Peek())
        {
            _autoScreenshotTimes.Dequeue();
            _pendingScreenshot = true;
        }
#endif

        int steps = _clock.Advance(realDt);
        var frameTime = _clock.CreateFrameTime(realDt, steps);

        _scenes.Update(in frameTime, in input);
        _audio.Update(realDt);
        _music?.Update(realDt, _scenes.MusicCue);

        // Pointer feedback: the top scene reports what is under the mouse; every click blooms an amber ring.
        _cursor?.Apply(_scenes.Top?.Cursor ?? CursorState.Default, _display.UiScale, input.IsHeld(GameAction.UiClick));
        if (input.IsPressed(GameAction.UiClick))
            _clickBursts?.Trigger(input.VirtualCursor);
        _clickBursts?.Update(realDt);

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        var context = new RenderContext
        {
            Device = GraphicsDevice,
            SpriteBatch = _spriteBatch,
            Display = _display,
            InterpolationAlpha = _clock.InterpolationAlpha,
        };

        _scenes.Draw(context);
        _clickBursts?.Draw(_spriteBatch, _display);

#if DEBUG
        _debugOverlay.Draw(context, _font, _pixel, _audio, _scenes.Top as GameplayScene, _devModeEnabled);
        if (_pendingScreenshot)
        {
            _pendingScreenshot = false;
            string saved = ScreenshotCapture.SaveBackbuffer(GraphicsDevice, Path.Combine(_paths.UserDataRoot, "screenshots"));
            _log.Info("Debug", $"Saved screenshot: {saved}");
        }
#endif

        base.Draw(gameTime);
    }

    /// <summary>Presents the frame, then (VSync off) waits for the next frame slot, so input is polled right before use.</summary>
    protected override void EndDraw()
    {
        base.EndDraw();
        _frameLimiter.WaitForNextFrame();
    }

    /// <summary>
    /// Every way out (window close button, Alt+F4, the menu's Sair, a system shutdown) passes here: the scenes end
    /// before teardown, so the gameplay session saves where the player stands (D38).
    /// </summary>
    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        base.OnExiting(sender, args);
        if (args.Cancel)
            return;

        _log.Info("Boot", "Closing the game.");
        CloseScenes();
    }

    /// <summary>Ends every scene, so the gameplay session saves where the player stands (D38); failures are logged.</summary>
    private void CloseScenes()
    {
        try
        {
            _scenes.Clear();
        }
        catch (AggregateException ex)
        {
            _log.Error("Boot", $"Scene shutdown failed: {ex.Flatten()}");
        }
        finally
        {
            _scenesClosed.TrySetResult();
        }
    }

    /// <summary>
    /// Last-chance crash path, called by Program.cs (R6-05): logs the exception and saves the running session the way a
    /// normal close does (D38). On the game thread the scenes end right here. From another thread the game thread is
    /// asked to close, as for SIGTERM, and this call waits for it, because saving from a foreign thread would race the
    /// simulation. Only the first fatal error is handled. Returns false when the game log does not exist yet (a crash
    /// during boot), so the caller writes the error somewhere else.
    /// </summary>
    public bool HandleFatalError(Exception exception, string source)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (Interlocked.Exchange(ref _fatalErrorHandled, 1) != 0)
            return true;
        if (_log is null)
            return false;

        // A crash during teardown finds the game log already disposed with the global scope: the report is appended
        // to the same log file through a log of its own (FileLog itself falls back to stderr if even that fails).
        using FileLog? reopened = _log.IsDisposed ? FileLog.AppendTo(_paths.LogsDirectory) : null;
        FileLog log = reopened ?? _log;
        log.Error("Crash", $"Unhandled exception ({source}): {exception}");
        if (Environment.CurrentManagedThreadId == _gameThreadId)
        {
            CloseScenes();
        }
        else
        {
            _systemCloseRequested = true;
            if (!_scenesClosed.Task.Wait(FatalCloseTimeout))
                log.Error("Crash", "The game thread did not close the session in time; the last save is what remains.");
        }
        return true;
    }

    /// <summary>A background task failed and nobody observed it: logged, the game keeps running.</summary>
    public void ReportUnobservedTaskError(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        _log?.Error("Crash", $"Unobserved background task exception: {exception}");
    }

    /// <summary>
    /// Shutdown, logout, a closed terminal or Ctrl+C would end the process without a normal close and lose the
    /// session. Those signals are turned into a normal close on the game thread instead.
    /// </summary>
    private void RegisterCloseSignals()
    {
        foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGHUP })
        {
            try
            {
                _closeSignals.Add(PosixSignalRegistration.Create(signal, OnCloseSignal));
            }
            catch (PlatformNotSupportedException)
            {
                // Signal not available on this OS; the window close still saves.
            }
        }
    }

    private void OnCloseSignal(PosixSignalContext context)
    {
        context.Cancel = true;
        _systemCloseRequested = true;
    }

    protected override void UnloadContent()
    {
        foreach (var registration in _closeSignals)
            registration.Dispose();
        _closeSignals.Clear();
        _scenes.Dispose();
        _globalScope.Dispose();
        base.UnloadContent();
    }

#if DEBUG
    /// <summary>
    /// Visual checks with AMAZONIA_AUTO_SCREENSHOT_S: AMAZONIA_DEBUG_START=prologue[:card] or epilogue[:card] opens the
    /// prologue or the epilogue on a 1-based card (ends back at the main menu); AMAZONIA_DEBUG_START=gameplay starts a fresh session in the
    /// Clareira on profile slot 3 (nothing is written unless the player saves at a campfire).
    /// </summary>
    private void StartDebugScene(string? spec)
    {
        if (string.Equals(spec, "gameplay", StringComparison.OrdinalIgnoreCase))
        {
            // Throwaway capture session: no save on closing and no periodic autosave, so slot 3 is only written at a campfire.
            StartGameplay(3, "normal", null, automaticSaves: false, showLoadingScreen: false);
            return;
        }
        if (spec is not null && spec.StartsWith("credits", StringComparison.OrdinalIgnoreCase))
        {
            _scenes.ReplaceAll(new CreditsScene(_text, _font, _uiTheme, _events, onComplete: ShowMainMenu));
            return;
        }
        if (spec is not null && spec.StartsWith("epilogue", StringComparison.OrdinalIgnoreCase))
        {
            int epilogueCard = spec.Split(':') is [_, var cardText] && int.TryParse(cardText, out int cardNumber) ? cardNumber - 1 : 0;
            _scenes.ReplaceAll(new EpilogueScene(_text, _font, _uiTheme, _events, GraphicsDevice, _assets, _log,
                onComplete: ShowMainMenu, startCard: epilogueCard, showPostCreditsTeaser: epilogueCard >= EpilogueTimeline.FinalCardIndex));
            return;
        }
        if (spec is null || !spec.StartsWith("prologue", StringComparison.OrdinalIgnoreCase))
            return;

        int card = spec.Split(':') is [_, var n] && int.TryParse(n, out int parsed) ? parsed - 1 : 0;
        _scenes.ReplaceAll(new PrologueScene(_text, _font, _uiTheme, _events, GraphicsDevice, _audio, _assets, _log,
            onComplete: ShowMainMenu, startCard: card));
    }
#endif

    private void ShowMainMenu()
    {
        _scenes.ReplaceAll(new MainMenuScene(
            _text,
            _font,
            _uiTheme,
            _events,
            _version,
            GraphicsDevice,
            _assets,
            _log,
            onStartGameplay: ShowProfileSelect,
            onOpenSettings: OpenSettings,
            onQuit: Exit,
            playUnavailableMessageKey: _playUnavailableMessageKey,
            retryPlayAvailability: RetryOpenSaveRepository
#if DEBUG
            ,
            getDevMode: () => _devModeEnabled,
            setDevMode: enabled =>
            {
                _devModeEnabled = enabled;
                _log.Info("Boot", $"DevMode toggled from Title Screen: {(enabled ? "ON" : "OFF")}");
            }
#endif
            ));
    }

    /// <summary>
    /// Opens the save file. A corrupted file never stops the boot: the repository quarantines it and starts a clean
    /// one, and the profile screen warns about it (V29). A file this build cannot read, or cannot open right now, is
    /// kept and Play explains why instead of running a session whose progress would be lost; only the second case
    /// (locked by another window, no permission, disk failure) is tried again, each time the player presses Play.
    /// </summary>
    private void OpenSaveRepository()
    {
        try
        {
            _saveRepository = new SqliteSaveRepository(_paths.SaveDatabasePath, _log);
            _playUnavailableMessageKey = null;
            _saveOpenRetryable = false;
        }
        catch (InvalidDataException ex)
        {
            _log.Error("Save", ex.Message);
            _playUnavailableMessageKey = "ui.menu.save_format_unsupported";
            _saveOpenRetryable = false;
        }
        catch (SaveStorageException)
        {
            _playUnavailableMessageKey = "ui.menu.save_unavailable"; // logged by the repository
            _saveOpenRetryable = true;
        }
    }

    /// <summary>
    /// Called by the main menu when Play is pressed while it is unavailable: tries to open a save file that could not
    /// be opened before ("tente de novo"). Returns the message key that still blocks Play, or null when Play may go on.
    /// </summary>
    private string? RetryOpenSaveRepository()
    {
        if (_saveRepository is null && _saveOpenRetryable)
        {
            _log.Info("Save", "Trying to open the save file again.");
            OpenSaveRepository();
        }
        return _playUnavailableMessageKey;
    }

    private void ShowProfileSelect()
    {
        if (_saveRepository is null)
        {
            StartGameplay(1, _currentSettings.DefaultDifficultyId, null);
            return;
        }

        _scenes.ReplaceAll(new ProfileSelectScene(
            _text,
            _font,
            _uiTheme,
            _events,
            _saveRepository,
            _gameData,
            _currentSettings.DefaultDifficultyId,
            onSelectProfile: (slotIndex, difficultyId, loadedSnapshot) =>
            {
                if (loadedSnapshot is null)
                {
                    _scenes.ReplaceAll(new PrologueScene(
                        _text,
                        _font,
                        _uiTheme,
                        _events,
                        GraphicsDevice,
                        _audio,
                        _assets,
                        _log,
                        onComplete: () => StartGameplay(slotIndex, difficultyId, null)));
                }
                else
                {
                    StartGameplay(slotIndex, difficultyId, loadedSnapshot);
                }
            },
            onBack: ShowMainMenu,
            device: GraphicsDevice,
            assets: _assets,
            log: _log));
    }

    private void StartGameplay(
        int saveSlotIndex,
        string difficultyId,
        SessionSnapshot? loadedSnapshot,
        bool automaticSaves = true,
        bool showLoadingScreen = true)
    {
        var gameplay = new GameplayScene(
            GraphicsDevice,
            _paths.ContentRoot,
            _text,
            _font,
            _uiTheme,
            _events,
            _audio,
            _gameData,
            _assets,
            _log,
            _saveRepository,
            _version,
            difficultyId,
            saveSlotIndex,
            loadedSnapshot,
            onTriggerHitStop: _clock.HitStop,
            onOpenSettings: OpenSettings,
            onReturnToMenu: ShowMainMenu,
            getSettings: () => _currentSettings,
            bindings: _input.Bindings,
            automaticSaves: automaticSaves,
            devModeEnabled: _devModeEnabled,
            display: _display,
            onShowEpilogue: ShowEpilogue);

        if (!showLoadingScreen)
        {
            _scenes.ReplaceAll(gameplay);
            return;
        }

        _scenes.ReplaceAll(new LoadingScene(
            _text,
            _font,
            _uiTheme,
            GraphicsDevice,
            gameplay,
            // Enter first, then drop the loading screen: a failing Enter leaves it up in its error state (R2 review).
            onReady: readyScene => _scenes.HandOver(readyScene),
            onFailed: ShowMainMenu,
            log: _log,
            assets: _assets,
            bindings: _input.Bindings));
    }

    /// <summary>
    /// Plays the full v1 ending over the frozen world: epilogue cards 1–2 ("O Nascer de Kuaracy"),
    /// scrolling final credits, and the post-credits spark + sequel teaser (v2 hook), then returns to the crater.
    /// </summary>
    private void ShowEpilogue()
    {
        _scenes.Push(new EpilogueScene(
            _text, _font, _uiTheme, _events, GraphicsDevice, _assets, _log,
            onComplete: ShowCredits,
            startCard: 0,
            endCard: 1));
    }

    private void ShowCredits()
    {
        _scenes.Pop();
        _scenes.Push(new CreditsScene(_text, _font, _uiTheme, _events, onComplete: ShowPostCreditsTeaser));
    }

    private void ShowPostCreditsTeaser()
    {
        _scenes.Pop();
        _scenes.Push(new EpilogueScene(
            _text, _font, _uiTheme, _events, GraphicsDevice, _assets, _log,
            onComplete: _scenes.Pop,
            startCard: EpilogueTimeline.FinalCardIndex,
            endCard: EpilogueTimeline.FinalCardIndex,
            showPostCreditsTeaser: true));
    }

    private void OpenSettings()
    {
        _scenes.Push(new SettingsScene(
            _text,
            _font,
            _uiTheme,
            _events,
            _input.Bindings,
            getCurrentSettings: () => _currentSettings,
            applyAndSave: ApplyAndSaveSettings,
            previewAudio: ApplyAudioSettings,
            onClose: () => _scenes.Pop(),
            difficultyOrder: _gameData is not null ? CampaignStart.DifficultyOrder(_gameData) : []));
    }

    private bool ApplyAndSaveSettings(UserSettings next)
    {
        _currentSettings = next.Normalized();
        ApplyAudioSettings(_currentSettings);
        ApplyVideoSettings(_currentSettings);
        try
        {
            _settingsStore.Save(_currentSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Settings", $"Could not write settings: {ex.Message}");
            return false;
        }
        _log.Info("Settings", $"Saved settings (Master={_currentSettings.MasterVolume:0.0}, Res={_currentSettings.ResolutionWidth}x{_currentSettings.ResolutionHeight}, FS={_currentSettings.Fullscreen}, Diff={_currentSettings.DefaultDifficultyId}, NpcNames={_currentSettings.ShowNpcNames}).");
        return true;
    }

    private void ApplyAudioSettings(UserSettings s)
    {
        _audio.MasterVolume = s.MasterVolume;
        _audio.SetBusVolume(AudioBus.Sfx, s.SfxVolume);
        _audio.SetBusVolume(AudioBus.Ui, s.UiVolume);
        _audio.SetBusVolume(AudioBus.Ambience, s.AmbienceVolume);
        _audio.SetBusVolume(AudioBus.Music, s.MusicVolume);
    }

    private void ApplyVideoSettings(UserSettings s, bool force = false)
    {
        var displayMode = GraphicsDevice?.Adapter?.CurrentDisplayMode ?? GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        int targetWidth = s.Fullscreen ? displayMode.Width : s.ResolutionWidth;
        int targetHeight = s.Fullscreen ? displayMode.Height : s.ResolutionHeight;

        bool wasFullScreen = _graphics.IsFullScreen;
        bool changed = force ||
            _graphics.IsFullScreen != s.Fullscreen ||
            _graphics.HardwareModeSwitch ||
            _graphics.PreferredBackBufferWidth != targetWidth ||
            _graphics.PreferredBackBufferHeight != targetHeight ||
            _graphics.SynchronizeWithVerticalRetrace != s.VSync ||
            Window.IsBorderless != s.Fullscreen;

        _frameLimiter.Enabled = !s.VSync;
        if (!changed)
            return;

        // Borderless desktop fullscreen (HardwareModeSwitch = false -> SDL_WINDOW_FULLSCREEN_DESKTOP) at native
        // display size ensures Linux WMs (X11/Wayland/GNOME/KDE) and Windows DWM hide the OS taskbar/dock cleanly.
        _graphics.HardwareModeSwitch = false;
        _graphics.SynchronizeWithVerticalRetrace = s.VSync;

        if (s.Fullscreen)
        {
            Window.AllowUserResizing = false;
            Window.IsBorderless = true;
            _graphics.PreferredBackBufferWidth = targetWidth;
            _graphics.PreferredBackBufferHeight = targetHeight;
            _graphics.IsFullScreen = true;
            _graphics.ApplyChanges();
        }
        else
        {
            _graphics.IsFullScreen = false;
            Window.IsBorderless = false;
            Window.AllowUserResizing = false;
            _graphics.PreferredBackBufferWidth = targetWidth;
            _graphics.PreferredBackBufferHeight = targetHeight;
            _graphics.ApplyChanges();

            if (wasFullScreen)
            {
                int cx = Math.Max(0, (displayMode.Width - targetWidth) / 2);
                int cy = Math.Max(0, (displayMode.Height - targetHeight) / 2);
                Window.Position = new Point(cx, cy);
            }
        }

        if (GraphicsDevice is not null)
            _display.UpdateFromViewport(GraphicsDevice.Viewport);
    }
}
