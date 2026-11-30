using System.Text;

namespace AccessibleDocWriter.Core.Model;

/// <summary>How a table's columns get their widths.</summary>
public enum TableWidth
{
    /// <summary>All columns the same, the table as wide as the text.</summary>
    Even,

    /// <summary>Each column as wide as its content needs; what is left over is shared out, so the table is as wide as the text.</summary>
    FitFull,

    /// <summary>Each column as wide as its content needs, and the table no wider than that.</summary>
    FitOwn,
}

public enum CellAlign
{
    Left,
    Center,
    Right,
}

/// <summary>
/// A simple table: rows of cells, every row with the same number of cells, at most ten in a row.
/// The first row is the header row, always; the first column can be a header column as well. A
/// cell holds one piece of text with the looks a paragraph's text has. There are no merged cells,
/// no tables within tables and nothing but text in a cell: those are what make tables unreadable
/// for a screen reader, and a table with them is not this kind of table.
/// </summary>
public sealed class DocTable
{
    public const int MostColumns = 10;

    /// <summary>What the table shows, said above it; empty for none.</summary>
    public string Caption { get; set; } = string.Empty;

    /// <summary>True when the first column names its rows (the teams, say), as the first row names the columns.</summary>
    public bool HeaderColumn { get; set; }

    public TableWidth Width { get; set; } = TableWidth.FitFull;

    /// <summary>How each column's text is set; its count is the number of columns.</summary>
    public List<CellAlign> Columns { get; set; } = [];

    /// <summary>The rows, each a list of cells, each cell its text.</summary>
    public List<List<List<Inline>>> Rows { get; set; } = [];

    public int ColumnCount => Columns.Count;

    /// <summary>A table of a size, with empty cells.</summary>
    public static DocTable Create(int columns, int rows)
    {
        columns = Math.Clamp(columns, 1, MostColumns);
        var table = new DocTable { Columns = Enumerable.Repeat(CellAlign.Left, columns).ToList() };
        for (int r = 0; r < Math.Max(1, rows); r++)
        {
            table.Rows.Add(Enumerable.Range(0, columns).Select(_ => new List<Inline>()).ToList());
        }

        return table;
    }

    /// <summary>A table from plain texts, row by row; the first row is the header row.</summary>
    public static DocTable Of(params string[][] rows)
    {
        var table = Create(rows.Max(r => r.Length), rows.Length);
        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < rows[r].Length; c++)
            {
                if (rows[r][c].Length > 0)
                {
                    table.Rows[r][c].Add(new Inline(rows[r][c]));
                }
            }
        }

        return table;
    }

    public static string TextOf(List<Inline> cell) => string.Concat(cell.Where(i => !i.IsNote).Select(i => i.Text));

    /// <summary>True for a cell of the header row or of the header column.</summary>
    public bool IsHeader(int row, int column) => row == 0 || (HeaderColumn && column == 0);

    /// <summary>
    /// Makes the table regular: at most ten columns, every row as long as the table is wide (short
    /// rows get empty cells, long ones lose what is beyond), every cell's runs joined, no footnotes.
    /// </summary>
    public void Tidy()
    {
        int columns = Math.Clamp(Math.Max(Columns.Count, Rows.Count == 0 ? 0 : Rows.Max(r => r.Count)), 1, MostColumns);
        while (Columns.Count < columns)
        {
            Columns.Add(CellAlign.Left);
        }

        if (Columns.Count > columns)
        {
            Columns.RemoveRange(columns, Columns.Count - columns);
        }

        foreach (var row in Rows)
        {
            while (row.Count < columns)
            {
                row.Add([]);
            }

            if (row.Count > columns)
            {
                row.RemoveRange(columns, row.Count - columns);
            }

            for (int c = 0; c < row.Count; c++)
            {
                var cell = Inline.Tidy(row[c], notes: false);
                if (cell.Count > 0)
                {
                    cell[0].Text = cell[0].Text.TrimStart();
                    cell[^1].Text = cell[^1].Text.TrimEnd();
                }

                row[c] = Inline.Tidy(cell, notes: false);
            }
        }

        Caption = (Caption ?? string.Empty).Trim();
    }

    public DocTable Clone() => new()
    {
        Caption = Caption,
        HeaderColumn = HeaderColumn,
        Width = Width,
        Columns = [.. Columns],
        Rows = Rows.Select(row => row.Select(cell => cell.Select(i => i.Clone()).ToList()).ToList()).ToList(),
    };

    /// <summary>Everything the table says, for comparing two documents.</summary>
    internal void Describe(StringBuilder sb, Action<IEnumerable<Inline>> runs)
    {
        sb.Append("T|").Append(Caption).Append('|').Append(HeaderColumn).Append('|').Append(Width).Append('|').Append(string.Join(',', Columns)).Append('\n');
        foreach (var row in Rows)
        {
            foreach (var cell in row)
            {
                runs(cell);
                sb.Append('\u0005');
            }

            sb.Append('\u0006');
        }
    }
}
