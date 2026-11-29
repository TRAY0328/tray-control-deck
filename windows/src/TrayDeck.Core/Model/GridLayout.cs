namespace TrayDeck.Core.Model;

/// <summary>
/// v2.1.0 flexible grid: a tile may occupy 1×1, 2×1, 1×2 or 2×2 cells. The engine owns the placement rules so the
/// tablet editor, the Studio editor and a preset import all resolve a collision the same way — a tile is moved to the
/// nearest free cell, never silently deleted and never stacked on top of another one.
///
/// Pure functions over <see cref="GridSpec"/> + tiles: the editors call them while dragging, the profile edit handler
/// calls <see cref="Normalize"/> once before saving.
/// </summary>
public static class GridLayout
{
    public const int MaxSpan = 2;
    public const int MinSpan = 1;
    public const int MaxColumns = 12;
    public const int MaxRows = 12;

    public static readonly (int rows, int cols)[] Sizes = [(1, 1), (2, 1), (1, 2), (2, 2)];

    public static bool IsAllowedSize(int rowSpan, int colSpan) =>
        rowSpan is >= MinSpan and <= MaxSpan && colSpan is >= MinSpan and <= MaxSpan;

    public static int ClampSpan(int span) => Math.Clamp(span, MinSpan, MaxSpan);

    /// <summary>Clamps a page grid to what the schema allows (1–12 cells each way).</summary>
    public static GridSpec SanitizeGrid(GridSpec? grid) => new()
    {
        Columns = Math.Clamp(grid?.Columns ?? 5, 1, MaxColumns),
        Rows = Math.Clamp(grid?.Rows ?? 3, 1, MaxRows),
    };

    public static bool Overlaps(Tile a, Tile b) =>
        a.TileId != b.TileId &&
        a.Row < b.Row + b.RowSpan && b.Row < a.Row + a.RowSpan &&
        a.Col < b.Col + b.ColSpan && b.Col < a.Col + a.ColSpan;

    public static bool InBounds(GridSpec g, int row, int col, int rowSpan, int colSpan) =>
        row >= 0 && col >= 0 && rowSpan >= MinSpan && colSpan >= MinSpan &&
        row + rowSpan <= g.Rows && col + colSpan <= g.Columns;

    /// <summary>True when the tile fits at the requested place without covering another tile.</summary>
    public static bool CanPlace(GridSpec g, IEnumerable<Tile> tiles, string tileId, int row, int col, int rowSpan, int colSpan)
    {
        if (!InBounds(g, row, col, rowSpan, colSpan)) return false;
        var probe = new Tile { TileId = tileId, Row = row, Col = col, RowSpan = rowSpan, ColSpan = colSpan };
        return tiles.All(t => !Overlaps(probe, t));
    }

    /// <summary>Reading-order first free cell for a tile of this size (row-major).</summary>
    public static (int Row, int Col)? FirstFree(GridSpec g, IEnumerable<Tile> tiles, string tileId, int rowSpan, int colSpan)
    {
        rowSpan = ClampSpan(rowSpan);
        colSpan = ClampSpan(colSpan);
        for (var r = 0; r + rowSpan <= g.Rows; r++)
            for (var c = 0; c + colSpan <= g.Columns; c++)
                if (CanPlace(g, tiles, tileId, r, c, rowSpan, colSpan)) return (r, c);
        return null;
    }

    /// <summary>Nearest free cell to a preferred point (used when a drop collides: the tile lands next to where it was released).</summary>
    public static (int Row, int Col)? NearestFree(GridSpec g, IEnumerable<Tile> tiles, string tileId, int wantRow, int wantCol, int rowSpan, int colSpan)
    {
        (int Row, int Col)? best = null;
        var bestDist = int.MaxValue;
        for (var r = 0; r + ClampSpan(rowSpan) <= g.Rows; r++)
            for (var c = 0; c + ClampSpan(colSpan) <= g.Columns; c++)
            {
                if (!CanPlace(g, tiles, tileId, r, c, ClampSpan(rowSpan), ClampSpan(colSpan))) continue;
                var d = Math.Abs(r - wantRow) * 3 + Math.Abs(c - wantCol);
                if (d >= bestDist) continue;
                bestDist = d;
                best = (r, c);
            }
        return best;
    }

