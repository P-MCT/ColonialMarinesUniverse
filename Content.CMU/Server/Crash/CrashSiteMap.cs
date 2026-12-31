using Robust.Shared.Random;

namespace Content.Server.CMU14.Crash;

/// <summary>
///     What a planet looks like to the Crash site search, one flag set per tile.
/// </summary>
[Flags]
public enum CrashTile : byte
{
    None = 0,
    Floor = 1 << 0,
    /// <summary>A wall, window, sealed door or other solid structure stands here.</summary>
    Blocked = 1 << 1,
    /// <summary>Under a ceiling, so a ship coming down here would hit a building or a cave roof.</summary>
    Covered = 1 << 2,
    /// <summary>Water or something else a ship should not settle on, given the choice.</summary>
    Rough = 1 << 3,
    /// <summary>Furniture or a machine is anchored here.</summary>
    Occupied = 1 << 4,
    /// <summary>In an area that has an APC.</summary>
    Wired = 1 << 5,
}

/// <summary>
///     Finds where the Crash ship can come down and where its objectives can stand, on any planet map.
///     Works on plain tile flags so it needs no entities.
/// </summary>
public sealed class CrashSiteMap
{
    /// <summary>Free ground wanted on every side of the ship.</summary>
    public const int Margin = 2;

    /// <summary>How strict a site has to be, best first. The search stops at the first tier with any match.</summary>
    private static readonly (float Blocked, float Covered, float Rough, float Open, float HiveDistance)[] Tiers =
    {
        (0.02f, 0f, 0f, 0.85f, 60f),
        (0.10f, 0f, 0.05f, 0.7f, 45f),
        (0.20f, 0.05f, 0.2f, 0.5f, 30f),
        (0.45f, 0.4f, 0.5f, 0.35f, 20f),
        (1f, 1f, 1f, 0.1f, 0f),
    };

    private static readonly Vector2i[] Neighbors = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    public readonly Vector2i Origin;
    public readonly int Width;
    public readonly int Height;

    private readonly CrashTile[] _tiles;

    /// <summary>Tiles of the largest area that can be walked from end to end.</summary>
    private readonly bool[] _main;

    public CrashSiteMap(Vector2i origin, int width, int height, CrashTile[] tiles)
    {
        Origin = origin;
        Width = width;
        Height = height;
        _tiles = tiles;
        _main = FindMainRegion();
    }

    public CrashTile this[Vector2i tile] => TryIndex(tile, out var index) ? _tiles[index] : CrashTile.None;

    public bool IsReachable(Vector2i tile) => TryIndex(tile, out var index) && _main[index];

    private bool TryIndex(Vector2i tile, out int index)
    {
        var local = tile - Origin;
        index = local.Y * Width + local.X;
        return local.X >= 0 && local.Y >= 0 && local.X < Width && local.Y < Height;
    }

    private static bool IsWalkable(CrashTile tile)
        => (tile & (CrashTile.Floor | CrashTile.Blocked)) == CrashTile.Floor;

    private bool[] FindMainRegion()
    {
        var region = new int[_tiles.Length];
        var queue = new Queue<int>();
        var best = 0;
        var bestSize = 0;
        var next = 0;
        for (var start = 0; start < _tiles.Length; start++)
        {
            if (region[start] != 0 || !IsWalkable(_tiles[start]))
                continue;

            next++;
            var size = 0;
            region[start] = next;
            queue.Enqueue(start);
            while (queue.TryDequeue(out var index))
            {
                size++;
                var tile = Origin + new Vector2i(index % Width, index / Width);
                foreach (var offset in Neighbors)
                {
                    if (!TryIndex(tile + offset, out var other) || region[other] != 0 || !IsWalkable(_tiles[other]))
                        continue;

                    region[other] = next;
                    queue.Enqueue(other);
                }
            }

            if (size <= bestSize)
                continue;

            best = next;
            bestSize = size;
        }

        var main = new bool[_tiles.Length];
        for (var i = 0; i < main.Length; i++)
        {
            main[i] = best != 0 && region[i] == best;
        }

        return main;
    }

    /// <summary>Summed-area table, so any rectangle can be counted in constant time.</summary>
    private int[] Sum(Func<int, bool> predicate)
    {
        var stride = Width + 1;
        var sum = new int[stride * (Height + 1)];
        for (var y = 0; y < Height; y++)
        {
            var row = 0;
            for (var x = 0; x < Width; x++)
            {
                if (predicate(y * Width + x))
                    row++;

                sum[(y + 1) * stride + x + 1] = sum[y * stride + x + 1] + row;
            }
        }

        return sum;
    }

    private int Count(int[] sum, int x, int y, int width, int height)
    {
        var stride = Width + 1;
        return sum[(y + height) * stride + x + width] - sum[y * stride + x + width]
            - sum[(y + height) * stride + x] + sum[y * stride + x];
    }

