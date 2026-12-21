using System.Globalization;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>
/// Floating combat text (P45): damage, critical, heal and recovery numbers rising over the world. Spawned by
/// <see cref="FeedbackDirector"/> from domain events, drawn in the UI pass by the world overlay. Pure CPU apart from
/// <see cref="Draw"/>, so stacking is testable headless.
/// </summary>
/// <remarks>
/// Numbers landing on the same target within <see cref="StackWindowSeconds"/> fan out sideways and upward instead of
/// covering each other (R8-19): a line strike and its conduction on one enemy read as two hits. A text that follows
/// the player says so explicitly instead of hiding behind a <c>Vector3.Zero</c> sentinel.
/// </remarks>
public sealed class FloatingCombatText
{
    public const float StackWindowSeconds = 0.25f;
    public const float StackLateralStepMeters = 0.34f;
    public const float StackVerticalStepMeters = 0.30f;

    private const float NumberHeightMeters = 1.65f;
    private const float PlayerTextHeightMeters = 1.9f;
    private const float ActorRegenHeightMeters = 2.5f;
    private const float RegenSideMeters = 0.28f;
    private const float RegenScale = 0.46f;
    private const float RegenDurationSeconds = 0.9f;
    private const float RiseMetersPerSecond = 1.25f;
    private const int Capacity = 48;

    private static readonly Color PlayerHurtColor = new(242, 86, 86);
    private static readonly Color ShadowColor = new(4, 6, 5);

    private struct Entry
    {
        public Vector3 WorldPos;
        public string Text;
        public Color Color;
        public float Scale;
        public float Age;
        public float Duration;
        public float Rise;
        public bool FollowsPlayer;
        public Vector3 FollowOffset;
        public bool HasTarget;
        public ActorId Target;
    }

    private readonly List<Entry> _entries = new(Capacity);

    public int Count => _entries.Count;

    /// <summary>World position of entry <paramref name="index"/> (oldest first), for tests and diagnostics.</summary>
    public Vector3 PositionAt(int index) => _entries[index].WorldPos + Vector3.Up * _entries[index].Rise;

    public string TextAt(int index) => _entries[index].Text;

    /// <summary>
    /// A damage number over <paramref name="target"/>; red when the player is the one hurt. A hit that hurt at all
    /// shows at least 1, never a "0" (a fully absorbed hit shows no number, see <see cref="CombatFeel.HurtsTarget"/>).
    /// </summary>
    public void SpawnDamage(ActorId target, Vector3 hitPoint, float amount, bool critical, bool targetIsPlayer)
    {
        int rounded = amount > 0f ? Math.Max(1, (int)MathF.Round(amount)) : 0;
        string text = critical
            ? rounded.ToString(CultureInfo.InvariantCulture) + "!"
            : rounded.ToString(CultureInfo.InvariantCulture);
        Color color = targetIsPlayer ? PlayerHurtColor : critical ? AmazoniaUiTheme.AmberBright : Color.White;

        Vector3 pos = hitPoint + Vector3.Up * NumberHeightMeters + StackOffset(target);
        Add(new Entry
        {
            WorldPos = pos,
            Text = text,
            Color = color,
            Scale = critical ? 0.78f : 0.58f,
            Duration = critical ? 1.05f : 0.85f,
            HasTarget = true,
            Target = target,
        });
    }

    /// <summary>A text over the player's head that follows them as it rises (e.g. a consumable's heal).</summary>
    public void SpawnOverPlayer(string text, Color color, float scale = 0.58f, float duration = 1.0f) =>
        Add(new Entry { Text = text, Color = color, Scale = scale, Duration = duration, FollowsPlayer = true });

    /// <summary>
    /// A "+N" recovery number above an avatar: Vitalidade to the left, Seiva to the right, so both read at once. Over
    /// the player it follows them; over anyone else it rises from where they stood.
    /// </summary>
    public void SpawnRegen(Vector3 actorPosition, bool actorIsPlayer, RegenResource resource, int amount, Color color)
    {
        var side = Vector3.Right * (resource == RegenResource.Health ? -RegenSideMeters : RegenSideMeters);
        float height = actorIsPlayer ? PlayerTextHeightMeters : ActorRegenHeightMeters;
        Add(new Entry
        {
            WorldPos = actorPosition + Vector3.Up * height + side,
            Text = "+" + amount.ToString(CultureInfo.InvariantCulture),
            Color = color,
            Scale = RegenScale,
            Duration = RegenDurationSeconds,
            FollowsPlayer = actorIsPlayer,
            FollowOffset = side,
        });
    }

    public void Update(float dt, Vector3 playerPosition)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var n = _entries[i];
            if (n.FollowsPlayer)
                n.WorldPos = playerPosition + Vector3.Up * PlayerTextHeightMeters + n.FollowOffset;
            n.Age += dt;
            n.Rise += RiseMetersPerSecond * dt;
            if (n.Age >= n.Duration)
                _entries.RemoveAt(i);
            else
                _entries[i] = n;
        }
    }

    public void Clear() => _entries.Clear();

    public void Draw(SpriteBatch sb, BitmapFont font, TopDownCamera cam, Viewport viewport, DisplayService display)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            var n = _entries[i];
            if (!cam.TryWorldToScreen(n.WorldPos + Vector3.Up * n.Rise, viewport, out var screenPos))
                continue;

            Vector2 uiPos = display.ScreenToVirtual(new Point((int)screenPos.X, (int)screenPos.Y));
            float alpha = Math.Clamp(1f - MathF.Pow(n.Age / n.Duration, 2f), 0f, 1f);
            var size = font.Measure(n.Text, n.Scale);
            var pos = new Vector2(uiPos.X - size.X * 0.5f, uiPos.Y - size.Y * 0.5f);
            font.Draw(sb, n.Text, pos + new Vector2(1.5f, 1.5f), ShadowColor * (alpha * 0.9f), n.Scale);
            font.Draw(sb, n.Text, pos, n.Color * alpha, n.Scale);
        }
    }

    /// <summary>Fans numbers out when several land on the same target in quick succession.</summary>
    private Vector3 StackOffset(ActorId target)
    {
        int recent = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            ref readonly var n = ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_entries)[i];
            if (n.HasTarget && n.Target == target && n.Age < StackWindowSeconds)
                recent++;
        }
        if (recent == 0)
            return Vector3.Zero;

        // 1 → right, 2 → left, 3 → further right…, each one a step higher.
        float side = (recent % 2 == 1 ? 1f : -1f) * StackLateralStepMeters * ((recent + 1) / 2);
        return new Vector3(side, StackVerticalStepMeters * recent, 0f);
    }

    private void Add(Entry entry)
    {
        if (_entries.Count >= Capacity)
            _entries.RemoveAt(0);
        _entries.Add(entry);
    }
}
