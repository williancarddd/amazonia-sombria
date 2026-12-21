using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Presentation.Vfx.Profiles;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Content.Tests.PresentationTestDoubles;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Validates that all 40 active skills declare a unique, bright, animated <see cref="SkillVfxProfile"/> with both
/// execution and target-impact effects, distinct palettes and motion signatures, and no Dead Lights pale orange.
/// </summary>
public sealed class SkillVfxUniquenessTests
{
    [Fact]
    public void EveryActiveSkill_HasARegisteredProfileMatchingItsElement()
    {
        var data = GameData();
        var activeSkills = data.Skills.Values
            .Where(s => string.Equals(s.SkillKind, "active", StringComparison.Ordinal))
            .OrderBy(s => s.ElementId, StringComparer.Ordinal)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(40, activeSkills.Count);

        var catalog = new SkillVfxProfileCatalog(data);
        var usedProfiles = new HashSet<string>(StringComparer.Ordinal);

        foreach (var skill in activeSkills)
        {
            string? declaredId = SkillVfxProfileCatalog.TryReadProfileId(skill.EffectJson);
            Assert.False(string.IsNullOrWhiteSpace(declaredId),
                $"Active skill '{skill.Id}' must declare 'vfx_profile' in effect_json.");
            Assert.True(catalog.TryResolveForSkill(skill.Id, out var profile),
                $"Active skill '{skill.Id}' references unregistered vfx_profile '{declaredId}'.");
            Assert.Equal(skill.ElementId, profile.ElementId);
            Assert.True(usedProfiles.Add(profile.Id),
                $"vfx_profile '{profile.Id}' is reused by more than one active skill (found on '{skill.Id}').");
        }

        Assert.Equal(activeSkills.Count, SkillVfxProfileCatalog.Definitions.Count);
    }

    [Fact]
    public void EverySkillProfile_IsBrightAnimatedWithinBounds_AndNeverUsesDeadLightsPaleOrange()
    {
        Assert.NotEmpty(SkillVfxProfileCatalog.Definitions);

        foreach (var p in SkillVfxProfileCatalog.Definitions.Values)
        {
            Color[] colors = [p.CoreColor, p.MidColor, p.GlowAccentColor, p.TargetImpactPrimary, p.TargetImpactAccent];
            foreach (var c in colors)
            {
                Assert.False(SkillVfxProfile.IsDeadLightsPaleOrange(c),
                    $"Profile '{p.Id}' uses color {c} which falls inside the Dead Lights pale-orange band.");
            }

            Assert.True(SkillVfxProfile.Luminance(p.CoreColor) >= 0.55f,
                $"Profile '{p.Id}' CoreColor {p.CoreColor} is too dark (luminance {SkillVfxProfile.Luminance(p.CoreColor):F2}).");
            Assert.True(SkillVfxProfile.Luminance(p.TargetImpactPrimary) >= 0.42f,
                $"Profile '{p.Id}' TargetImpactPrimary {p.TargetImpactPrimary} is too dark.");

            Assert.InRange(p.CastDurationSeconds, 0.25f, 0.80f);
            Assert.InRange(p.PeakDurationSeconds, 0.28f, 0.80f);
            Assert.InRange(p.LingerDurationSeconds, 0.40f, 1.25f);
            Assert.InRange(p.TargetImpactDurationSeconds, 0.30f, 0.78f);
            Assert.InRange(p.ExecutionParticleCount, 12, 26);
            Assert.InRange(p.TargetImpactParticleCount, 9, 20);
            Assert.InRange(p.ScaleMultiplier, 0.85f, 1.45f);
            Assert.InRange(p.PulseSpeed, 1.2f, 5.2f);
            Assert.True(MathF.Abs(p.SpinSpeed) >= 0.6f, $"Profile '{p.Id}' SpinSpeed must be animated.");
        }
    }

    [Fact]
    public void WithinEachClass_NoTwoSkillsShareTheSameVisualSignature()
    {
        var byElement = SkillVfxProfileCatalog.Definitions.Values.GroupBy(p => p.ElementId, StringComparer.Ordinal);
        foreach (var group in byElement)
        {
            var list = group.OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
            Assert.Equal(8, list.Count);

            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    var a = list[i];
                    var b = list[j];

                    float midDist = SkillVfxProfile.ColorDistance(a.MidColor, b.MidColor);
                    float accentDist = SkillVfxProfile.ColorDistance(a.GlowAccentColor, b.GlowAccentColor);
                    float impactDist = SkillVfxProfile.ColorDistance(a.TargetImpactPrimary, b.TargetImpactPrimary);
                    float maxColorDist = MathF.Max(midDist, MathF.Max(accentDist, impactDist));

                    bool samePatterns = a.ExecutionPattern == b.ExecutionPattern
                        && a.TargetImpactPattern == b.TargetImpactPattern;

                    Assert.True(maxColorDist >= 55f,
                        $"Profiles '{a.Id}' and '{b.Id}' in '{group.Key}' are too close in color (max dist {maxColorDist:F1}).");
                    Assert.False(samePatterns && midDist < 85f,
                        $"Profiles '{a.Id}' and '{b.Id}' share both ExecutionPattern and TargetImpactPattern with similar MidColor (dist {midDist:F1}).");
                }
            }
        }
    }

    [Fact]
    public void AcrossAll40Skills_NoTwoSkillsShareBothPatternsWithCloseColors()
    {
        var all = SkillVfxProfileCatalog.Definitions.Values.OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
        Assert.Equal(40, all.Count);

        for (int i = 0; i < all.Count; i++)
        {
            for (int j = i + 1; j < all.Count; j++)
            {
                var a = all[i];
                var b = all[j];
                if (a.ExecutionPattern == b.ExecutionPattern && a.TargetImpactPattern == b.TargetImpactPattern)
                {
                    float midDist = SkillVfxProfile.ColorDistance(a.MidColor, b.MidColor);
                    Assert.True(midDist >= 85f,
                        $"Cross-class collision: '{a.Id}' and '{b.Id}' share both patterns ({a.ExecutionPattern}/{a.TargetImpactPattern}) with MidColor dist {midDist:F1}.");
                }
            }
        }
    }

    [Fact]
    public void EverySkillProfile_EmitsBothExecutionAndTargetImpactParticles()
    {
        foreach (var p in SkillVfxProfileCatalog.Definitions.Values)
        {
            var particles = new ParticleSystem(AllSprites());
            particles.EmitSkillProfileExecution(Vector3.Zero, Vector3.UnitZ, p);
            int execCount = particles.CountAlive(ParticleCategory.Combat);
            Assert.True(execCount >= 10, $"Profile '{p.Id}' emitted too few execution particles ({execCount}).");

            particles.Clear();
            particles.EmitSkillProfileTargetImpact(new Vector3(3f, 0f, 0f), p, critical: false);
            int hitCount = particles.CountAlive(ParticleCategory.Combat);
            Assert.True(hitCount >= 8, $"Profile '{p.Id}' emitted too few target-impact particles ({hitCount}).");
        }
    }
}
