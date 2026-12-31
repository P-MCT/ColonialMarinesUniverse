namespace Content.Server.CMU14.Crash;

public static class CMUCrashBalance
{
    /// <summary>
    ///     How many larva the hive is owed to keep up with the marines.
    /// </summary>
    /// <param name="marinePoints">Larva points of every marine still in the fight.</param>
    /// <param name="pointsPerXeno">Larva points one xeno costs.</param>
    /// <param name="xenos">Living xenos plus larva already waiting.</param>
    /// <param name="minimum">The hive never drops below this many.</param>
    public static int GetOwedLarva(float marinePoints, float pointsPerXeno, int xenos, int minimum)
    {
        var wanted = pointsPerXeno > 0f ? (int) (marinePoints / pointsPerXeno) : 0;
        return Math.Max(Math.Max(wanted, minimum) - xenos, 0);
    }

    /// <summary>
    ///     What the marines' points are multiplied by after this much round time.
    /// </summary>
    public static float GetOvertimeMultiplier(TimeSpan duration, TimeSpan start, TimeSpan interval, float bonus)
    {
        if (duration <= start || interval <= TimeSpan.Zero)
            return 1f;

        return 1f + bonus * (float) ((duration - start) / interval);
    }
}
