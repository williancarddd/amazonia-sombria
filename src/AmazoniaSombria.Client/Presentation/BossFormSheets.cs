using AmazoniaSombria.Client.Animation;

namespace AmazoniaSombria.Client.Presentation;

/// <summary>Which spritesheet of a boss that changes body is being drawn (V106).</summary>
public enum BossBodySheet
{
    /// <summary>The catalogued sheet: the shapeless mass, the metamorphoses and the form break.</summary>
    Mass,

    /// <summary>The 2A forms of fear, with clips prefixed by the form id (<c>jaguar_shadow_idle</c>).</summary>
    Forms,

    /// <summary>The shell opening on the way to the true form.</summary>
    Transition,

    /// <summary>The 2B true form, the light core.</summary>
    Core,
}

/// <summary>One clip of one body sheet, played start to finish between two bodies of a boss.</summary>
public readonly record struct BossBodyClip(BossBodySheet Sheet, string Clip);

/// <summary>The four spritesheets of a boss that changes body (<c>behavior_json.sprite_sheets</c>, V106).</summary>
public sealed class BossFormSheets
{
    private readonly SpriteSheet[] _sheets;

    public BossFormSheets(SpriteSheet mass, SpriteSheet forms, SpriteSheet transition, SpriteSheet core)
    {
        _sheets = [
            mass ?? throw new ArgumentNullException(nameof(mass)),
            forms ?? throw new ArgumentNullException(nameof(forms)),
            transition ?? throw new ArgumentNullException(nameof(transition)),
            core ?? throw new ArgumentNullException(nameof(core)),
        ];
    }

    public SpriteSheet Get(BossBodySheet sheet) => _sheets[(int)sheet];

    /// <summary>Clip played when a form appears out of the mass.</summary>
    public static string MorphClip(string form) => form + "_morph";

    /// <summary>Clip of a form for an engine animation (<c>idle</c>, <c>patrol</c>, <c>attack</c>).</summary>
    public static string FormClip(string form, string baseName) => form + "_" + baseName;

    /// <summary>Clip that breaks a form back into the mass.</summary>
    public const string FormBreakClip = "form_break";

    /// <summary>Clip of the shell opening.</summary>
    public const string TransitionClip = "transition";
}
