using System.Globalization;
using Content.Client.Eui;
using Content.Shared.CMU14.Expeditions;
using Content.Shared.Eui;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Expeditions;

public sealed partial class CMUXenoPanelEui : BaseEui
{
    private CMUXenoPanelWindow? _window;
    private CMUXenoPanelState _state = new();
    private NetEntity? _member;
    private int _confirm;
    private readonly string[] _layouts = ["Auto", "Pinwheel", "Switchback", "Bastion"];

    public override void Opened()
    {
        var w = _window = new CMUXenoPanelWindow();
        w.OnClose += () => SendMessage(new CloseEuiMessage());
        w.Here.OnToggled += _ => Fields();
        Fields();
        w.Pack.OnItemSelected += args =>
        {
            if (args.Id >= 0 && args.Id < _state.Packs.Count)
                SendMessage(new CMUXenoPanelMessage { Order = CMUXenoOrder.Select, Pack = _state.Packs[args.Id].Number });
        };
        w.Caste.OnItemSelected += args => w.Caste.SelectId(args.Id);
        for (var i = 0; i < _layouts.Length; i++) w.LayoutChoice.AddItem(_layouts[i], i);
        w.LayoutChoice.SelectId(0);
        w.LayoutChoice.OnItemSelected += args => w.LayoutChoice.SelectId(args.Id);
        w.Member.OnItemSelected += args => Show(args.Id);
        void Bind(Button b, CMUXenoOrder order) => b.OnPressed += _ => Send(order);
        Bind(w.Refresh, CMUXenoOrder.Refresh);
        Bind(w.Deploy, CMUXenoOrder.Deploy);
        Bind(w.Reinforce, CMUXenoOrder.Reinforce);
        Bind(w.Rally, CMUXenoOrder.Rally);
        Bind(w.Assault, CMUXenoOrder.Assault);
        Bind(w.Guard, CMUXenoOrder.Guard);
        Bind(w.Fortify, CMUXenoOrder.Fortify);
        Bind(w.ReleaseOrder, CMUXenoOrder.Release);
        Bind(w.Dismiss, CMUXenoOrder.Dismiss);
        w.OpenCentered();
        Poll();
    }

    private void Fields()
    {
        if (_window is {} w) w.X.Editable = w.Y.Editable = w.Map.Editable = !w.Here.Pressed;
    }

    private void Send(CMUXenoOrder order)
    {
        if (_window is not {} w || _state.Castes.Count == 0) return;
        if (order == CMUXenoOrder.Dismiss && _confirm != _state.Selected)
        {
            _confirm = _state.Selected;
            w.Dismiss.Text = Loc.GetString("cmu-xeno-confirm");
            Timer.Spawn(TimeSpan.FromSeconds(4), CancelDismiss);
            return;
        }
        if (order != CMUXenoOrder.Refresh) CancelDismiss();
        var msg = new CMUXenoPanelMessage { Order = order, Pack = _state.Selected,
            Here = w.Here.Pressed, Caste = _state.Castes[w.Caste.SelectedId], Layout = _layouts[w.LayoutChoice.SelectedId] };
        if (order is CMUXenoOrder.Deploy or CMUXenoOrder.Reinforce &&
            (!int.TryParse(w.Count.Text, out msg.Count) || msg.Count is < 1 or > 30) ||
            !msg.Here && order is not (CMUXenoOrder.Refresh or CMUXenoOrder.Dismiss or CMUXenoOrder.Release) &&
            (!int.TryParse(w.Map.Text, out msg.Map) ||
             !float.TryParse(w.X.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out msg.X) ||
             !float.TryParse(w.Y.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out msg.Y)))
        {
            w.Status.SetMessage(Loc.GetString("cmu-xeno-invalid"));
            return;
        }
        SendMessage(msg);
    }

    private void CancelDismiss()
    {
        _confirm = 0;
        if (_window is {} w) w.Dismiss.Text = Loc.GetString("cmu-xeno-dismiss");
    }

    public override void HandleState(EuiStateBase state)
    {
        if (_window is not {} w || state is not CMUXenoPanelState panel) return;
        if (_state.Selected != panel.Selected) CancelDismiss();
        if (_state.Castes.Count == 0 && panel.Castes.Count > 0)
        {
            for (var i = 0; i < panel.Castes.Count; i++) w.Caste.AddItem(panel.Castes[i], i);
            w.Caste.SelectId(0);
        }
        _state = panel;
        w.Hive.SetMessage(FormattedMessage.FromUnformatted(panel.Hive));
        w.Status.SetMessage(FormattedMessage.FromUnformatted(panel.Status));
        w.Overview.SetMessage(FormattedMessage.FromUnformatted(panel.Summary));
        w.Pack.Clear();
        for (var i = 0; i < panel.Packs.Count; i++)
        {
            w.Pack.AddItem(panel.Packs[i].Label, i);
            if (panel.Packs[i].Number == panel.Selected) w.Pack.SelectId(i);
        }
        foreach (var button in new[] { w.Reinforce, w.Rally, w.Assault, w.Guard, w.Fortify, w.ReleaseOrder, w.Dismiss })
            button.Disabled = panel.Selected == 0;
        w.Member.Clear();
        for (var i = 0; i < panel.Members.Count; i++) w.Member.AddItem(panel.Members[i].Name, i);
        Show(Math.Max(0, panel.Members.FindIndex(m => m.Entity == _member)));
    }

    private void Show(int index)
    {
        if (_window is not {} w) return;
        if (index < 0 || index >= _state.Members.Count)
        {
            w.Diagram.SetMembers([], null);
            w.Activity.SetMessage(Loc.GetString("cmu-xeno-none"));
            w.Detail.SetMessage("");
            return;
        }
        var member = _state.Members[index];
        _member = member.Entity;
        w.Member.SelectId(index);
        w.Activity.SetMessage(FormattedMessage.FromUnformatted(member.Summary));
        w.Detail.SetMessage(FormattedMessage.FromUnformatted(member.Detail));
        w.Diagram.SetMembers(_state.Members, member);
    }

    private void Poll() => Timer.Spawn(TimeSpan.FromSeconds(1), () =>
    {
        if (_window == null) return;
        if (_window.Live.Pressed) Send(CMUXenoOrder.Refresh);
        Poll();
    });

    public override void Closed()
    {
        _window?.Release();
        _window = null;
    }
}
