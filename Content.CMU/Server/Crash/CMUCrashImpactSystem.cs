using System.Linq;
using System.Numerics;
using Content.Server._RMC14.Atmos;
using Content.Server.Administration.Logs;
using Content.Server.Decals;
using Content.Server.Destructible;
using Content.Server.Popups;
using Content.Server.Shuttles.Systems;
using Content.Shared._RMC14.CameraShake;
using Content.Shared._RMC14.Chat;
using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Doors;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.WeedKiller;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.CMU14.Crash;
using Content.Shared.CMU14.Dropship.Cas;
using Content.Shared.CMU14.Particles;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Decals;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Components;
using Robust.Server.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Crash;

/// <summary>
///     What a ship does to the planet when it comes down on it: the ground it flattens, the walls and windows it breaks,
///     and the fires, smoke and debris it leaves behind.
/// </summary>
public sealed partial class CMUCrashImpactSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private RMCFlammableSystem _flammable = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CMUParticleEffectSystem _particles = default!;
    [Dependency] private CMUCrashPlacementSystem _placement = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedCMChatSystem _rmcChat = default!;
    [Dependency] private RMCCameraShakeSystem _shake = default!;
    [Dependency] private CMUCrashShipSystem _ship = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WeedKillerSystem _weedKiller = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;

    private static readonly EntProtoId Fire = "RMCTileFire";
    private static readonly EntProtoId WeedKiller = "CMUCrashWeedKiller";
    private static readonly EntProtoId Flash = "CMUExplosionFlash";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private const string ScorchTag = "burnt";

    private static readonly List<ProtoId<ParticleEffectPrototype>> SmokeEffects = new()
    {
        "CMUExplosionSmokeWaveDeva",
        "CMUExplosionSmokeDeva",
        "CMUImpactDebrisSparks",
    };

    private static readonly List<ProtoId<ParticleEffectPrototype>> DirtEffects = new()
    {
        "CMUExplosionDirtKickupLargeDeva",
        "CMUExplosionFallingDebris",
    };

    private static readonly List<ProtoId<ParticleEffectPrototype>> WreckEffects = new() { "CMUVehicleWreckSmoke" };

    private static readonly Color DirtColor = Color.FromHex("#BA9F6D");

    /// <summary>One burst of smoke and dirt for this many tiles of hull.</summary>
    private const int BurstSpacing = 7;

    /// <summary>One patch of fire for this many tiles of hull.</summary>
    private const int FireSpacing = 9;

    /// <summary>Fires leave this much room around the doors people have to come out of, in tiles.</summary>
    private const float DoorClearance = 6f;

    /// <summary>How long the furrow the ship ploughs behind itself is, in tiles.</summary>
    private const int FurrowLength = 16;

    private const int FireIntensity = 15;
    private static readonly TimeSpan SmokeDuration = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan NearStun = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan FarStun = TimeSpan.FromSeconds(1.5);

    private readonly List<(TimeSpan At, MapCoordinates Coordinates)> _aftershocks = new();
    private DecalPrototype[]? _scorches;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _aftershocks.Clear());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _scorches = null);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        for (var i = _aftershocks.Count - 1; i >= 0; i--)
        {
            var (at, coordinates) = _aftershocks[i];
            if (at > _timing.CurTime)
                continue;

            _aftershocks.RemoveAt(i);
            Burst(coordinates);
        }
    }

    /// <summary>
    ///     Warns everyone near where the ship is about to land, the way an orbital strike does.
    /// </summary>
    public void Warn(Entity<CMUCrashShipComponent> ship, MapCoordinates target, CMUCrashImpactWarning warning)
    {
        var hull = _ship.GetBounds(ship).Translated(target.Position);
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!_zLevels.IsSameZNetwork(xform.MapID, target.MapId))
                continue;

            var position = _transform.GetWorldPosition(xform);
            var distance = (hull.ClosestPoint(position) - position).Length();
            if (distance > warning.Range)
                continue;

            var message = distance <= ship.Comp.DestructionRadius
                ? Loc.GetString(warning.MessageAbove)
                : Loc.GetString(warning.Message, ("direction", (hull.Center - position).GetDir().ToString().ToUpperInvariant()));
            _popup.PopupEntity(message, uid, uid, PopupType.LargeCaution);
            _rmcChat.ChatMessageToOne($"[bold][font size=24][color=red]\n{message}\n[/color][/font][/bold]", uid, ChatChannel.Radio);
            if (warning.Shakes > 0)
                _shake.ShakeCamera(uid, warning.Shakes, 1);
        }
    }

    /// <summary>
    ///     Clears the weeds around the ship on every level it reaches and keeps them away for a while, so the crew gets
    ///     a foothold before the hive has one.
    /// </summary>
    /// <returns>How long it lasts.</returns>
    public TimeSpan DisperseWeedKiller(Entity<CMUCrashShipComponent> ship)
    {
        var lifetime = TimeSpan.Zero;
        var center = _transform.ToMapCoordinates(new EntityCoordinates(ship, _ship.GetBounds(ship).Center)).Position;
        foreach (var deck in _ship.GetDecks(ship).ToArray())
        {
            if (Transform(deck).MapUid is not { } level)
                continue;

            var coordinates = new MapCoordinates(center, Transform(deck).MapID);
            var killer = Spawn(WeedKiller, coordinates);
            lifetime = TimeSpan.FromSeconds(Comp<TimedDespawnComponent>(killer).Lifetime);
            if (TryComp(level, out MapGridComponent? grid))
                _weedKiller.ClearWeedsInRange((level, grid), coordinates, Comp<CMUCasFalloutComponent>(killer).Radius);
        }

        return lifetime;
    }

    /// <summary>The ship hits the planet at speed.</summary>
    public void Crash(Entity<CMUCrashShipComponent> ship)
    {
        var ground = Flatten(ship, ship.Comp.DestructionRadius, ship.Comp.DamageRadius);
        if (Transform(ship).MapUid is not { } map)
            return;

        KnockDown(ship, ground, map);

        var mapId = Transform(ship).MapID;
        var doors = GetDoorTiles(ship);
        StartFires(ground, map, doors);
        BurstAlongHull(ground, mapId);
        PloughFurrow(ground, map, doors);
    }

    /// <summary>
    ///     Clears the ground around the ship on every level it reaches.
    /// </summary>
    /// <returns>The outline of the whole ship, which is what hits the ground.</returns>
    private CrashFootprint Flatten(Entity<CMUCrashShipComponent> ship, float destruction, float damage)
    {
        var decks = _ship.GetDecks(ship).ToArray();
        var whole = new HashSet<Vector2i>();
        var levels = new Dictionary<EntityUid, CrashFootprint>();
        for (var i = decks.Length - 1; i >= 0; i--)
        {
            // Travel only clears the ground under the deck that flies. The others came along for the ride.
            if (i > 0)
                _shuttle.Smimsh(decks[i]);

            var tiles = GetWorldTiles(decks[i]);
            whole.UnionWith(tiles);
            if (Transform(decks[i]).MapUid is { } level)
                levels[level] = new CrashFootprint(i == 0 ? whole : tiles);
        }

        var destroyed = new List<EntityUid>();
        var damaged = new List<(EntityUid Uid, float Distance)>();
        var query = EntityQueryEnumerator<DestructibleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is not { } level || !levels.TryGetValue(level, out var footprint) ||
                footprint.GetDistance(_transform.GetWorldPosition(xform).Floored(), damage) is not { } distance ||
                !IsBreakable(uid, xform, ship))
                continue;

            if (distance <= destruction)
                destroyed.Add(uid);
            else if (xform.Anchored)
                damaged.Add((uid, distance));
        }

        foreach (var uid in destroyed)
        {
            if (!TerminatingOrDeleted(uid))
                _destructible.DestroyEntity(uid);
        }

        foreach (var (uid, distance) in damaged)
        {
            if (!TerminatingOrDeleted(uid))
                Weaken(uid, CrashFootprint.GetWallDamage(distance, destruction, damage));
        }

        return Transform(ship).MapUid is { } map && levels.TryGetValue(map, out var ground)
            ? ground
            : new CrashFootprint(whole);
    }

    private HashSet<Vector2i> GetWorldTiles(EntityUid deck)
    {
        var tiles = new HashSet<Vector2i>();
        var grid = Comp<MapGridComponent>(deck);
        var enumerator = _map.GetAllTilesEnumerator(deck, grid);
        while (enumerator.MoveNext(out var tile))
        {
            tiles.Add(_map.GridTileToWorldPos(deck, grid, tile.Value.GridIndices).Floored());
        }

        return tiles;
    }

    private bool IsBreakable(EntityUid uid, TransformComponent xform, EntityUid ship)
    {
        // Everything a round cannot do without survives: power, communications, the objectives and the hive.
        if (HasComp<ItemComponent>(uid) || HasComp<MobStateComponent>(uid) || HasComp<FTLSmashImmuneComponent>(uid) ||
            HasComp<RMCFusionReactorComponent>(uid) || HasComp<RMCApcComponent>(uid) ||
            HasComp<CommunicationsTowerComponent>(uid) || HasComp<HiveCoreComponent>(uid) ||
            HasComp<CMUCrashDiskTerminalComponent>(uid) || HasComp<CMUCrashNukeComponent>(uid) ||
            HasComp<VehicleComponent>(uid) || HasComp<DropshipComponent>(xform.GridUid) ||
            _ship.IsAboard(uid, ship) || _container.IsEntityInContainer(uid))
            return false;

        // Lights, signs and the like only count where they are fixed. Anything loose has to be in the way.
        return xform.Anchored || TryComp(uid, out PhysicsComponent? body) && body is { CanCollide: true, Hard: true };
    }

    /// <summary>Breaks a window, or takes a share of a wall's strength without bringing it down.</summary>
    private void Weaken(EntityUid uid, float share)
    {
        if (!_destructible.TryGetDestroyedAt(uid, out var limit) || limit == FixedPoint2.MaxValue)
            return;

        FixedPoint2 amount;
        if (_tag.HasTag(uid, WallTag))
        {
            var current = _damageable.GetTotalDamage(uid);
            amount = FixedPoint2.Min(limit.Value * share, limit.Value * 0.9f - current);
        }
        else if (IsWindow(uid))
        {
            amount = limit.Value;
        }
        else
        {
            return;
        }

        if (amount <= FixedPoint2.Zero)
            return;

        _damageable.TryChangeDamage(uid,
            new DamageSpecifier(_prototypes.Index(Blunt), amount),
            ignoreResistances: true);
    }

    /// <summary>Only walls, doors and windows are marked for breaching charges.</summary>
    private bool IsWindow(EntityUid uid)
        => TryComp(uid, out DamageMultiplierFlagsComponent? flags) &&
            (flags.Flags & DamageMultiplierFlag.Breaching) != 0 && !HasComp<DoorComponent>(uid);

    private void KnockDown(Entity<CMUCrashShipComponent> ship, CrashFootprint ground, EntityUid map)
    {
        ShakeAboard(ship, 10, 3);

        var mobs = new List<(EntityUid Uid, float? Distance)>();
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (_ship.IsAboard(uid, ship))
                mobs.Add((uid, null));
            else if (xform.MapUid == map &&
                     ground.GetDistance(_transform.GetWorldPosition(xform).Floored(), ship.Comp.DamageRadius) is { } distance)
                mobs.Add((uid, distance));
        }

        foreach (var (uid, distance) in mobs)
        {
            // Whoever is strapped in stays in their seat.
            if (distance == null)
            {
                if (!TryComp(uid, out BuckleComponent? buckle) || !buckle.Buckled)
                    _stun.TryKnockdown(uid, FarStun);

                continue;
            }

            _shake.ShakeCamera(uid, 8, 2);
            var near = distance <= ship.Comp.DestructionRadius;
            _stun.TryKnockdown(uid, near ? NearStun : FarStun);
            if (!near)
                continue;

            var damage = (int) (45f * (1f - distance.Value / (ship.Comp.DestructionRadius + 1f)));
            var wasDead = _mobState.IsDead(uid);
            _damageable.TryChangeDamage(uid, new DamageSpecifier(_prototypes.Index(Blunt), damage));
            if (wasDead)
                continue;

            // Whoever is right under the hull is gibbed before this, which logs itself.
            if (_mobState.IsDead(uid))
                _adminLog.Add(LogType.CMUCrash, LogImpact.High, $"The crash landing of {ship.Owner:ship} killed {uid:player} with {damage} damage");
            else
                _adminLog.Add(LogType.CMUCrash, LogImpact.Medium, $"The crash landing of {ship.Owner:ship} hit {uid:player} for {damage} damage");
        }
    }

    private void ShakeAboard(Entity<CMUCrashShipComponent> ship, int shakes, int strength)
    {
        var filter = Filter.Empty().AddWhereAttachedEntity(uid => _ship.IsAboard(uid, ship));
        _shake.ShakeCamera(filter, shakes, strength);
    }

    private List<Vector2i> GetDoorTiles(Entity<CMUCrashShipComponent> ship)
    {
        var tiles = new List<Vector2i>();
        var query = EntityQueryEnumerator<RMCPodDoorComponent, TransformComponent>();
        while (query.MoveNext(out var door, out var xform))
        {
            if (_ship.IsOuterDoor(ship, door, xform))
                tiles.Add(_transform.GetWorldPosition(xform).Floored());
        }

        return tiles;
    }

    private static bool NearDoor(Vector2i tile, List<Vector2i> doors)
        => doors.Any(door => (door - tile).Length < DoorClearance);

    private void StartFires(CrashFootprint ground, EntityUid map, List<Vector2i> doors)
    {
        var patches = Math.Max(4, ground.Edge.Count / FireSpacing);
        for (var i = 0; i < patches; i++)
        {
            var tile = _random.Pick(ground.Edge) + new Vector2i(_random.Next(-6, 7), _random.Next(-6, 7));
            if (!ground.Contains(tile) && !NearDoor(tile, doors))
                SpawnFire(ground, map, doors, tile, _random.Next(1, 4));
        }
    }

    private void SpawnFire(CrashFootprint ground, EntityUid map, List<Vector2i> doors, Vector2i tile, int range)
    {
        _flammable.SpawnFireDiamond(Fire,
            new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f)),
            range,
            FireIntensity,
            _random.Next(40, 90),
            zProjectionMaxFloors: 0,
            canSpawn: coordinates =>
            {
                var target = _transform.ToMapCoordinates(coordinates).Position.Floored();
                return !ground.Contains(target) && !NearDoor(target, doors);
            });
    }

    private void BurstAlongHull(CrashFootprint ground, MapId map)
    {
        var edge = ground.Edge.ToList();
        _random.Shuffle(edge);
        var bursts = edge.Count / BurstSpacing;
        for (var i = 0; i < bursts; i++)
        {
            var coordinates = ToMap(edge[i], map);

            // The first third goes up with the impact, the rest as the wreck settles.
            if (i % 3 == 0)
                Burst(coordinates);
            else
                _aftershocks.Add((_timing.CurTime + _random.Next(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(4)), coordinates));

            if (i % 4 == 0)
                _particles.PlayPvs(new CMUParticleEffectEvent(WreckEffects, coordinates) { Duration = SmokeDuration });
        }
    }

    private void Burst(MapCoordinates coordinates)
    {
        if (!_map.MapExists(coordinates.MapId))
            return;

        Spawn(Flash, coordinates);
        _particles.PlayPvs(new CMUParticleEffectEvent(SmokeEffects, coordinates));
        PlayDirt(coordinates);
    }

    private void PlayDirt(MapCoordinates coordinates)
        => _particles.PlayPvs(new CMUParticleEffectEvent(DirtEffects, coordinates) { Color = DirtColor, TileTint = true, Brightness = 1.4f });

    /// <summary>Scorched, burning ground behind the stern, narrowing with distance, where the ship came in.</summary>
    private void PloughFurrow(CrashFootprint ground, EntityUid map, List<Vector2i> doors)
    {
        if (!_placement.TryGetPlanetGrid(out var planet) || Transform(planet).MapUid != map)
            return;

        var center = (ground.Min.X + ground.Max.X) / 2;
        var width = (ground.Max.X - ground.Min.X) / 2f;
        for (var step = 1; step <= FurrowLength; step++)
        {
            var half = (int) (width * (1f - step / (FurrowLength + 4f)));
            var y = ground.Min.Y - step;
            for (var x = center - half; x <= center + half; x++)
            {
                if (_random.Prob(0.45f))
                    Scorch(planet, new Vector2i(x, y));
            }

            if (step % 5 != 0)
                continue;

            var tile = new Vector2i(center + _random.Next(-half, half + 1), y);
            PlayDirt(ToMap(tile, Transform(planet).MapID));
            if (!NearDoor(tile, doors))
                SpawnFire(ground, map, doors, tile, 2);
        }
    }

    private void Scorch(Entity<MapGridComponent> planet, Vector2i tile)
    {
        _scorches ??= _prototypes.EnumeratePrototypes<DecalPrototype>().Where(decal => decal.Tags.Contains(ScorchTag)).ToArray();
        var corner = new MapCoordinates(tile, Transform(planet).MapID);
        if (_scorches.Length == 0 ||
            !_map.TryGetTileRef(planet, planet, corner.Position + new Vector2(0.5f, 0.5f), out var floor) || floor.Tile.IsEmpty)
            return;

        _decals.TryAddDecal(_random.Pick(_scorches).ID,
            _transform.ToCoordinates(planet.Owner, corner),
            out _,
            rotation: Angle.FromDegrees(_random.Next(4) * 90),
            cleanable: true);
    }

    private static MapCoordinates ToMap(Vector2i tile, MapId map) => new(tile + new Vector2(0.5f, 0.5f), map);
}
