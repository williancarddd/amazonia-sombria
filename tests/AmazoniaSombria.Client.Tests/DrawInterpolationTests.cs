using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// Presentation drawn between the last two fixed steps (§6.1, R2-E review S1): what follows an actor is drawn where the
/// actor is drawn, while the hit tests keep the raw step position.
/// </summary>
public sealed class DrawInterpolationTests
{
    private const float Tolerance = 1e-4f;

    private static Actor MovedEnemy()
    {
        // One fixed step moved the enemy 0.6 m along X.
        var enemy = new Actor("vulto_tocado", Faction.Hostile, new Vector3(2f, 0.5f, 3f));
        enemy.BeginFixedStep();
        enemy.Position = new Vector3(2.6f, 0.5f, 3f);
        return enemy;
    }

    [Fact]
    public void Enemy_melee_telegraph_follows_the_drawn_enemy_and_keeps_its_reach()
    {
        var enemy = MovedEnemy();
        var disc = new EnemyThreatShape(EnemyThreatKind.Disc, enemy.Position, 1.8f, enemy.Position, 0f, 0.4f);

        var drawn = CombatFeedback.ToDrawnThreat(disc, enemy, 0.5f);

        Assert.Equal(2.3f, drawn.Origin.X, Tolerance);
        Assert.Equal(3f, drawn.Origin.Z, Tolerance);
        Assert.Equal(disc.RadiusMeters, drawn.RadiusMeters);
        Assert.Equal(disc.Progress, drawn.Progress);
        Assert.Equal(EnemyThreatKind.Disc, drawn.Kind);
    }

    [Fact]
    public void Enemy_lane_telegraph_moves_as_a_whole_without_turning()
    {
        var enemy = MovedEnemy();
        var lane = new EnemyThreatShape(EnemyThreatKind.Lane, enemy.Position, 0f, enemy.Position + new Vector3(0f, 0f, 8f), 0.3f, 0.7f);

        var drawn = CombatFeedback.ToDrawnThreat(lane, enemy, 0.25f);

        Assert.Equal(2.15f, drawn.Origin.X, Tolerance);
        Assert.Equal(2.15f, drawn.LaneEnd.X, Tolerance);
        Assert.Equal(11f, drawn.LaneEnd.Z, Tolerance);
        Assert.Equal(lane.LaneHalfWidthMeters, drawn.LaneHalfWidthMeters);
    }

    [Fact]
    public void Telegraph_is_unchanged_at_the_current_step_and_when_there_is_no_threat()
    {
        var enemy = MovedEnemy();
        var disc = new EnemyThreatShape(EnemyThreatKind.Disc, enemy.Position, 1.8f, enemy.Position, 0f, 1f);

        Assert.Equal(disc, CombatFeedback.ToDrawnThreat(disc, enemy, 1f));
        Assert.Equal(EnemyThreatShape.None, CombatFeedback.ToDrawnThreat(EnemyThreatShape.None, enemy, 0.5f));
    }
}
