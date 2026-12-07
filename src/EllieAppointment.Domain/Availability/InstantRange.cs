namespace EllieAppointment.Domain.Availability;

/// <summary>A stretch of real time, end excluded. Always stored and compared in UTC.</summary>
public readonly record struct InstantRange
{
    public InstantRange(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start)
        {
            throw new ArgumentException($"A time range must end after it starts ({start:O} to {end:O}).", nameof(end));
        }

        Start = start.ToUniversalTime();
        End = end.ToUniversalTime();
    }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public bool Overlaps(InstantRange other) => Start < other.End && other.Start < End;

    public bool Contains(InstantRange other) => Start <= other.Start && other.End <= End;
}

/// <summary>
/// Set operations on lists of <see cref="InstantRange"/>. Each returns a normalized list: sorted, with overlapping
/// and touching ranges joined, so a shift that ends at midnight and the one that starts there become one.
/// </summary>
public static class InstantRanges
{
    public static IReadOnlyList<InstantRange> Normalize(IEnumerable<InstantRange> ranges)
    {
        var merged = new List<InstantRange>();
        foreach (var range in ranges.OrderBy(range => range.Start))
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                if (range.End > merged[^1].End)
                {
                    merged[^1] = new InstantRange(merged[^1].Start, range.End);
                }
            }
            else
            {
                merged.Add(range);
            }
        }

        return merged;
    }

    public static IReadOnlyList<InstantRange> Intersect(IEnumerable<InstantRange> first, IEnumerable<InstantRange> second)
    {
        var left = Normalize(first);
        var right = Normalize(second);
        var result = new List<InstantRange>();
        int leftIndex = 0, rightIndex = 0;
        while (leftIndex < left.Count && rightIndex < right.Count)
        {
            var start = Max(left[leftIndex].Start, right[rightIndex].Start);
            var end = Min(left[leftIndex].End, right[rightIndex].End);
            if (start < end)
            {
                result.Add(new InstantRange(start, end));
            }

            if (left[leftIndex].End < right[rightIndex].End)
            {
                leftIndex++;
            }
            else
            {
                rightIndex++;
            }
        }

        return result;
    }

    /// <summary>What is left of <paramref name="ranges"/> after taking away every part covered by <paramref name="removed"/>.</summary>
    public static IReadOnlyList<InstantRange> Subtract(IEnumerable<InstantRange> ranges, IEnumerable<InstantRange> removed)
    {
        var toRemove = Normalize(removed);
        var result = new List<InstantRange>();
        foreach (var range in Normalize(ranges))
        {
            var start = range.Start;
            foreach (var cut in toRemove.Where(cut => cut.Overlaps(range)))
            {
                if (cut.Start > start)
                {
                    result.Add(new InstantRange(start, cut.Start));
                }

                start = Max(start, cut.End);
            }

            if (start < range.End)
            {
                result.Add(new InstantRange(start, range.End));
            }
        }

        return result;
    }

    /// <summary>Whether one range of a normalized list holds all of <paramref name="needed"/>.</summary>
    public static bool Covers(IReadOnlyList<InstantRange> normalized, InstantRange needed)
    {
        int low = 0, high = normalized.Count - 1;

        // The last range starting at or before the needed start is the only one that can hold it.
        var candidate = -1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            if (normalized[middle].Start <= needed.Start)
            {
                candidate = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return candidate >= 0 && normalized[candidate].Contains(needed);
    }

    private static DateTimeOffset Max(DateTimeOffset first, DateTimeOffset second) => first > second ? first : second;

    private static DateTimeOffset Min(DateTimeOffset first, DateTimeOffset second) => first < second ? first : second;
}
