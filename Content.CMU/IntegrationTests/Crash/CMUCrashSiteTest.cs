using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Crash;
using Content.Shared.CMU14.util;
using Content.Server.GameTicking.Presets;
using Content.Shared._RMC14.Rules;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.CMU14.Crash;

/// <summary>
///     The Crash ship picks its landing site at runtime, so every planet the mode offers has to have one.
/// </summary>
[TestFixture]
[TestOf(typeof(CMUCrashPlacementSystem))]
public sealed class CMUCrashSiteTest : GameTest
{
    /// <summary>Its map has no threat spawn markers yet, so no mode can start a hive there.</summary>
    private const string NoHiveSpawns = "CMUPlanetHybrisaProspera";

    private const int Objectives = 4;

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task EveryPlanetHasRoomForTheCanterbury([Range(0, 3)] int part)
        => await AssertPlanets("CMUCrash", new Vector2i(19, 31), 0.25f, part);

    private async Task AssertPlanets(string presetId, Vector2i size, float builtUp, int part)
    {
        // Split into parts, since planets are slow to load.
        const int parts = 4;
        var preset = SProtoMan.Index<GamePresetPrototype>(presetId);
        var planets = GamePlanetPoolPrototype.ExpandPlanetIds(SProtoMan, preset.PlanetPool, preset.SupportedPlanets)
            .Where(planet => CanBeVotedFor(planet, preset))
            .ToList();
        Assert.That(planets, Is.Not.Empty);
        foreach (var planet in planets.Where((_, index) => index % parts == part))
        {
            await Server.WaitAssertion(() => AssertHasSite(planet, size, builtUp));
        }
    }

    /// <summary>Some planets need more players than the mode allows, so it can never land on them.</summary>
    private bool CanBeVotedFor(string planetId, GamePresetPrototype preset)
    {
        var proto = SProtoMan.Index<EntityPrototype>(planetId);
        return proto.TryComp(out RMCPlanetMapPrototypeComponent planet, SEntMan.ComponentFactory) &&
            SProtoMan.Index<GameMapPrototype>(planet!.MapId).MinPlayers <= (preset.MaxPlayers ?? int.MaxValue);
    }

    private void AssertHasSite(string planetId, Vector2i size, float builtUp)
    {
        var proto = SProtoMan.Index<EntityPrototype>(planetId);
        Assert.That(proto.TryComp(out RMCPlanetMapPrototypeComponent planet, SEntMan.ComponentFactory), Is.True);
        var path = SProtoMan.Index<GameMapPrototype>(planet!.MapId).MapPath;
        // Not paused, because the search skips paused entities.
        var options = DeserializationOptions.Default with { InitializeMaps = true };
        Assert.That(Server.System<MapLoaderSystem>().TryLoadMap(path, out var map, out _, options), Is.True, planetId);

        var placement = Server.System<CMUCrashPlacementSystem>();
        var grid = new Entity<MapGridComponent>(map!.Value, SEntMan.GetComponent<MapGridComponent>(map.Value));
        Assert.That(placement.TryReadPlanet(grid, out var site), Is.True, planetId);

        var random = Server.ResolveDependency<IRobustRandom>();
        var hives = placement.GetHiveTiles(grid);
        if (planetId != NoHiveSpawns)
            Assert.That(hives, Is.Not.Empty, $"{planetId} has nowhere for the hive to start.");

        var corner = site!.FindSite(size, hives, random);
        Assert.That(corner, Is.Not.Null, $"{planetId} has no room for the ship.");

        var ship = Box2i.FromDimensions(corner!.Value, size);
        var blocked = 0;
        for (var x = ship.Left; x < ship.Right; x++)
        for (var y = ship.Bottom; y < ship.Top; y++)
        {
            if ((site[new Vector2i(x, y)] & (CrashTile.Blocked | CrashTile.Covered)) != 0)
                blocked++;
        }

        var area = size.X * size.Y;
        TestContext.Out.WriteLine($"{planetId}: site {corner} covers {blocked}/{area} built-up tiles");
        Assert.That(blocked, Is.LessThan(area * builtUp), $"{planetId} only offers a site on top of a building.");

        var objectives = site.FindObjectives(Objectives, ship.Enlarged(7), hives, random);
        Assert.That(objectives, Has.Count.EqualTo(Objectives), $"{planetId} has too few spots for objectives.");
        foreach (var tile in objectives)
        {
            Assert.That(site.IsReachable(tile) && !ship.Enlarged(7).Contains(tile), Is.True, planetId);
        }

        SEntMan.DeleteEntity(map.Value);
    }
}
