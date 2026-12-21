using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Scenes.MainMenu;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Time;
using AmazoniaSombria.Infrastructure.Localization;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// R2 (W2 review): when the save file could not be opened at boot, Play is not blocked for the whole run: every press
/// asks the host to try again, as the notice ("tente de novo") promises. Update never draws, so the scene runs here
/// without a graphics device.
/// </summary>
public sealed class MainMenuPlayRetryTests
{
    private const string Unavailable = "ui.menu.save_unavailable";

    // The title menu is a front-end menu: it confirms with MenuConfirm (Enter or Space, V52).
    private static readonly InputFrame ConfirmPress =
        new(Vector2.Zero, Point.Zero, InputFrame.Bit(GameAction.MenuConfirm), InputFrame.Bit(GameAction.MenuConfirm), 0);

    private static readonly JsonTextProvider Text = new(Path.Combine(TestPaths.RepoRoot, "Content", "Localization", "pt-BR.json"));

    [Fact]
    public void Play_retries_on_each_press_and_starts_once_the_save_file_opens()
    {
        int tries = 0;
        int started = 0;
        var menu = CreateMenu(() => started++, Unavailable, () => ++tries < 2 ? Unavailable : null);

        menu.Update(default(FrameTime), ConfirmPress);
        Assert.Equal(1, tries);
        Assert.Equal(0, started);

        menu.Update(default(FrameTime), ConfirmPress);
        Assert.Equal(2, tries);
        Assert.Equal(1, started);
    }

    [Fact]
    public void Play_stays_blocked_without_a_retry_and_is_never_retried_once_available()
    {
        int started = 0;
        var blocked = CreateMenu(() => started++, "ui.menu.save_format_unsupported", retry: null);
        blocked.Update(default(FrameTime), ConfirmPress);
        Assert.Equal(0, started);

        int tries = 0;
        var available = CreateMenu(() => started++, playUnavailable: null, () => { tries++; return null; });
        available.Update(default(FrameTime), ConfirmPress);
        Assert.Equal(0, tries);
        Assert.Equal(1, started);
    }

    private static MainMenuScene CreateMenu(Action onStart, string? playUnavailable, Func<string?>? retry) => new(
        text: Text,
        font: null!,
        ui: null!,
        events: new EventBus(),
        version: "0.0.0",
        device: null!,
        assets: null,
        log: null!,
        onStartGameplay: onStart,
        onOpenSettings: () => { },
        onQuit: () => { },
        playUnavailableMessageKey: playUnavailable,
        retryPlayAvailability: retry);
}
