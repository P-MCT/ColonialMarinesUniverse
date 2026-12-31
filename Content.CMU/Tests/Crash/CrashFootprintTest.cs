using System.Collections.Generic;
using Content.Server.CMU14.Crash;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.CMU.Tests.Crash;

[TestFixture]
[TestOf(typeof(CrashFootprint))]
public sealed class CrashFootprintTest
{
    /// <summary>A ship of 5 by 9 tiles with its lower left corner on (10, -3), and a notch cut out of that corner.</summary>
    private static CrashFootprint Build()
    {
        var tiles = new HashSet<Vector2i>();
        for (var x = 0; x < 5; x++)
        for (var y = 0; y < 9; y++)
        {
            if (x > 1 || y > 1)
                tiles.Add(new Vector2i(10 + x, -3 + y));
        }

        return new CrashFootprint(tiles);
    }

    [TestCase(12, 1, 0f)]
    [TestCase(20, 0, 6f)]
    [TestCase(12, 11, 6f)]
    [TestCase(18, 9, 5.657f)]
    public void DistanceIsMeasuredFromTheHull(int x, int y, float expected)
        => Assert.That(Build().GetDistance(new Vector2i(x, y), 20f), Is.EqualTo(expected).Within(0.01f));

    [Test]
    public void DistanceFollowsTheOutlineInsteadOfTheBox()
        => Assert.That(Build().GetDistance(new Vector2i(10, -3), 20f), Is.EqualTo(2f), "The notch is not part of the ship.");

    [Test]
    public void NothingBeyondTheLimitCounts()
    {
        var ship = Build();
        Assert.That(ship.GetDistance(new Vector2i(21, 0), 6f), Is.Null);
        Assert.That(ship.GetDistance(new Vector2i(200, 0), 20f), Is.Null);
    }

    [Test]
    public void OutlineLeavesOutTheInside()
    {
        var ship = Build();
        Assert.That(ship.Edge, Does.Not.Contain(new Vector2i(12, 2)));
        Assert.That(ship.Edge, Does.Contain(new Vector2i(14, 2)));
        Assert.That((ship.Min, ship.Max), Is.EqualTo((new Vector2i(10, -3), new Vector2i(14, 5))));
    }

    [Test]
    public void WallsTakeLessTheFurtherTheyAreAndAlwaysSurvive()
    {
        var last = 1f;
        for (var distance = 6.5f; distance <= 20f; distance += 0.5f)
        {
            var damage = CrashFootprint.GetWallDamage(distance, 6f, 20f);
            Assert.That(damage, Is.LessThan(last).And.GreaterThan(0f));
            last = damage;
        }
    }
}