    /// <summary>
    ///     Picks the bottom left tile for a ship of the given size.
    /// </summary>
    /// <param name="size">The ship's size in tiles.</param>
    /// <param name="hives">Where the hive starts, in tiles. The site keeps away from these.</param>
    /// <param name="random">Picks between the sites that are equally good.</param>
    public Vector2i? FindSite(Vector2i size, IReadOnlyList<Vector2i> hives, IRobustRandom random)
    {
        var outer = size + new Vector2i(Margin * 2, Margin * 2);
        if (outer.X > Width || outer.Y > Height)
            return null;

        var floor = Sum(i => (_tiles[i] & CrashTile.Floor) != 0);
        var blocked = Sum(i => (_tiles[i] & CrashTile.Blocked) != 0);
        var covered = Sum(i => (_tiles[i] & CrashTile.Covered) != 0);
        var rough = Sum(i => (_tiles[i] & CrashTile.Rough) != 0);
        var open = Sum(i => _main[i]);

        var area = (float) (size.X * size.Y);
        var sides = new List<(int X, int Y, int Width, int Height)>(4);
        var sites = new List<Vector2i>[Tiers.Length];
        for (var i = 0; i < sites.Length; i++)
        {
            sites[i] = new List<Vector2i>();
        }

        for (var y = 0; y <= Height - outer.Y; y++)
        for (var x = 0; x <= Width - outer.X; x++)
        {
            // Never hang the ship over the edge of the map.
            if (Count(floor, x, y, outer.X, outer.Y) != outer.X * outer.Y)
                continue;

            var inX = x + Margin;
            var inY = y + Margin;
            var blockedShare = Count(blocked, inX, inY, size.X, size.Y) / area;
            var coveredShare = Count(covered, inX, inY, size.X, size.Y) / area;
            var roughShare = Count(rough, inX, inY, size.X, size.Y) / area;

            // Marines leave through the sides and the stern. The cockpit may face a wall.
            sides.Clear();
            sides.Add((x, inY, Margin, size.Y));
            sides.Add((inX + size.X, inY, Margin, size.Y));
            sides.Add((inX, y, size.X, Margin));
            var openShare = 1f;
            foreach (var side in sides)
            {
                var share = Count(open, side.X, side.Y, side.Width, side.Height) / (float) (side.Width * side.Height);
                openShare = MathF.Min(openShare, share);
            }

            var center = Origin + new Vector2i(inX + size.X / 2, inY + size.Y / 2);
            var distance = Nearest(center, hives);
            for (var i = 0; i < Tiers.Length; i++)
            {
                var tier = Tiers[i];
                if (blockedShare > tier.Blocked || coveredShare > tier.Covered || roughShare > tier.Rough ||
                    openShare < tier.Open || distance < tier.HiveDistance)
                    continue;

                sites[i].Add(Origin + new Vector2i(inX, inY));
                break;
            }
        }

        foreach (var tier in sites)
        {
            if (tier.Count > 0)
                return tier[random.Next(tier.Count)];
        }

        return null;
    }

    /// <summary>
    ///     Picks tiles for the disk terminals and the nuke: reachable, indoors where the planet allows it, out of the
    ///     way of traffic, and spread out from each other, the ship and the hive.
    /// </summary>
    public List<Vector2i> FindObjectives(int count, Box2i ship, IReadOnlyList<Vector2i> hives, IRobustRandom random)
    {
        var tiles = new List<Vector2i>();
        for (var i = 0; i < _tiles.Length; i++)
        {
            if (!_main[i])
                continue;

            var tile = Origin + new Vector2i(i % Width, i / Width);
            if (!ship.Contains(tile) && CanHoldObjective(tile))
                tiles.Add(tile);
        }

        random.Shuffle(tiles);
        var shipCenter = (ship.BottomLeft + ship.TopRight) / 2;

        // Wired rooms first, then any room, then open ground; each a little closer together than the last.
        var picked = new List<Vector2i>();
        foreach (var required in new[] { CrashTile.Covered | CrashTile.Wired, CrashTile.Covered, CrashTile.None })
        foreach (var spacing in new[] { 40f, 28f, 18f })
        {
            foreach (var tile in tiles)
            {
                if (picked.Count >= count)
                    return picked;

                if ((this[tile] & required) != required || (tile - shipCenter).Length < spacing ||
                    Nearest(tile, picked) < spacing || Nearest(tile, hives) < spacing)
                    continue;

                picked.Add(tile);
            }
        }

        foreach (var tile in tiles)
        {
            if (picked.Count >= count)
                break;

            if (!picked.Contains(tile))
                picked.Add(tile);
        }

        return picked;
    }

    private bool CanHoldObjective(Vector2i tile)
    {
        if ((this[tile] & (CrashTile.Occupied | CrashTile.Rough)) != 0)
            return false;

        // All eight tiles around it stay free, so the object can never plug a corridor or a doorway.
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            var other = tile + new Vector2i(x, y);
            if (!IsReachable(other) || (this[other] & CrashTile.Occupied) != 0)
                return false;
        }

        return true;
    }

    private static float Nearest(Vector2i tile, IReadOnlyList<Vector2i> others)
    {
        var nearest = float.MaxValue;
        foreach (var other in others)
        {
            nearest = MathF.Min(nearest, (tile - other).Length);
        }

        return nearest;
    }
}
