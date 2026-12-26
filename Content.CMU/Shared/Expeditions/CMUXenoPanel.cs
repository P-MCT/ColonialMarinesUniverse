using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Expeditions;

[Serializable, NetSerializable]
public enum CMUXenoOrder : byte
{
    Refresh, Select, Deploy, Reinforce, Rally, Assault, Guard, Fortify, Release, Dismiss,
}

[Serializable, NetSerializable]
public sealed class CMUXenoPanelMessage : EuiMessageBase
{
    public CMUXenoOrder Order;
    public int Pack;
    public int Count;
    public string Caste = "";
    public string Layout = "";
    public bool Here = true;
    public int Map;
    public float X;
    public float Y;
}

[Serializable, NetSerializable]
public sealed record CMUXenoPackLabel(int Number, string Label);

[Serializable, NetSerializable]
public sealed class CMUXenoPanelState : EuiStateBase
{
    public int Selected;
    public string Status = "";
    public string Summary = "";
    public string Hive = "";
    public List<string> Castes = new();
    public List<CMUXenoPackLabel> Packs = new();
    public List<CMUSquadMemberView> Members = new();
}
