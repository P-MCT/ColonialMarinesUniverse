using System;
using Content.Server.CMU14.Crash;
using NUnit.Framework;

namespace Content.CMU.Tests.Crash;

[TestFixture]
[TestOf(typeof(CMUCrashOutcomes))]
[TestOf(typeof(CMUCrashBalance))]
public sealed class CrashRulesTest
{
    [Test]
    [TestCase(true, true, CMUCrashOutcome.MarineMajor)]
    [TestCase(true, false, CMUCrashOutcome.MarineMinor)]
    [TestCase(false, true, CMUCrashOutcome.MarineMinor)]
    [TestCase(false, false, CMUCrashOutcome.MarineMinor)]
    public void NukeOnThePlanetIsAMarineWin(bool evacuated, bool aboard, CMUCrashOutcome expected)
        => Assert.That(CMUCrashOutcomes.Resolve(true, evacuated, aboard, aboard, false, true), Is.EqualTo(expected));

    [Test]
    public void NukeAnywhereElseIsAXenoWin()
        => Assert.That(CMUCrashOutcomes.Resolve(true, true, true, true, false, false), Is.EqualTo(CMUCrashOutcome.XenoMajor));

    [Test]
    public void LeavingWithoutTheNukeIsAXenoWin()
        => Assert.That(CMUCrashOutcomes.Resolve(true, true, true, true, false, null), Is.EqualTo(CMUCrashOutcome.XenoMinor));

    [Test]
    public void DeadMarinesLose()
        => Assert.That(CMUCrashOutcomes.Resolve(true, false, false, false, false, null), Is.EqualTo(CMUCrashOutcome.XenoMajor));

    [Test]
    public void ArmedNukeKeepsTheRoundGoing([Values] bool evacuated, [Values] bool alive)
        => Assert.That(CMUCrashOutcomes.Resolve(true, evacuated, alive, alive, true, null), Is.Null);

    [Test]
    public void NobodyLosesBeforeTheLanding()
        => Assert.That(CMUCrashOutcomes.Resolve(false, false, false, false, false, null), Is.Null);

    [Test]
    public void HiveIsToppedUpButNeverTrimmed()
    {
        Assert.That(CMUCrashBalance.GetOwedLarva(80f, 8f, 4, 2), Is.EqualTo(6));
        Assert.That(CMUCrashBalance.GetOwedLarva(80f, 8f, 15, 2), Is.Zero);
        Assert.That(CMUCrashBalance.GetOwedLarva(0f, 8f, 0, 2), Is.EqualTo(2), "The hive keeps its minimum.");
    }

    [Test]
    public void OvertimeOnlyCountsPastItsStart()
    {
        var start = TimeSpan.FromMinutes(60);
        var interval = TimeSpan.FromMinutes(10);
        Assert.That(CMUCrashBalance.GetOvertimeMultiplier(start, start, interval, 0.1f), Is.EqualTo(1f));
        Assert.That(CMUCrashBalance.GetOvertimeMultiplier(start + interval * 2, start, interval, 0.1f), Is.EqualTo(1.2f).Within(0.001f));
    }
}
