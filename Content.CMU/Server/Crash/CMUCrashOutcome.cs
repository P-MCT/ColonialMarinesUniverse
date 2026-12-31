namespace Content.Server.CMU14.Crash;

public enum CMUCrashOutcome : byte
{
    MarineMajor,
    MarineMinor,
    XenoMinor,
    XenoMajor,
}

public static class CMUCrashOutcomes
{
    /// <summary>
    ///     How the round stands, or null while it is still being fought.
    /// </summary>
    /// <param name="landed">The ship has reached the ground at least once.</param>
    /// <param name="evacuated">The ship has left the planet again.</param>
    /// <param name="marinesAlive">Any GOVFOR human is still fit to fight.</param>
    /// <param name="marinesAboard">Any of them is on the ship.</param>
    /// <param name="nukeArmed">A nuke is counting down.</param>
    /// <param name="detonatedOnPlanet">Where a nuke went off, if one did.</param>
    public static CMUCrashOutcome? Resolve(
        bool landed,
        bool evacuated,
        bool marinesAlive,
        bool marinesAboard,
        bool nukeArmed,
        bool? detonatedOnPlanet)
    {
        if (detonatedOnPlanet is { } onPlanet)
        {
            if (!onPlanet)
                return CMUCrashOutcome.XenoMajor;

            // An empty ship saves nobody.
            return evacuated && marinesAboard ? CMUCrashOutcome.MarineMajor : CMUCrashOutcome.MarineMinor;
        }

        // A running countdown decides the round, whoever is left to see it.
        if (!landed || nukeArmed)
            return null;

        if (evacuated)
            return CMUCrashOutcome.XenoMinor;

        return marinesAlive ? null : CMUCrashOutcome.XenoMajor;
    }
}
