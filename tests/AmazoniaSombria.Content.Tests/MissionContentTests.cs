using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Sqlite;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The real mission content (seeds + Tiled world) against the Core mission rules: every objective binds to the map,
/// escort hunters come from data (R2-10), the mission periods land in their day phase (V03, R4-04 N2) and every
/// zone a mission opens has a Root Seal to open (R2-11).
/// </summary>
public sealed class MissionContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(LoadData);
    private static readonly Lazy<WorldLayout> World = new(() =>
        new TiledWorldReader(Path.Combine(Root, "content-src", "tiled", "amazonia.tiled-project"), tilesetFallbackDirectory: null)
            .Read(Path.Combine(Root, "Content", "World", "amazonia.world")));

    private static GameDataSet LoadData()
    {
        string path = Path.Combine(Path.GetTempPath(), $"amazonia_missions_{Guid.NewGuid():N}.db");
        try
        {
            using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ToString()))
            {
                conn.Open();
                var (contentSql, _) = SchemaBootstrap.SplitSchemaSql(File.ReadAllText(Path.Combine(Root, "docs", "database_schema.sql")));
                SchemaBootstrap.ExecuteNonQuery(conn, contentSql);
                foreach (string seed in Directory.GetFiles(Path.Combine(Root, "data", "seed"), "*.sql").OrderBy(Path.GetFileName))
                    SchemaBootstrap.ExecuteNonQuery(conn, File.ReadAllText(seed));
            }
            return new SqliteGameDataSource(path).Load();
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static MissionWorldBindings Bindings() =>
        new(Data.Value, World.Value, id =>
            Data.Value.Enemies.TryGetValue(id, out var enemy) && enemy.IsBoss && BossEncounterProfile.From(enemy).SpawnOnObjective);

    private static IEnumerable<MissionObjectiveDefinition> Objectives() =>
        Data.Value.Missions.Values.SelectMany(m => m.Objectives);

    [Fact]
    public void Objectives_BindToTheWorld_WithEscortHuntersAndGoalsFromData()
    {
        var bindings = Bindings();
        var goals = new ObjectiveGoals(Data.Value, bindings);

        foreach (var objective in Objectives())
        {
            switch (objective.ObjectiveType)
            {
                case "escort":
                    var escort = Assert.IsType<EscortWorldBinding>(bindings.Get(objective.Id));
                    Assert.NotEmpty(escort.Hunters);
                    Assert.NotNull(goals.GoalOf(objective));
                    break;
                case "reach" or "stealth":
                    Assert.IsType<GoalWorldBinding>(bindings.Get(objective.Id));
                    break;
            }
        }

        // GDD_ROTEIRO_MISSOES M3: "surge um Vulto-Tocado ou Cuspidor de Timbó aleatório".
        var m3Escort = Assert.IsType<EscortWorldBinding>(bindings.Get("m3_obj3"));
        Assert.Equal(["touched_shade", "timbo_spitter"], m3Escort.Hunters.Select(e => e.Id));
        Assert.True(goals.ReachRadiusMeters > 0f && goals.StealthGoalRadiusMeters > 0f && goals.EscortArrivalRadiusMeters > 0f);
    }

    [Theory]
    [InlineData("day", DayPhase.ClearDay)]
    [InlineData("dawn", DayPhase.ClearDay)]
    [InlineData("dusk", DayPhase.Dusk)]
    [InlineData("night", DayPhase.DeepNight)]
    [InlineData("mist", DayPhase.ClearDay)]
    [InlineData("storm", DayPhase.ClearDay)]
    public void MissionPeriods_LandInTheirDayPhase(string period, DayPhase expected)
    {
        // Boca da Noite must read as Dusk and Breu as DeepNight on the HUD (GDD_DICIONARIO periods).
        var periods = TimeOfDayPeriods.FromBalance(Data.Value);

        Assert.Equal(expected, new TimeOfDay(periods.HourOf(period)).CurrentPhase);
    }

    [Fact]
    public void M6_ImposesTheBreuLocallyThroughTheWaves_ThenDawnBreaks()
    {
        var data = Data.Value;
        var clock = new MissionClock(data); // validates every forced_time_of_day and time_on_complete
        var missions = new MissionRunner(data, new EventBus(), new RootSealSet(data));
        missions.RestoreState(
            data.Missions.Values.Where(m => m.SequenceOrder < 6).Select(m => (m.Id, MissionStatus.Completed)),
            []);
        var periods = TimeOfDayPeriods.FromBalance(data);

        Assert.True(missions.TryStartMission("m6_dark_night"));
        Assert.Equal(TimeOfDayRequest.LocalAt(periods.HourOf("night")), clock.Update(missions));

        missions.NotifyTrigger(new MissionTrigger("talk", "dlg_m6_intro"));
        for (int wave = 0; wave < 2; wave++)
            missions.NotifyTrigger(new MissionTrigger("defend", "igapo_campfire_wave"));
        Assert.Null(clock.Update(missions));

        missions.NotifyTrigger(new MissionTrigger("defend", "igapo_campfire_wave"));
        Assert.Equal("m6_obj3", missions.GetCurrentObjective("m6_dark_night")?.Id);
        Assert.Equal(TimeOfDayRequest.LocalThenWorld(periods.HourOf("dawn")), clock.Update(missions));
    }

    [Fact]
    public void EveryZoneAMissionOpens_HasARootSealBarrierOnTheMap()
    {
        foreach (var mission in Data.Value.Missions.Values.Where(m => m.UnlocksZoneId is not null))
            Assert.Contains(World.Value.RootSeals, seal => seal.ZoneId == mission.UnlocksZoneId);
    }
}
