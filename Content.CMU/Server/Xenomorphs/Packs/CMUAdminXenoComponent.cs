using Content.Shared.CMU14.Expeditions;

namespace Content.Server.CMU14.Xenomorphs.Packs;

// Pack identity survives the loss of any member, including the first spawn.
[RegisterComponent]
public sealed partial class CMUAdminXenoComponent : Component
{
    public AdminXenoPack Pack = default!;
    public bool Arrived;
}

public sealed class AdminXenoPack(int number, EntityUid grid, EntityUid hive)
{
    public readonly int Number = number;
    public readonly EntityUid Grid = grid;
    public readonly EntityUid Hive = hive;
    public CMUXenoOrder Order = CMUXenoOrder.Release;
    public Vector2i Goal;
    public CMUPackTerrainComponent? Site;
    public TimeSpan NextSurvey;
}