    /// <summary>
    /// Makes a whole page valid: allowed sizes, inside the grid, no overlaps. Tiles keep their order; a colliding tile
    /// moves to the nearest free cell for its size, shrinking to fit when the page is crowded. When the page is full the
    /// grid grows by a row (up to 12) before anything is dropped — and if even that fails the tile stays where it is so
    /// <see cref="ProfileValidator"/> can report it instead of the engine hiding a button.
    /// </summary>
    public static GridNormalization Normalize(GridSpec grid, IList<Tile> tiles)
    {
        var g = SanitizeGrid(grid);
        var changed = new List<string>();
        var unplaced = new List<string>();
        var placed = new List<Tile>();

        foreach (var t in tiles.OrderBy(t => t.Row).ThenBy(t => t.Col).ThenBy(t => t.TileId, StringComparer.Ordinal))
        {
            var rs = ClampSpan(t.RowSpan);
            var cs = ClampSpan(t.ColSpan);
            var row = Math.Clamp(t.Row, 0, Math.Max(0, g.Rows - rs));
            var col = Math.Clamp(t.Col, 0, Math.Max(0, g.Columns - cs));

            if (rs != t.RowSpan || cs != t.ColSpan || row != t.Row || col != t.Col) changed.Add(t.TileId);
            t.RowSpan = rs; t.ColSpan = cs;

            if (CanPlace(g, placed, t.TileId, row, col, rs, cs))
            {
                t.Row = row; t.Col = col;
                placed.Add(t);
                continue;
            }

            var spot = FirstFree(g, placed, t.TileId, rs, cs) ?? NearestFree(g, placed, t.TileId, row, col, rs, cs);
            // Shrink (2×2 → 2×1 → 1×1) only when the full-size slot really does not exist.
            if (spot is null)
                foreach (var (prs, pcs) in new[] { (Math.Min(rs, 2), 1), (1, Math.Min(cs, 2)), (1, 1) })
                {
                    if (prs == rs && pcs == cs) continue;
                    spot = FirstFree(g, placed, t.TileId, prs, pcs);
                    if (spot is null) continue;
                    rs = prs; cs = pcs; t.RowSpan = rs; t.ColSpan = cs;
                    break;
                }
            if (spot is null)
            {
                // Grow the page rather than drop a button.
                while (spot is null && g.Rows < MaxRows)
                {
                    g.Rows++;
                    spot = FirstFree(g, placed, t.TileId, rs, cs);
                }
            }
            if (spot is null)
            {
                unplaced.Add(t.TileId);
                t.Row = row; t.Col = col;
                placed.Add(t);
                continue;
            }
            t.Row = spot.Value.Row; t.Col = spot.Value.Col;
            placed.Add(t);
            if (!changed.Contains(t.TileId)) changed.Add(t.TileId);
        }

        if (g.Rows != grid.Rows || g.Columns != grid.Columns) { grid.Rows = g.Rows; grid.Columns = g.Columns; changed.Add("grid"); }
        return new GridNormalization(changed, unplaced, g.Rows, g.Columns);
    }

    /// <summary>Moves a tile; with <paramref name="swap"/> a single blocking tile trades places (the Studio's behaviour).</summary>
    public static bool Move(GridSpec g, IList<Tile> tiles, string tileId, int row, int col, bool swap = true)
    {
        var t = tiles.FirstOrDefault(x => x.TileId == tileId);
        if (t is null) return false;
        if (t.Row == row && t.Col == col) return true;
        if (!InBounds(g, row, col, t.RowSpan, t.ColSpan)) return false;
        var blocks = tiles.Where(o => Overlaps(new Tile { TileId = t.TileId, Row = row, Col = col, RowSpan = t.RowSpan, ColSpan = t.ColSpan }, o)).ToList();
        if (blocks.Count == 0) { t.Row = row; t.Col = col; return true; }
        if (!swap || blocks.Count != 1) return false;
        var other = blocks[0];
        var (orow, ocol) = (other.Row, other.Col);
        other.Row = t.Row; other.Col = t.Col;
        if (!InBounds(g, other.Row, other.Col, other.RowSpan, other.ColSpan))
        {
            var back = FirstFree(g, tiles.Where(x => x.TileId != other.TileId), other.TileId, other.RowSpan, other.ColSpan);
            if (back is null) { other.Row = orow; other.Col = ocol; return false; }
            (other.Row, other.Col) = back.Value;
        }
        t.Row = row; t.Col = col;
        return true;
    }

    /// <summary>Resizes a tile to one of the allowed sizes; false when the space is taken (the editor then nudges it).</summary>
    public static bool Resize(GridSpec g, IList<Tile> tiles, string tileId, int rowSpan, int colSpan, bool relocate = true)
    {
        var t = tiles.FirstOrDefault(x => x.TileId == tileId);
        if (t is null || !IsAllowedSize(rowSpan, colSpan)) return false;
        if (CanPlace(g, tiles.Where(x => x.TileId != t.TileId), t.TileId, t.Row, t.Col, rowSpan, colSpan))
        {
            t.RowSpan = rowSpan; t.ColSpan = colSpan;
            return true;
        }
        if (!relocate) return false;
        var spot = NearestFree(g, tiles.Where(x => x.TileId != t.TileId), t.TileId, t.Row, t.Col, rowSpan, colSpan);
        if (spot is null) return false;
        t.RowSpan = rowSpan; t.ColSpan = colSpan; t.Row = spot.Value.Row; t.Col = spot.Value.Col;
        return true;
    }
}

public sealed record GridNormalization(IReadOnlyList<string> Changed, IReadOnlyList<string> Unplaced, int Rows, int Columns)
{
    public bool Ok => Unplaced.Count == 0;
}
