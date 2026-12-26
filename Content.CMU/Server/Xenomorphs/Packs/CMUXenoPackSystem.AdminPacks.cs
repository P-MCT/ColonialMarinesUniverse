using System.Linq;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Shared.CMU14.CharonsCrucible;
using Content.Shared.CMU14.Expeditions;
using Content.Shared.Doors.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Xenomorphs.Packs;

public sealed partial class CMUXenoPackSystem
{
    private bool PackFloor(EntityUid grid, MapGridComponent comp, Vector2i p)
    {
        if (_map.GetTileRef(grid, comp, p).Tile.IsEmpty ||
            _turf.IsTileBlocked(grid, p, Solid, minIntersectionArea: .001f) ||
            TryComp<CMUPackTerrainComponent>(grid, out var cave) && cave.Lava.Contains(p))
            return false;
        foreach (var anchored in _map.GetAnchoredEntities(grid, comp, p))
            if (HasComp<CMULavaComponent>(anchored) || HasComp<DoorComponent>(anchored)) return false;
        return true;
    }

    public int DeployPack(EntityUid grid, Vector2i center, string caste, int count,
        ref AdminXenoPack? pack, int existing = 0)
    {
        if (!PackCastes.Contains(caste) || count is < 1 or > 30 || existing < 0 || existing + count > 30 ||
            !TryComp<MapGridComponent>(grid, out var comp) || !PackFloor(grid, comp, center) ||
            pack != null && (pack.Grid != grid || !HasComp<HiveComponent>(pack.Hive))) return 0;
        var mix = caste switch
        {
            "Mixed" => MixedPack, "Tier 1" => YoungPack, "Builders" => BuilderPack, _ => new[] { caste },
        };
        var used = new HashSet<Vector2i>();
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(_transform.ToMapCoordinates(Cell(grid, center)), 9))
            if (Transform(mob.Owner).GridUid == grid) used.Add(PositionOf(mob.Owner));
        var queue = new Queue<Vector2i>();
        var seen = new HashSet<Vector2i> { center };
        queue.Enqueue(center);
        var placed = 0;
        while (placed < count && queue.TryDequeue(out var p))
        {
            foreach (var d in Steps)
            {
                var q = p + d;
                if ((q - center).LengthSquared <= 49 && seen.Add(q) && PackFloor(grid, comp, q))
                    queue.Enqueue(q);
            }
            if (used.Contains(p)) continue;
            if (pack == null)
            {
                var hive = _distress.TheHive;
                if (!HasComp<HiveComponent>(hive))
                {
                    if (!HasComp<HiveComponent>(_eventHive))
                        _eventHive = _packHives.CreateHive("Event hive", "CMXenoHive");
                    hive = _eventHive;
                }
                pack = new AdminXenoPack(++_nextPack, grid, hive);
            }
            var kind = mix[(existing + placed) % mix.Length];
            var uid = SpawnAtPosition($"CMUXeno{kind}NPC", Cell(grid, p));
            _hives.SetHive(uid, pack.Hive);
            EnsureComp<CMUCasteCoordinationComponent>(uid);
            var march = EnsureComp<CMUXenoMarchComponent>(uid);
            march.Caste = kind;
            march.Builder = kind is "Drone" or "Hivelord";
            march.Wing = !march.Builder && (existing + placed) % 2 == 1;
            march.Job = pack.Order.ToString();
            EnsureComp<CMUAdminXenoComponent>(uid).Pack = pack;
            placed++;
        }
        return placed;
    }

    // This survey is local to one admin order. Never attach a descent network
    // to an ordinary round grid, which would change other AI and round rules.
    private CMUPackTerrainComponent? SurveyPack(AdminXenoPack pack, Vector2i goal, string layout)
    {
        if (layout is not ("Auto" or "Pinwheel" or "Switchback" or "Bastion")) return null;
        var grid = pack.Grid;
        var comp = Comp<MapGridComponent>(grid);
        var site = new CMUPackTerrainComponent
        {
            Start = goal + new Vector2i(0, 1),
            PreferredLayout = layout == "Auto" ? null : layout,
        };
        site.Trail.Add(goal);
        if (TryComp<CMUPackTerrainComponent>(grid, out var cave))
        {
            site.NoResin.UnionWith(cave.Exclusion);
            site.CavernWalls.UnionWith(cave.CavernWalls);
        }
        var todo = new Queue<Vector2i>();
        var seen = new HashSet<Vector2i> { goal };
        todo.Enqueue(goal);
        while (todo.TryDequeue(out var p))
        {
            if (!PackFloor(grid, comp, p))
            {
                foreach (var id in _map.GetAnchoredEntities(grid, comp, p))
                {
                    if (!HasComp<DoorComponent>(id)) continue;
                    foreach (var dir in Steps) site.NoResin.Add(p + dir);
                }
                continue;
            }
            site.Ground.Add(p);
            foreach (var dir in Steps)
            {
                var q = p + dir;
                if ((q - goal).LengthSquared <= 22 * 22 && seen.Add(q)) todo.Enqueue(q);
            }
        }
        PlanCompounds(site);
        return site.Modules.Count > 0 ? site : null;
    }

    public bool OrderPack(AdminXenoPack pack, List<EntityUid> members, CMUXenoOrder order,
        Vector2i goal, string layout)
    {
        var site = order == CMUXenoOrder.Fortify ? SurveyPack(pack, goal, layout) : null;
        if (order == CMUXenoOrder.Fortify && site == null) return false;
        pack.Goal = goal;
        pack.Order = order;
        pack.Site = site;
        pack.NextSurvey = default;
        foreach (var uid in members)
        {
            if (HasComp<ActorComponent>(uid) || !TryComp<CMUAdminXenoComponent>(uid, out var member) ||
                member.Pack != pack) continue;
            member.Arrived = false;
            var march = Comp<CMUXenoMarchComponent>(uid);
            march.Panel = march.Work = null;
            march.Site = null;
            march.Module = null;
            march.Route.Clear();
            march.Detour.Clear();
            march.District = march.Cursor = 0;
            march.NextRoute = march.ReviewModule = march.Check = default;
            march.Job = order.ToString();
            if (Comp<CMURunnerCombatComponent>(uid).Target == null)
                _packSteering.Unregister(uid);
        }
        return true;
    }

    private void UpdateAdminPacks(TimeSpan now)
    {
        if (now < _nextPackTick) return;
        _nextPackTick = now + TimeSpan.FromSeconds(1);
        foreach (var group in ActivePacks())
        {
            var pack = group.Key;
            if (pack.Order == CMUXenoOrder.Release) continue;
            var grid = pack.Grid;
            var site = pack.Site;
            var claimed = new HashSet<ResinModule>();
            var threats = new List<Vector2i>();
            if (site != null)
            {
                ObserveConstruction(grid, site);
                foreach (var marine in _lookup.GetEntitiesInRange<MarineComponent>(
                             _transform.ToMapCoordinates(Cell(grid, pack.Goal)), 34))
                    if (Transform(marine.Owner).GridUid == grid && TryComp<MobStateComponent>(marine.Owner, out var mob) &&
                        mob.CurrentState == MobState.Alive) threats.Add(PositionOf(marine.Owner));
                if (now >= pack.NextSurvey)
                {
                    pack.NextSurvey = now + TimeSpan.FromSeconds(10);
                    ExpandCompounds(site, now, pack.Goal,
                        p => _turf.IsTileBlocked(grid, p, Solid, minIntersectionArea: .001f), p => IsBuildingWall(grid, p));
                }
            }
            var slot = 0;
            foreach (var uid in group)
            {
                if (Transform(uid).GridUid != grid || Comp<MobStateComponent>(uid).CurrentState != MobState.Alive) continue;
                var member = Comp<CMUAdminXenoComponent>(uid);
                var march = Comp<CMUXenoMarchComponent>(uid);
                var here = PositionOf(uid);
                var delta = (here - pack.Goal).LengthSquared;
                if (site != null && march.Builder && site.Ground.Contains(here))
                {
                    march.District = 1;
                    MonitorWorker(grid, site, uid, march, here, threats, now);
                    if (AssignModule(uid, grid, site, march, site.LineCrew[0], threats, pack.Goal, claimed, now)) continue;
                    march.Module = null;
                    march.Panel = march.Work = null;
                    march.Job = "Fortify";
                    march.Route.Clear();
                    continue;
                }

                // Let the normal combat brain handle contact, injuries and
                // retreats. Guards return after pursuit. Assault is one way.
                var guard = pack.Order is CMUXenoOrder.Guard or CMUXenoOrder.Fortify;
                if (delta <= (guard ? 16 : 9)) member.Arrived = true;
                if (member.Arrived && (!guard || delta < 49))
                {
                    if (march.Route.Count > 0 && Comp<CMURunnerCombatComponent>(uid).Target == null)
                        _packSteering.Unregister(uid);
                    march.Route.Clear();
                    continue;
                }
                if (now < march.NextRoute && march.Route.Count > 0) continue;
                march.NextRoute = now + TimeSpan.FromSeconds(3);
                var goal = pack.Goal;
                var offset = Steps[slot++ % Steps.Length] * (guard ? 3 : 1);
                if (PackFloor(grid, Comp<MapGridComponent>(grid), goal + offset)) goal += offset;
                march.Job = pack.Order.ToString();
                march.Cursor = 0;
                march.Route = TryComp<CMUPackTerrainComponent>(grid, out var cave) && cave.Ground.Count > 0
                    ? BroodRoute(grid, here, goal, null, cave) : [goal];
                if (pack.Order == CMUXenoOrder.Assault && Comp<CMURunnerCombatComponent>(uid).Target != null)
                {
                    member.Arrived = true;
                    march.Route.Clear();
                }
            }
        }
    }
}
