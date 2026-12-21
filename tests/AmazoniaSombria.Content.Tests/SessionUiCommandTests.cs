using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The screen commands of the session against the real content (W5 review): the extract cooldown explains a refused
/// drink, the active tool reads its typed effect, and the skill facades decide from the data, not from the screen.
/// </summary>
public sealed class SessionUiCommandTests
{
    private const string PathId = "stone_warden";

    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load());
    private static readonly Lazy<WorldLayout> Layout = new(() => ContentTestSupport.ReadWorldWithoutWarnings(Root));
    private static readonly Lazy<JsonTextProvider> Text = new(() =>
        new JsonTextProvider(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));

    [Fact]
    public void A_drink_refused_by_the_shared_extract_cooldown_shows_the_time_left()
    {
        var rpg = CreateSession();
        string extract = rpg.ItemEffects.QuickSlotItem(QuickSlotKind.Health)!;
        Assert.True(rpg.Bag.TryAdd(Data.Value.Items[extract], 2));

        Assert.True(rpg.TryQuickConsume(QuickSlotKind.Health));
        Assert.False(rpg.ExtractCooldown.IsReady);
        int left = rpg.CountQuickSlotItems(QuickSlotKind.Health);
        Assert.False(rpg.TryQuickConsume(QuickSlotKind.Health));

        string expected = new UiNumberFormat(Text.Value).Template("ui.toast.extract_cooldown",
            new UiNumberFormat(Text.Value).SecondsFixed1(rpg.ExtractCooldown.RemainingSeconds));
        Assert.Equal(expected, rpg.ToastMessage);
        Assert.Equal(left, rpg.CountQuickSlotItems(QuickSlotKind.Health)); // nothing was spent by the refusal
    }

    [Fact]
    public void The_active_tool_reads_invisibility_and_cooldown_from_its_typed_effect()
    {
        var rpg = CreateSession();
        string tool = rpg.ItemEffects.ActiveTools[0];
        var effect = rpg.ItemEffects.Get(tool);
        rpg.Tools.Add(tool);

        Assert.True(rpg.TryUseActiveTool());

        var numbers = new UiNumberFormat(Text.Value);
        Assert.Equal(numbers.Template("ui.toast.smoke_gourd_used", numbers.Seconds(effect.InvisibilitySeconds!.Value)), rpg.ToastMessage);
        Assert.Equal(effect.CooldownSeconds!.Value, rpg.SmokeGourdCooldownRemaining);
        Assert.False(rpg.TryUseActiveTool());
        Assert.Equal(numbers.Template("ui.toast.smoke_gourd_cooldown", numbers.Seconds(MathF.Ceiling(effect.CooldownSeconds.Value))), rpg.ToastMessage);
    }

    [Fact]
    public void The_hotbar_takes_only_skills_the_data_calls_active()
    {
        var rpg = CreateSession();
        var abilities = rpg.PlayerActor.Abilities!;
        var passive = Data.Value.Skills.Values.First(s => s.SkillKind != SkillEffectCatalog.ActiveKind);
        var active = Data.Value.Skills.Values.First(s => s.SkillKind == SkillEffectCatalog.ActiveKind);
        abilities.Unlock(passive.Id);
        abilities.Unlock(active.Id);

        Assert.False(rpg.IsActiveSkill(passive.Id));
        Assert.False(rpg.TryAssignHotbarSlot(1, passive.Id));
        Assert.True(rpg.TryAssignHotbarSlot(1, active.Id));
        Assert.Equal(active.Id, abilities.Hotbar[1]);
        Assert.False(rpg.TryAssignHotbarSlot(1, "no_such_skill"));
    }

    private static RpgSessionController CreateSession()
    {
        var layout = Layout.Value;
        var start = layout.Campfires[0].Position + new Vector2(5f, 5f);
        var rpg = new RpgSessionController(
            Data.Value,
            new EventBus(),
            Text.Value,
            new FlatTerrain(),
            layout,
            new SpatialHashGrid(),
            saves: null,
            new Vector3(start.X, 0f, start.Y),
            gameVersion: "0.1.0",
            getTimeOfDayHours: () => 10.5f,
            automaticSaves: false);
        rpg.TrySelectClass(PathId, suppressToastAndAudio: true);
        return rpg;
    }

    private sealed class FlatTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 10_000f;
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }
}
