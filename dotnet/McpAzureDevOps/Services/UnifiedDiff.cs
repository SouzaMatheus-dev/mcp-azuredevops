using System.Text;

namespace McpAzureDevOps.Services;

public sealed record FileDiff(string Text, int Additions, int Deletions);

public static class UnifiedDiff
{
    private const int MaxEditDistance = 2000;

    private enum Op
    {
        Equal,
        Delete,
        Insert,
    }

    private readonly record struct Edit(Op Op, int A, int B);

    public static string[] SplitLines(string? content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return [];
        }

        var lines = content.Replace("\r\n", "\n").Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    public static FileDiff Create(string[] oldLines, string[] newLines, int contextLines = 3)
    {
        var edits = Compute(oldLines, newLines);
        var builder = new StringBuilder();
        var additions = 0;
        var deletions = 0;
        var index = 0;
        while (index < edits.Count)
        {
            var firstChange = edits.FindIndex(index, e => e.Op != Op.Equal);
            if (firstChange < 0)
            {
                break;
            }

            var start = Math.Max(index, firstChange - contextLines);
            var end = firstChange;
            var lastChange = firstChange;
            while (end < edits.Count)
            {
                if (edits[end].Op != Op.Equal)
                {
                    lastChange = end;
                }
                else if (end - lastChange > contextLines * 2)
                {
                    break;
                }

                end++;
            }

            end = Math.Min(edits.Count, lastChange + contextLines + 1);
            var hunk = edits.GetRange(start, end - start);
            var aStart = hunk[0].A;
            var bStart = hunk[0].B;
            var aLength = hunk.Count(e => e.Op != Op.Insert);
            var bLength = hunk.Count(e => e.Op != Op.Delete);
            builder.Append("@@ -").Append(Range(aStart, aLength)).Append(" +").Append(Range(bStart, bLength)).Append(" @@\n");
            foreach (var edit in hunk)
            {
                switch (edit.Op)
                {
                    case Op.Equal:
                        builder.Append(' ').Append(oldLines[edit.A]).Append('\n');
                        break;
                    case Op.Delete:
                        deletions++;
                        builder.Append('-').Append(oldLines[edit.A]).Append('\n');
                        break;
                    default:
                        additions++;
                        builder.Append('+').Append(newLines[edit.B]).Append('\n');
                        break;
                }
            }

            index = end;
        }

        return new FileDiff(builder.ToString(), additions, deletions);
    }

    private static string Range(int start, int length) => length == 0 ? $"{start},0" : $"{start + 1},{length}";

    private static List<Edit> Compute(string[] a, string[] b)
    {
        var prefix = 0;
        while (prefix < a.Length && prefix < b.Length && a[prefix] == b[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < a.Length - prefix && suffix < b.Length - prefix && a[a.Length - 1 - suffix] == b[b.Length - 1 - suffix])
        {
            suffix++;
        }

        var edits = new List<Edit>(a.Length + b.Length);
        for (var i = 0; i < prefix; i++)
        {
            edits.Add(new Edit(Op.Equal, i, i));
        }

        var middle = Myers(a, prefix, a.Length - suffix, b, prefix, b.Length - suffix) ?? Replace(prefix, a.Length - suffix, prefix, b.Length - suffix);
        edits.AddRange(middle);

        for (var i = 0; i < suffix; i++)
        {
            edits.Add(new Edit(Op.Equal, a.Length - suffix + i, b.Length - suffix + i));
        }

        return edits;
    }

    private static List<Edit> Replace(int aFrom, int aTo, int bFrom, int bTo)
    {
        var edits = new List<Edit>();
        for (var i = aFrom; i < aTo; i++)
        {
            edits.Add(new Edit(Op.Delete, i, bFrom));
        }

        for (var j = bFrom; j < bTo; j++)
        {
            edits.Add(new Edit(Op.Insert, aTo, j));
        }

        return edits;
    }

    private static List<Edit>? Myers(string[] a, int aFrom, int aTo, string[] b, int bFrom, int bTo)
    {
        var n = aTo - aFrom;
        var m = bTo - bFrom;
        if (n == 0 || m == 0)
        {
            return Replace(aFrom, aTo, bFrom, bTo);
        }

        var max = Math.Min(n + m, MaxEditDistance);
        var offset = max + 1;
        var v = new int[2 * max + 3];
        var trace = new List<int[]>();
        for (var d = 0; d <= max; d++)
        {
            var snapshot = new int[2 * d + 3];
            Array.Copy(v, offset - d - 1, snapshot, 0, snapshot.Length);
            trace.Add(snapshot);

            for (var k = -d; k <= d; k += 2)
            {
                var x = k == -d || (k != d && v[offset + k - 1] < v[offset + k + 1])
                    ? v[offset + k + 1]
                    : v[offset + k - 1] + 1;
                var y = x - k;
                while (x < n && y < m && a[aFrom + x] == b[bFrom + y])
                {
                    x++;
                    y++;
                }

                v[offset + k] = x;
                if (x >= n && y >= m)
                {
                    return Backtrack(trace, n, m, aFrom, bFrom);
                }
            }
        }

        return null;
    }

    private static List<Edit> Backtrack(List<int[]> trace, int n, int m, int aFrom, int bFrom)
    {
        var edits = new List<Edit>();
        var x = n;
        var y = m;
        for (var d = trace.Count - 1; d >= 0; d--)
        {
            var v = trace[d];
            int At(int k) => v[k + d + 1];
            var k = x - y;
            var prevK = k == -d || (k != d && At(k - 1) < At(k + 1)) ? k + 1 : k - 1;
            var prevX = At(prevK);
            var prevY = prevX - prevK;
            while (x > prevX && y > prevY)
            {
                x--;
                y--;
                edits.Add(new Edit(Op.Equal, aFrom + x, bFrom + y));
            }

            if (d > 0)
            {
                if (x == prevX)
                {
                    y--;
                    edits.Add(new Edit(Op.Insert, aFrom + x, bFrom + y));
                }
                else
                {
                    x--;
                    edits.Add(new Edit(Op.Delete, aFrom + x, bFrom + y));
                }
            }

            x = prevX;
            y = prevY;
        }

        edits.Reverse();
        return edits;
    }
}
