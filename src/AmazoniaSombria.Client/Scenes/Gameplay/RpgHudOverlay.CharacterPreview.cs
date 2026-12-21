using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// Bornal character stage: the protagonist paper doll (ADR 0001) drawn large on the left of the Bornal, wearing
/// exactly what is equipped, so equipping from the grid (or clicking a worn piece to store it) changes it on the
/// spot. The player turns it by dragging across the stage, with the two arrow buttons or with the rotate keys
/// (45° per step, one sprite direction).
/// </summary>
public sealed partial class RpgHudOverlay
{
    /// <summary>On-screen pixels per sprite pixel: the 128 px cell becomes 320 px, the 1.75 m body ≈ 280 px.</summary>
    private const float PreviewScale = 2.5f;
    /// <summary>Feet line above the stage bottom, leaving room for the arrow buttons and the hint.</summary>
    private const int PreviewFeetInset = 52;
    /// <summary>One sprite direction per arrow click or rotate key.</summary>
    private const float PreviewStepRadians = MathHelper.PiOver4;

    private ActorView? _characterPreview;
    private Matrix _uiTransform = Matrix.Identity;
    private bool _previewDragging;
    private int _previewDragStartX;
    private float _previewDragStartYaw;

    /// <summary>
    /// Facing of the Bornal character preview, in the actor yaw convention (0 = facing the camera, +π/2 = facing
    /// screen right). GameplayScene feeds it to the preview <see cref="ActorView"/> every frame the Bornal is open.
    /// </summary>
    public float CharacterPreviewYaw { get; private set; }

    /// <summary>
    /// Drag across the stage turns the character continuously; the arrows and rotate keys step one direction (45°).
    /// Returns true when the turntable consumed the input, so it never also triggers a grid action.
    /// </summary>
    private bool HandleCharacterPreviewInput(BagScreenLayout bag, Point mouse, in InputFrame input)
    {
        var stage = bag.Stage;
        if (_previewDragging)
        {
            if (!input.IsHeld(GameAction.UiClick))
            {
                _previewDragging = false;
                return false;
            }

            // A full turn per stage width dragged.
            CharacterPreviewYaw = MathHelper.WrapAngle(_previewDragStartYaw + (mouse.X - _previewDragStartX) * (MathHelper.TwoPi / stage.Width));
            return true;
        }

        if (input.IsPressed(GameAction.RotatePreviewLeft))
        {
            StepCharacterPreview(-1);
            return true;
        }
        if (input.IsPressed(GameAction.RotatePreviewRight))
        {
            StepCharacterPreview(+1);
            return true;
        }

        if (!input.IsPressed(GameAction.UiClick))
            return false;

        if (bag.StageArrow(-1).Contains(mouse))
        {
            StepCharacterPreview(-1);
            return true;
        }
        if (bag.StageArrow(+1).Contains(mouse))
        {
            StepCharacterPreview(+1);
            return true;
        }
        if (stage.Contains(mouse))
        {
            _previewDragging = true;
            _previewDragStartX = mouse.X;
            _previewDragStartYaw = CharacterPreviewYaw;
            return true;
        }

        return false;
    }

    /// <summary>Snaps to the nearest sprite direction, then turns one more toward screen right (+1) or left (−1).</summary>
    private void StepCharacterPreview(int direction)
    {
        float snapped = MathF.Round(CharacterPreviewYaw / PreviewStepRadians) * PreviewStepRadians;
        CharacterPreviewYaw = MathHelper.WrapAngle(snapped + direction * PreviewStepRadians);
        _events.Publish(new UiFeedback(UiSound.Click));
    }

    private void DrawCharacterPreview(SpriteBatch sb, BagScreenLayout bag, Point virtualCursor)
    {
        var stage = bag.Stage;
        bool hovered = _previewDragging || stage.Contains(virtualCursor);
        _ui.DrawSlotFrame(sb, stage, selected: hovered, new Color(92, 108, 86, 200), recessed: true);

        var feet = new Vector2(stage.Center.X, stage.Bottom - PreviewFeetInset);

        // Warm backlight behind the body and a contact shadow under the feet.
        sb.Draw(_ui.Glow, new Rectangle((int)feet.X - 150, (int)feet.Y - 290, 300, 300), AmazoniaUiTheme.AmberBright * 0.12f);
        sb.Draw(_ui.Glow, new Rectangle((int)feet.X - 72, (int)feet.Y - 14, 144, 28), Color.Black * 0.70f);

        if (_characterPreview is { VisibleLayers.Count: > 0 } view)
        {
            // Point sampling keeps the pre-rendered pixels crisp, as on the title screen.
            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, _uiTransform);

            var effects = view.FlipX ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            var layers = view.VisibleLayers;
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i];
                var src = layer.SourceRectangle;
                // Feet anchor at the cell's bottom centre minus ground_offset_px (ADR 0001 §5.2), same for every layer.
                var pos = feet - new Vector2(src.Width * PreviewScale * 0.5f, (src.Height - layer.GroundOffsetPixels) * PreviewScale);
                sb.Draw(layer.Texture, pos, src, Color.White, 0f, Vector2.Zero, PreviewScale, effects, 0f);
            }

            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, _uiTransform);
        }

        DrawPreviewArrow(sb, bag.StageArrow(-1), -1, virtualCursor);
        DrawPreviewArrow(sb, bag.StageArrow(+1), +1, virtualCursor);

        string hint = _keys.Hint("ui.bag.rotate_hint", GameAction.RotatePreviewLeft, GameAction.RotatePreviewRight);
        DrawStageHint(sb, stage, hint, 0.40f);
    }

    /// <summary>Turntable hint centred between the two rotate arrows, shrunk to fit.</summary>
    private void DrawStageHint(SpriteBatch sb, Rectangle stage, string hint, float preferredScale)
    {
        float hintScale = _layout.FitScale(hint, preferredScale, PreviewStageLayout.HintRoom(stage));
        var hm = _font.Measure(hint, hintScale);
        float arrowMidY = stage.Bottom - PreviewStageLayout.ArrowInset - PreviewStageLayout.ArrowHeight * 0.5f;
        _font.Draw(sb, hint, new Vector2(stage.Center.X - hm.X * 0.5f, arrowMidY - hm.Y * 0.5f), AmazoniaUiTheme.TextSubtle, hintScale);
    }

    private void DrawPreviewArrow(SpriteBatch sb, Rectangle rect, int direction, Point virtualCursor)
    {
        bool hovered = rect.Contains(virtualCursor);
        _ui.DrawButtonFrame(sb, rect, hovered);

        var c = new Vector2(rect.Center.X, rect.Center.Y);
        float tip = 5f * direction;
        Color color = hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet;
        _ui.DrawLine(sb, new Vector2(c.X - tip, c.Y - 6f), new Vector2(c.X + tip, c.Y), 2f, color);
        _ui.DrawLine(sb, new Vector2(c.X + tip, c.Y), new Vector2(c.X - tip, c.Y + 6f), 2f, color);
    }
}
