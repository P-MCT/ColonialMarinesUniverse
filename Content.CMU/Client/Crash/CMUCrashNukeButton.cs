using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CMU14.Crash;

/// <summary>
///     A painted metal button that lets some of the rusted case show through.
/// </summary>
public sealed class CMUCrashNukeButton : Button
{
    private static readonly Color Edge = Color.FromHex("#0C0D0A");
    private static readonly Color HoverEdge = Color.FromHex("#C9C3A4");
    private static readonly Color Text = Color.FromHex("#F3EEDA");
    private static readonly Color DisabledText = Color.FromHex("#A09C8C");

    private Color _face = Color.FromHex("#12130EC4");

    /// <summary>The paint on the button itself.</summary>
    public Color Face
    {
        get => _face;
        set
        {
            _face = value;
            DrawModeChanged();
        }
    }

    public CMUCrashNukeButton()
    {
        TextAlign = Label.AlignMode.Center;
        // The stylesheet tints every button, which would dull the paint.
        ModulateSelfOverride = Color.White;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();

        var face = DrawMode switch
        {
            DrawModeEnum.Hover => Color.InterpolateBetween(Face, Color.White, 0.15f),
            DrawModeEnum.Pressed => Color.InterpolateBetween(Face, Color.Black, 0.35f),
            DrawModeEnum.Disabled => Color.InterpolateBetween(Face, Color.Black, 0.45f),
            _ => Face,
        };
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = face,
            BorderColor = DrawMode == DrawModeEnum.Hover ? HoverEdge : Edge,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 4,
            ContentMarginRightOverride = 4,
        };

        // The base constructor gets here before the label exists.
        if (Label != null)
            Label.FontColorOverride = Disabled ? DisabledText : Text;
    }
}
