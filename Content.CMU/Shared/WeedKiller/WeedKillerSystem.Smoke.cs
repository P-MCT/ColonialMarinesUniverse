using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.CMU14.WeedKiller;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.WeedKiller;

public sealed partial class WeedKillerSystem
{
    /// <summary>
    ///     Clears everything weedkiller kills around a point, except the hive core, and shows the smoke. Keeping weeds
    ///     from growing back takes a <see cref="Content.Shared.CMU14.Dropship.Cas.CMUCasFalloutComponent"/> as well.
    /// </summary>
    public void ClearWeedsInRange(Entity<MapGridComponent> grid, MapCoordinates center, float radius)
    {
        var positions = new List<(Entity<MapGridComponent> Grid, Vector2i Indices)>();
        foreach (var tile in _map.GetTilesIntersecting(grid, grid, new Circle(center.Position, radius)))
        {
            positions.Add((grid, tile.GridIndices));
        }

        PublishSmoke(positions);

        var query = EntityQueryEnumerator<DeletedByWeedKillerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == center.MapId && xform.Anchored && !HasComp<HiveCoreComponent>(uid) &&
                (_transform.GetWorldPosition(xform) - center.Position).LengthSquared() <= radius * radius)
                QueueDel(uid);
        }
    }

    private void PublishSmoke(List<(Entity<MapGridComponent> Grid, Vector2i Indices)> positions)
    {
        // Bound individual messages; all batches share a start time, including clients without this grid in PVS yet.
        const int batchSize = 1024;
        var grids = new Dictionary<EntityUid, List<Vector2i>>();
        foreach (var (grid, indices) in positions)
        {
            if (!grids.TryGetValue(grid, out var tiles))
                grids.Add(grid, tiles = new List<Vector2i>());
            tiles.Add(indices);
        }

        foreach (var (grid, tiles) in grids)
        {
            if (!TryComp(grid, out TransformComponent? transform))
                continue;

            var filter = Filter.BroadcastMap(transform.MapID);
            var netGrid = GetNetEntity(grid);
            for (var offset = 0; offset < tiles.Count; offset += batchSize)
            {
                var batch = new Vector2i[Math.Min(batchSize, tiles.Count - offset)];
                tiles.CopyTo(offset, batch, 0, batch.Length);
                RaiseNetworkEvent(new CMUWeedKillerSmokeEvent(netGrid, batch, _timing.CurTime), filter);
            }
        }
    }
}
