using System;
using Content.Server.CMU14.Crash;
using NUnit.Framework;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.CMU.Tests.Crash;

[TestFixture]
[TestOf(typeof(CrashSiteMap))]
public sealed class CrashSiteMapTest
{
    private static readonly Vector2i Origin = new(-40, 15);
    private static readonly Vector2i Ship = new(15, 21);

    private RobustRandom _random = default!;

    [SetUp]
    public void SetUp()
    {
        _random = new RobustRandom();
        _random.SetSeed(14);
    }

    private static CrashSiteMap Build(int width, int height, Func<Vector2i, CrashTile> tile)
    {
        var tiles = new CrashTile[width * height];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            tiles[y * width + x] = tile(new Vector2i(x, y));
        }

        return new CrashSiteMap(Origin, width, height, tiles);
    }

    [Test]
    public void SitePrefersOpenGroundOverBuildings()
    {
        // The left half is one big building, the right half is open.
        var map = Build(160, 80, tile => tile.X < 80 ? CrashTile.Floor | CrashTile.Covered : CrashTile.Floor);
        for (var i = 0; i < 20; i++)
        {
            var site = map.FindSite(Ship, [], _random);
            Assert.That(site, Is.Not.Null);
            Assert.That(site!.Value.X - Origin.X, Is.GreaterThanOrEqualTo(80));
        }
    }

    [Test]
    public void SiteKeepsAwayFromTheHive()
    {
        var map = Build(200, 80, _ => CrashTile.Floor);
        var hive = Origin + new Vector2i(20, 40);
        for (var i = 0; i < 20; i++)
        {
            var site = map.FindSite(Ship, [hive], _random)!.Value;
            Assert.That((site + Ship / 2 - hive).Length, Is.GreaterThanOrEqualTo(59f));
        }
    }

    [Test]
    public void SiteNeverHangsOverTheEdge()
    {
        // Only one spot is large enough.
        var size = Ship + new Vector2i(CrashSiteMap.Margin * 2, CrashSiteMap.Margin * 2);
        var corner = new Vector2i(30, 10);
        var map = Build(100, 60, tile =>
            tile.X >= corner.X && tile.Y >= corner.Y && tile.X < corner.X + size.X && tile.Y < corner.Y + size.Y
                ? CrashTile.Floor
                : CrashTile.None);

        Assert.That(map.FindSite(Ship, [], _random),
            Is.EqualTo(Origin + corner + new Vector2i(CrashSiteMap.Margin, CrashSiteMap.Margin)));
    }

    [Test]
    public void NoSiteOnAPlanetThatIsTooSmall()
        => Assert.That(Build(10, 10, _ => CrashTile.Floor).FindSite(Ship, [], _random), Is.Null);

    [Test]
    public void ObjectivesStandWhereMarinesCanReachThem()
    {
        // A wall splits off the right side, which nobody can walk to.
        var map = Build(200, 120, tile =>
            tile.X == 150 ? CrashTile.Floor | CrashTile.Blocked
            : tile.X > 150 ? CrashTile.Floor | CrashTile.Covered | CrashTile.Wired
            : CrashTile.Floor);
        var ship = Box2i.FromDimensions(Origin + new Vector2i(10, 10), Ship);

        var tiles = map.FindObjectives(4, ship, [], _random);
        Assert.That(tiles, Has.Count.EqualTo(4));
        Assert.That(tiles, Is.Unique);
        foreach (var tile in tiles)
        {
            Assert.That(map.IsReachable(tile), Is.True);
            Assert.That(ship.Contains(tile), Is.False);
        }
    }

    [Test]
    public void ObjectivesPreferPoweredRooms()
    {
        var map = Build(300, 300, tile =>
            tile.X % 60 < 20 && tile.Y % 60 < 20 ? CrashTile.Floor | CrashTile.Covered | CrashTile.Wired : CrashTile.Floor);
        var ship = Box2i.FromDimensions(Origin + new Vector2i(30, 30), Ship);
        foreach (var tile in map.FindObjectives(4, ship, [], _random))
        {
            Assert.That(map[tile] & CrashTile.Wired, Is.Not.EqualTo(CrashTile.None));
        }
    }

    [Test]
    public void ObjectivesNeverPlugAOneTileCorridor()
    {
        var map = Build(100, 9, tile => tile.Y == 4 ? CrashTile.Floor : CrashTile.Floor | CrashTile.Blocked);
        Assert.That(map.FindObjectives(1, new Box2i(), [], _random), Is.Empty);
    }
}
