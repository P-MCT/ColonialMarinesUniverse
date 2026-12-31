using System.Diagnostics.CodeAnalysis;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Doors;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Water;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.CMU14.Crash;
using Content.Shared.CMU14.Threats;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Server.CMU14.Crash;

/// <summary>
///     Reads the current planet into a <see cref="CrashSiteMap"/>, so Crash runs on every planet without map edits.
/// </summary>
public sealed partial class CMUCrashPlacementSystem : EntitySystem
{
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private RMCPlanetSystem _planet = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CMUCrashShipSystem _ship = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;

    private const int SolidLayers = (int) (CollisionGroup.Impassable | CollisionGroup.MidImpassable);

    /// <summary>
    ///     The planet's ground level: its map when that is a grid itself, otherwise the largest grid on it.
    /// </summary>
    public bool TryGetPlanetGrid(out Entity<MapGridComponent> grid)
    {
        grid = default;
        if (_map.TryGetMap(_gameTicker.DefaultMap, out var planet) && TryComp(planet, out MapGridComponent? surface))
        {
            grid = (planet.Value, surface);
            return true;
        }

        var best = 0f;
        var query = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.MapID != _gameTicker.DefaultMap)
                continue;

            var size = comp.LocalAABB.Width * comp.LocalAABB.Height;
            if (size <= best)
                continue;

