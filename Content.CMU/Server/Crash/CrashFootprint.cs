namespace Content.Server.CMU14.Crash;

/// <summary>
///     The world tiles a ship stands on, and how far any other tile is from them. Works on plain tiles, so it needs no
///     entities.
/// </summary>
public sealed class CrashFootprint
{
    private readonly HashSet<Vector2i> _tiles;
    private readonly List<Vector2i> _edge = new();

    public readonly Vector2i Min = new(int.MaxValue, int.MaxValue);
    public readonly Vector2i Max = new(int.MinValue, int.MinValue);

    /// <summary>The tiles along the outline, holes in the hull included.</summary>
    public IReadOnlyList<Vector2i> Edge => _edge;

    public CrashFootprint(HashSet<Vector2i> tiles)
    {
        _tiles = tiles;
        foreach (var tile in tiles)
        {
            Min = Vector2i.ComponentMin(Min, tile);
            Max = Vector2i.ComponentMax(Max, tile);
            if (!tiles.Contains(tile + new Vector2i(1, 0)) || !tiles.Contains(tile + new Vector2i(-1, 0)) ||
                !tiles.Contains(tile + new Vector2i(0, 1)) || !tiles.Contains(tile + new Vector2i(0, -1)))
                _edge.Add(tile);
        }
    }

    public bool Contains(Vector2i tile) => _tiles.Contains(tile);

    /// <summary>
    ///     The distance to the nearest tile of the ship, zero for one underneath it, or null if it is further than
    ///     <paramref name="limit"/>.
    /// </summary>
    public float? GetDistance(Vector2i tile, float limit)
    {
        if (_edge.Count == 0)
            return null;

        if (_tiles.Contains(tile))
            return 0f;

        if (tile.X < Min.X - limit || tile.Y < Min.Y - limit || tile.X > Max.X + limit || tile.Y > Max.Y + limit)
            return null;

        var nearest = int.MaxValue;
        foreach (var edge in _edge)
        {
            var offset = tile - edge;
            nearest = Math.Min(nearest, offset.X * offset.X + offset.Y * offset.Y);
        }

        var distance = MathF.Sqrt(nearest);
        return distance <= limit ? distance : null;
    }

    /// <summary>
    ///     How much of a wall's strength the impact takes at a distance: most of it next to the destroyed ground, little
    ///     at the far end, never all of it.
    /// </summary>
    public static float GetWallDamage(float distance, float destruction, float limit)
    {
        const float near = 0.8f;
        const float far = 0.15f;
        if (limit <= destruction)
            return far;

        var share = Math.Clamp((distance - destruction) / (limit - destruction), 0f, 1f);
        return near + (far - near) * share;
    }
}
