using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.Scenes.MainMenu;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>Asset scope cache (R6-16), the backdrop veil rebalance (R6-09) and weapon sound parsing (V42).</summary>
public sealed class AssetAndAudioTests
{
    [Fact]
    public void AssetScope_GetOrCreate_LoadsOncePerKeyAndDisposesOnce()
    {
        var scope = new AssetScope("Test");
        int created = 0;

        var first = scope.GetOrCreate("texture:x", () => { created++; return new Probe(); });
        var second = scope.GetOrCreate("texture:x", () => { created++; return new Probe(); });
        var other = scope.GetOrCreate("texture:y", () => { created++; return new Probe(); });

        Assert.Same(first, second);
        Assert.NotSame(first, other);
        Assert.Equal(2, created);

        scope.Dispose();
        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(1, other.DisposeCount);
    }

    [Fact]
    public void AssetScope_Release_EvictsFromTheCache()
    {
        using var scope = new AssetScope("Test");
        var first = scope.GetOrCreate("k", () => new Probe());

        scope.Release(first);
        var reloaded = scope.GetOrCreate("k", () => new Probe());

        Assert.Equal(1, first.DisposeCount);
        Assert.NotSame(first, reloaded);
    }

    [Theory]
    [InlineData(150, 0.10f)]
    [InlineData(182, 0.16f)]
    [InlineData(3, 0.78f)]
    public void Veil_UnderAlphaBlend_MatchesTheApprovedDoubleAppliedLook(int channel, float strength)
    {
        // Before R6-09 the premultiplied glow (texel rgb = alpha = a) was tinted by Color * k and blended
        // NonPremultiplied: out = (texel*tint).rgb * (texel*tint).a + dst * (1 - (texel*tint).a).
        var oldTint = new Color(channel, channel, channel) * strength;
        var veil = PaintedBackdrop.Veil(new Color(channel, channel, channel), strength);
        foreach (float a in new[] { 0.25f, 0.5f, 1f })
        {
            foreach (float dst in new[] { 0f, 120f, 255f })
            {
                float oldSrcA = a * oldTint.A / 255f;
                float oldOut = a * oldTint.R * oldSrcA + dst * (1f - oldSrcA);

                // AlphaBlend with premultiplied source: out = src.rgb + dst * (1 - src.a).
                float newSrcA = a * veil.A / 255f;
                float newOut = a * veil.R + dst * (1f - newSrcA);

                Assert.True(MathF.Abs(oldOut - newOut) <= 1.5f, $"a={a} dst={dst}: {oldOut:F2} vs {newOut:F2}");
            }
        }
    }

    [Fact]
    public void WeaponSounds_ParseLayersFromEffectJson()
    {
        const string json = """
            {"vfx_profile":"bone_claws","hit_weight":"light","sfx":{"swing":[
              {"cue":"combat.melee.slash","volume":0.72,"pitch":0.24},
              {"cue":"combat.melee.slash","volume":0.52,"pitch":0.34,"min_variation":2,"forward_m":1.4}]}}
            """;

        Assert.True(WeaponSoundBook.TryParse(json, out var profile, out var sounds));
        Assert.Equal("bone_claws", profile);
        Assert.Equal(2, sounds!.Swing.Count);
        Assert.Equal(new WeaponSoundLayer("combat.melee.slash", 0.52f, 0.34f, 2, 1.4f), sounds.Swing[1]);
        Assert.Empty(sounds.Launch);
    }

    [Fact]
    public void WeaponSounds_NoSfxBlock_IsNotAProfile()
    {
        Assert.False(WeaponSoundBook.TryParse("""{"vfx_profile":"heavy_club"}""", out _, out _));
        Assert.False(WeaponSoundBook.TryParse("""{"heal":10}""", out _, out _));
    }

    [Fact]
    public void WeaponSounds_MalformedLayer_Throws()
    {
        Assert.Throws<System.Text.Json.JsonException>(() =>
            WeaponSoundBook.TryParse("""{"vfx_profile":"x","sfx":{"swing":[{"volume":1}]}}""", out _, out _));
        Assert.Throws<System.Text.Json.JsonException>(() =>
            WeaponSoundBook.TryParse("""{"vfx_profile":"x","sfx":{"swing":[{"cue":"a","pitch":"high"}]}}""", out _, out _));
    }

    private sealed class Probe : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }
}