            best = size;
            grid = (uid, comp);
        }

        return best > 0f;
    }

    public bool TryReadPlanet(Entity<MapGridComponent> grid, [NotNullWhen(true)] out CrashSiteMap? site)
    {
        site = null;
        var bottomLeft = new Vector2i(int.MaxValue, int.MaxValue);
        var topRight = new Vector2i(int.MinValue, int.MinValue);
        var floors = new List<Vector2i>();
        var enumerator = _map.GetAllTilesEnumerator(grid, grid);
        while (enumerator.MoveNext(out var tile))
        {
            var indices = tile.Value.GridIndices;
            floors.Add(indices);
            bottomLeft = Vector2i.ComponentMin(bottomLeft, indices);
            topRight = Vector2i.ComponentMax(topRight, indices);
        }

        if (floors.Count == 0)
            return false;

        var width = topRight.X - bottomLeft.X + 1;
        var height = topRight.Y - bottomLeft.Y + 1;
        var tiles = new CrashTile[width * height];

        TryComp(grid, out AreaGridComponent? areas);
        var wired = GetWiredAreas();
        var mapUid = Transform(grid).MapUid;
        foreach (var indices in floors)
        {
            var flags = CrashTile.Floor;
            if (areas != null && _area.TryGetArea((grid, grid, areas), indices, out var area, out _))
            {
                if (!area.Value.Comp.Paradropping)
                    flags |= CrashTile.Covered;

                if (wired.Contains(area.Value))
                    flags |= CrashTile.Wired;
            }

            if (mapUid is { } map && _zLevels.HasTileAbove(indices, map))
                flags |= CrashTile.Covered;

            tiles[(indices.Y - bottomLeft.Y) * width + indices.X - bottomLeft.X] = flags;
        }

        var anchored = EntityQueryEnumerator<PhysicsComponent, TransformComponent>();
        while (anchored.MoveNext(out var uid, out var body, out var xform))
        {
            if (xform.GridUid != grid.Owner)
                continue;

            var flag = CrashTile.None;
            if (HasComp<RMCWaterComponent>(uid))
                flag = CrashTile.Rough;
            else if (!xform.Anchored)
                continue;
            else if (HasComp<DoorComponent>(uid))
                flag = HasComp<RMCPodDoorComponent>(uid) ? CrashTile.Blocked : CrashTile.Occupied;
            else if (body.CanCollide && body.Hard)
                flag = (body.CollisionLayer & SolidLayers) != 0 ? CrashTile.Occupied : CrashTile.None;

            // Walls and windows fill their tile; a table or a machine can be climbed or walked around.
            if ((body.CollisionLayer & (int) CollisionGroup.Impassable) != 0 && body.Hard && !HasComp<DoorComponent>(uid))
                flag |= CrashTile.Blocked;

            if (flag == CrashTile.None)
                continue;

            var local = _map.TileIndicesFor(grid, grid, xform.Coordinates) - bottomLeft;
            if (local.X >= 0 && local.Y >= 0 && local.X < width && local.Y < height)
                tiles[local.Y * width + local.X] |= flag;
        }

        site = new CrashSiteMap(bottomLeft, width, height, tiles);
        return true;
    }

    /// <summary>
    ///     Looks for a place on the planet for a ship: clear ground if there is any, otherwise a landing zone.
    /// </summary>
    public bool TryFindSite(Entity<CMUCrashShipComponent> ship, [NotNullWhen(true)] out CrashSite? found)
    {
        found = null;
        if (!TryGetPlanetGrid(out var planet) || !TryReadPlanet(planet, out var map))
            return false;

        var hives = GetHiveTiles(planet);
        var bounds = _ship.GetBounds(ship);
        var size = new Vector2i((int) MathF.Ceiling(bounds.Width), (int) MathF.Ceiling(bounds.Height));
        if (map.FindSite(size, hives, _random) is not { } corner)
        {
            if (!TryGetLandingZone(planet, out var zone))
                return false;

            corner = zone - size / 2;
            Log.Warning($"No clear site for {ToPrettyString(ship)}, so it is using a landing zone instead.");
        }

        found = GetSite(ship, planet, map, corner);
        return true;
    }

    /// <summary>The site a ship gets with its bottom left tile here.</summary>
    public CrashSite GetSite(Entity<CMUCrashShipComponent> ship, Entity<MapGridComponent> planet, CrashSiteMap map, Vector2i corner)
    {
        var bounds = _ship.GetBounds(ship);
        var size = new Vector2i((int) MathF.Ceiling(bounds.Width), (int) MathF.Ceiling(bounds.Height));
        var target = _transform.ToMapCoordinates(new EntityCoordinates(planet, corner - bounds.BottomLeft));
        return new CrashSite(planet,
            map,
            GetHiveTiles(planet),
            Box2i.FromDimensions(corner, size),
            new EntityCoordinates(_map.GetMap(target.MapId), target.Position),
            DescribeLocation(planet, corner + size / 2));
    }

    private bool TryGetLandingZone(Entity<MapGridComponent> planet, out Vector2i tile)
    {
        tile = default;
        var map = Transform(planet).MapID;
        var destinations = EntityQueryEnumerator<DropshipDestinationComponent, TransformComponent>();
        while (destinations.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID != map)
                continue;

            tile = _map.CoordinatesToTile(planet, planet, xform.Coordinates);
            return true;
        }

        return false;
    }

    /// <summary>The area and the planet coordinates of a tile, for announcements.</summary>
    /// <summary>Where something is, for people to read: an area and coordinates, or the ship it is on.</summary>
    public string DescribeLocation(EntityUid uid)
    {
        var xform = Transform(uid);
        if (TryGetPlanetGrid(out var planet) && xform.MapID == Transform(planet).MapID)
            return DescribeLocation(planet, _map.CoordinatesToTile(planet, planet, xform.Coordinates));

        return xform.GridUid is { } grid ? Name(grid) : Loc.GetString("cmu-crash-location-unknown");
    }

    public string DescribeLocation(Entity<MapGridComponent> planet, Vector2i tile)
    {
        var offset = Vector2i.Zero;
        var coordinates = _map.GridTileToLocal(planet, planet, tile);
        if (_planet.TryGetOffset(_transform.ToMapCoordinates(coordinates), out var planetOffset))
            offset = planetOffset;

        return Loc.GetString("cmu-crash-location",
            ("area", GetAreaName(planet, tile)),
            ("x", tile.X + offset.X),
            ("y", tile.Y + offset.Y));
    }

    /// <summary>
    ///     Whether the area something stands in can still get power: it has a power controller, and the planet a reactor.
    ///     Leaves out what the ship has just crushed.
    /// </summary>
    public bool CanBePowered(EntityUid uid)
        => _area.TryGetArea(uid, out var area, out _) && GetWiredAreas().Contains(area.Value) && HasReactor();

    private bool HasReactor()
    {
        var reactors = EntityQueryEnumerator<RMCFusionReactorComponent, TransformComponent>();
        while (reactors.MoveNext(out var uid, out _, out var xform))
        {
            if (_planet.IsOnPlanetLevel(xform) && !EntityManager.IsQueuedForDeletion(uid) && !_ship.TryGetShip(uid, out _))
                return true;
        }

        return false;
    }

    private HashSet<EntityUid> GetWiredAreas()
    {
        var wired = new HashSet<EntityUid>();
        var apcs = EntityQueryEnumerator<RMCApcComponent>();
        while (apcs.MoveNext(out var uid, out var apc))
        {
            if (apc.Area is { } area && !EntityManager.IsQueuedForDeletion(uid))
                wired.Add(area);
        }

        return wired;
    }

    /// <summary>
    ///     Where the hive starts: its cores, or its possible spawns if it has not arrived yet.
    /// </summary>
    public List<Vector2i> GetHiveTiles(Entity<MapGridComponent> grid)
    {
        var tiles = new List<Vector2i>();
        var map = Transform(grid).MapID;
        var cores = EntityQueryEnumerator<HiveCoreComponent, TransformComponent>();
        while (cores.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == map)
                tiles.Add(_map.CoordinatesToTile(grid, grid, xform.Coordinates));
        }

        if (tiles.Count > 0)
            return tiles;

        var markers = EntityQueryEnumerator<ThreatSpawnMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out _, out var marker, out var xform))
        {
            if (xform.MapID == map && !marker.ThirdParty && marker.ThreatMarkerType == ThreatMarkerType.Leader &&
                string.IsNullOrEmpty(marker.ID))
                tiles.Add(_map.CoordinatesToTile(grid, grid, xform.Coordinates));
        }

        return tiles;
    }

    private string GetAreaName(Entity<MapGridComponent> grid, Vector2i tile)
        => _area.TryGetArea(_map.GridTileToLocal(grid, grid, tile), out _, out var area) ? area.Name : Name(grid);
}

/// <summary>A place on the planet for a ship to come down on.</summary>
/// <param name="Planet">The planet's ground level.</param>
/// <param name="Map">What the ground looks like before the ship is on it.</param>
/// <param name="Hives">Where the hive starts, in tiles.</param>
/// <param name="Footprint">The tiles the ship will cover.</param>
/// <param name="Target">Where to fly the ship to.</param>
/// <param name="Name">The area and coordinates of the site.</param>
public sealed record CrashSite(
    Entity<MapGridComponent> Planet,
    CrashSiteMap Map,
    List<Vector2i> Hives,
    Box2i Footprint,
    EntityCoordinates Target,
    string Name);
