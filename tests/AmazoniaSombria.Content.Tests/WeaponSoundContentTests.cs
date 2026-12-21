using AmazoniaSombria.Client.Audio;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// V42: each weapon's sounds live in its items.effect_json "sfx" block. Every weapon must have one (a melee swing or a
/// ranged launch), and every cue must exist in SoundCatalog, or the weapon is silent in game.
/// </summary>
public sealed class WeaponSoundContentTests
{
    private static readonly HashSet<string> CatalogCues =
        SoundCatalog.Sfx.Concat(SoundCatalog.Ambience).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void EveryWeapon_DeclaresSoundsWithCataloguedCues()
    {
        string root = ContentTestSupport.FindRepoRoot();
        using var conn = ContentTestSupport.OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, effect_json, combat_range FROM items WHERE equipment_slot = 'weapon';";

        int weapons = 0;
        var profiles = new HashSet<string>(StringComparer.Ordinal);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            weapons++;
            string id = reader.GetString(0);
            string effectJson = reader.GetString(1);
            string range = reader.IsDBNull(2) ? "melee" : reader.GetString(2);

            Assert.True(WeaponSoundBook.TryParse(effectJson, out string? profile, out var sounds),
                $"Weapon '{id}' has no \"sfx\" block in effect_json.");
            Assert.True(profiles.Add(profile!), $"Weapon '{id}' repeats vfx profile '{profile}'.");

            if (range == "ranged")
                Assert.True(sounds!.Launch.Count > 0, $"Ranged weapon '{id}' has no sfx.launch layer.");
            else
                Assert.True(sounds!.Swing.Count > 0, $"Melee weapon '{id}' has no sfx.swing layer.");

            foreach (var layer in sounds.Swing.Concat(sounds.Launch).Concat(sounds.HitTarget).Concat(sounds.HitObstacle).Concat(sounds.Expire))
            {
                Assert.True(CatalogCues.Contains(layer.Cue), $"Weapon '{id}' uses cue '{layer.Cue}', which SoundCatalog does not have.");
                Assert.InRange(layer.Volume, 0f, 1.5f);
                Assert.InRange(layer.Pitch, -1f, 1f);
                Assert.InRange(layer.MinVariation, 0, 3);
            }
        }

        Assert.True(weapons > 0);
    }
}
