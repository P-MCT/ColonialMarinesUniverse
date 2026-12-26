using System.Linq;
using Content.Server._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Xenomorphs.Packs;

public sealed partial class CMUXenoPackSystem : EntitySystem
{
    [Dependency] private MapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoHiveSystem _hives = default!;
    [Dependency] private CMDistressSignalRuleSystem _distress = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedXenoWeedsSystem _mats = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _clock = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeXenoPanel();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateAdminPacks(_clock.CurTime);
    }

    private const CollisionGroup Solid = CollisionGroup.Impassable | CollisionGroup.LowImpassable |
                                         CollisionGroup.MidImpassable | CollisionGroup.HighImpassable;
    private static readonly Vector2i[] Steps = [new(1,0), new(0,1), new(-1,0), new(0,-1)];
    private static EntityCoordinates Cell(EntityUid grid, Vector2i p) => new(grid, p.X + .5f, p.Y + .5f);
    private Vector2i PositionOf(EntityUid id) => _transform.GetMoverCoordinates(id).Position.Floored();

    private List<Vector2i> BroodRoute(EntityUid grid, Vector2i origin, Vector2i goal,
        HashSet<Vector2i>? costly, CMUPackTerrainComponent nav)
    {
        if (nav.Ground.Count == 0) return new();
        if (!nav.Ground.Contains(origin)) origin = nav.Ground.MinBy(p => (p-origin).LengthSquared);
        if (!nav.Ground.Contains(goal)) goal = nav.Ground.MinBy(p => (p-goal).LengthSquared);
        var blocked = new HashSet<Vector2i>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var queue = new PriorityQueue<Vector2i,int>();
            var cost = new Dictionary<Vector2i,int> { [origin] = 0 };
            var prev = new Dictionary<Vector2i,Vector2i>();
            queue.Enqueue(origin,0);
            while (queue.TryDequeue(out var p,out _))
            {
                if (p == goal) break;
                foreach (var step in Steps)
                {
                    var q = p+step;
                    if (!nav.Ground.Contains(q) || nav.Built.Contains(q) && !nav.Gates.ContainsKey(q) || blocked.Contains(q)) continue;
                    var next = cost[p] + (costly?.Contains(q) == true ? 6 : 1);
                    if (cost.TryGetValue(q,out var old) && old <= next) continue;
                    prev[q] = p;
                    cost[q] = next;
                    queue.Enqueue(q,next + Math.Abs(goal.X-q.X) + Math.Abs(goal.Y-q.Y));
                }
            }
            if (!cost.ContainsKey(goal)) break;
            var path = new List<Vector2i>{ goal };
            while (prev.TryGetValue(path[^1],out var parent)) path.Add(parent);
            var retry = false;
            foreach (var p in path)
                if (p != origin && !nav.Gates.ContainsKey(p) && _turf.IsTileBlocked(grid,p,Solid, minIntersectionArea:.001f))
                    retry |= blocked.Add(p);
            if (retry) continue;
            path.Reverse();
            return path;
        }
        return new();
    }

    // Sample along connected floor rather than through rock. Each successive
    // foreman takes the most distant still-unserved part of the floor.
    private static IEnumerable<(Vector2i Tile,int Distance)> Reach(HashSet<Vector2i> floor,
        Vector2i start, int limit)
    {
        var queue = new Queue<(Vector2i Tile,int Distance)>();
        var seen = new HashSet<Vector2i> { start };
        queue.Enqueue((start,0));
        while (queue.TryDequeue(out var item))
        {
            yield return item;
            if (item.Distance >= limit) continue;
            foreach (var d in Steps)
                if (floor.Contains(item.Tile+d) && seen.Add(item.Tile+d))
                    queue.Enqueue((item.Tile+d,item.Distance+1));
        }
    }
}
