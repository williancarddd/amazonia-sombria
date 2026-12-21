using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Definitions;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The seeded Raízes do Caminho against owner decision V61 (on the V53 proposal): one root, a "1 of 2" choice at every
/// even Grau 2..14 hanging from the root, the Grau 14 apex costing 2, points that exactly pay for one full path, and
/// modifiers that only name skills the same path can hold.
/// </summary>
public sealed class SkillTreeContentTests
{
    private const int FirstChoiceGrade = 2;
    private const int LastChoiceGrade = 14;
    private const int ApexGrade = 14;
    private const int ApexPointCost = 2;

    private static readonly Lazy<GameDataSet> SeedData = new(ContentTestSupport.LoadSeededGameData);

    private static IEnumerable<int> ChoiceGrades() =>
        Enumerable.Range(FirstChoiceGrade, LastChoiceGrade - FirstChoiceGrade + 1).Where(g => g % 2 == 0);

    private static SkillTreeNodeDefinition[] NodesOf(GameDataSet data, string classId) =>
        data.SkillTreeNodes.Values.Where(n => n.ClassId == classId).ToArray();

    [Fact]
    public void EveryPath_HasOneRootAndTwoNodesAtEachEvenGrade_AllUnderTheRoot()
    {
        var data = SeedData.Value;
        Assert.NotEmpty(data.Classes);
        foreach (var cls in data.Classes.Values)
        {
            var nodes = NodesOf(data, cls.Id);
            var root = Assert.Single(nodes, n => n.BranchSide == "root");
            Assert.Equal(1, root.RequiredLevel);
            Assert.Null(root.ParentNodeId);

            var choiceGrades = ChoiceGrades().ToArray();
            Assert.Equal(1 + choiceGrades.Length * 2, nodes.Length);
            foreach (int grade in choiceGrades)
            {
                var atGrade = nodes.Where(n => n.RequiredLevel == grade).OrderBy(n => n.BranchSide, StringComparer.Ordinal).ToArray();
                Assert.Equal(["left", "right"], atGrade.Select(n => n.BranchSide));
                // D3: the parent is the root, so no Grau decides another one.
                Assert.All(atGrade, n => Assert.Equal(root.Id, n.ParentNodeId));
            }

            // Every node's skill is a tree skill of the path's element.
            foreach (var node in nodes)
            {
                var skill = data.Skills[node.SkillId];
                Assert.Equal("skill_tree", skill.GrantSource);
                Assert.Equal(cls.ElementId, skill.ElementId);
            }
            Assert.Equal(nodes.Length, nodes.Select(n => n.SkillId).Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void OnlyTheGrau14ApexCostsTwoPoints_AndItIsAPassiveWithADrawback()
    {
        var data = SeedData.Value;
        var catalog = SkillEffectCatalog.Build(data, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        foreach (var node in data.SkillTreeNodes.Values)
        {
            if (node.RequiredLevel != ApexGrade)
            {
                Assert.True(node.PointCost == 1, $"{node.Id} costs {node.PointCost}; only the Grau {ApexGrade} apex costs {ApexPointCost}.");
                continue;
            }

            Assert.Equal(ApexPointCost, node.PointCost);
            Assert.Equal(SkillEffectCatalog.PassiveKind, data.Skills[node.SkillId].SkillKind);
            Assert.True(catalog.TryGetPassive(node.SkillId, out var apex));
            Assert.True(HasBonus(apex) && HasPenalty(apex), $"{node.SkillId} must trade a bonus for a penalty.");
        }
    }

    [Fact]
    public void SkillPointsUpToGrau15PlusTheMastery_PayExactlyForOneFullPath()
    {
        var data = SeedData.Value;

        // V61: points only at even Graus 2..14; attribute points unchanged.
        foreach (var level in data.LevelProgression.Values)
        {
            int expected = level.Level >= FirstChoiceGrade && level.Level <= LastChoiceGrade && level.Level % 2 == 0 ? 1 : 0;
            Assert.True(expected == level.SkillPointsGained, $"Grau {level.Level} grants {level.SkillPointsGained} skill points.");
        }
        int gradePoints = data.LevelProgression.Values.Sum(l => l.SkillPointsGained);

        foreach (var cls in data.Classes.Values)
        {
            // R-8: the same-element elder's Mastery grants one more point (VillageGiftService).
            int masteryPoints = data.Npcs.Values.Count(n =>
                n.ElementId == cls.ElementId && !string.IsNullOrEmpty(n.SameElementMasterySkillId));
            Assert.Equal(1, masteryPoints);

            var nodes = NodesOf(data, cls.Id);
            int fullPathCost = 0;
            foreach (int grade in ChoiceGrades())
            {
                var costs = nodes.Where(n => n.RequiredLevel == grade).Select(n => n.PointCost).Distinct().ToArray();
                fullPathCost += Assert.Single(costs); // both branches of a Grau cost the same
            }

            Assert.Equal(gradePoints + masteryPoints, fullPathCost);
        }
    }

    [Fact]
    public void EveryModifierTargetsSkillsItsPathCanHoldBeforeIt_AndOnlyModifiersHaveTargets()
    {
        var data = SeedData.Value;
        var catalog = SkillEffectCatalog.Build(data, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        int modifiers = 0;
        foreach (var node in data.SkillTreeNodes.Values)
        {
            var skill = data.Skills[node.SkillId];
            if (skill.SkillKind == SkillEffectCatalog.ActiveKind)
                continue;

            Assert.True(catalog.TryGetPassive(skill.Id, out var effect), skill.Id);
            if (skill.SkillKind == SkillEffectCatalog.PassiveKind)
            {
                Assert.False(effect.IsModifier, $"{skill.Id} is a passive and must be global.");
                continue;
            }

            modifiers++;
            Assert.NotEmpty(effect.TargetSkillIds);
            foreach (string target in effect.TargetSkillIds)
            {
                var targetNode = data.SkillTreeNodes.Values.SingleOrDefault(n => n.ClassId == node.ClassId && n.SkillId == target);
                Assert.True(targetNode is not null, $"{skill.Id} targets {target}, which is not on the {node.ClassId} tree.");
                Assert.True(targetNode!.RequiredLevel < node.RequiredLevel,
                    $"{skill.Id} (Grau {node.RequiredLevel}) targets {target} (Grau {targetNode.RequiredLevel}), not yet reachable.");
                Assert.Equal(SkillEffectCatalog.ActiveKind, data.Skills[target].SkillKind);
            }
        }

        // V61: Grau 6 and Grau 10 are modifier pairs on every path.
        Assert.Equal(data.Classes.Count * 4, modifiers);
    }

    [Fact]
    public void TreeSkillNamesAreUniqueAndFreeOfForbiddenWords()
    {
        var data = SeedData.Value;
        var names = data.Skills.Values.Select(s => s.DisplayName).ToArray();
        var duplicates = names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        Assert.True(duplicates.Length == 0, "Duplicate skill names: " + string.Join(", ", duplicates));

        var rules = ContentValidationTests.LoadForbiddenWords(Path.Combine(ContentTestSupport.FindRepoRoot(), "docs", "GDD_DICIONARIO.md"));
        Assert.NotEmpty(rules);
        foreach (var node in data.SkillTreeNodes.Values)
        {
            var skill = data.Skills[node.SkillId];
            foreach (var rule in rules)
            {
                Assert.False(ContentValidationTests.ContainsForbiddenTerm(skill.DisplayName, rule), $"{skill.Id}: '{rule.Term}' in its name.");
                Assert.False(ContentValidationTests.ContainsForbiddenTerm(skill.Description, rule), $"{skill.Id}: '{rule.Term}' in its description.");
            }
        }
    }

    [Fact]
    public void EveryPathTree_ScrollsToItsLastGrau_AtFullCardSize()
    {
        var data = SeedData.Value;
        var layout = SkillTreeScreenLayout.For(new UiViewport(1280f, 720f));
        foreach (var cls in data.Classes.Values)
        {
            int tiers = NodesOf(data, cls.Id).Select(n => n.RequiredLevel).Distinct().Count();
            Assert.True(tiers > SkillTreeScreenLayout.VisibleTiers, $"{cls.Id}: the V61 tree has more rows than the viewport.");

            int last = SkillTreeScreenLayout.MaxFirstTier(tiers);
            Assert.True(layout.IsTierFullyVisible(tiers - 1, last), $"{cls.Id}: the Grau 14 row cannot be scrolled into view.");
            Assert.True(layout.IsTierFullyVisible(0, 0f), $"{cls.Id}: the root row is not visible at the top.");
        }
    }

    private static bool HasBonus(PassiveSkillEffect e) =>
        e.DamageMult > 1f || e.AreaMult > 1f || e.RangeMult > 1f || e.DurationMult > 1f || e.ShieldMult > 1f ||
        e.SapCostMult < 1f || e.CooldownMult < 1f || e.BonusDashRangeMeters > 0f || e.BonusStealthCritMult > 0f;

    private static bool HasPenalty(PassiveSkillEffect e) =>
        e.DamageMult < 1f || e.AreaMult < 1f || e.RangeMult < 1f || e.DurationMult < 1f || e.ShieldMult < 1f ||
        e.SapCostMult > 1f || e.CooldownMult > 1f;
}
