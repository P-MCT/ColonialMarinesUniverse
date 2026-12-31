using Content.Shared.CMU14.Crash;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CMU14.Crash;

/// <summary>
///     Shows whether one of the authentication disks is in: outlined in its color while missing, filled with it once inserted.
/// </summary>
public sealed class CMUCrashNukeDiskSlot : PanelContainer
{
    private static readonly Color EmptyFace = Color.FromHex("#12130EC4");
    private static readonly Color EmptyText = Color.FromHex("#F3EEDA");
    private static readonly Color FilledText = Color.FromHex("#111111");

    private readonly Color _color;
    private readonly Label _name = new() { HorizontalAlignment = HAlignment.Center };
    private readonly Label _status = new() { HorizontalAlignment = HAlignment.Center };

    public bool Inserted { get; private set; }

    public CMUCrashNukeDiskSlot(CMUCrashDiskColor color)
    {
        _color = color switch
        {
            CMUCrashDiskColor.Red => Color.FromHex("#FF6050"),
            CMUCrashDiskColor.Green => Color.FromHex("#60E060"),
            _ => Color.FromHex("#6090FF"),
        };
        _name.Text = Loc.GetString($"cmu-crash-disk-color-{color.ToString().ToLowerInvariant()}");
        HorizontalExpand = true;
        MinHeight = 50;
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            Children = { _name, _status },
        });
        SetInserted(false);
    }

    public void SetInserted(bool inserted)
    {
        Inserted = inserted;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = inserted ? _color : EmptyFace,
            BorderColor = _color,
            BorderThickness = new Thickness(2),
        };
        _status.Text = Loc.GetString(inserted ? "cmu-crash-nuke-window-disk-in" : "cmu-crash-nuke-window-disk-out");
        _name.FontColorOverride = _status.FontColorOverride = inserted ? FilledText : EmptyText;
    }
}
