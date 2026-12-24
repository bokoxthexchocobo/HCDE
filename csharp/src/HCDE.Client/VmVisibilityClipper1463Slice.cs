namespace HCDE.Client;

/// <summary>Angular occlusion ranges and protected portal silhouettes.</summary>
public sealed class VmVisibilityClipper1463Slice
{
    public readonly record struct AngleRange(uint Start, uint End);

    private static uint generation;
    private readonly List<AngleRange> ranges = [];
    private AngleRange[] silhouette = [];

    public VmVisibilityClipper1463Slice()
    {
        Interlocked.Increment(ref generation);
        Ranges = ranges.AsReadOnly();
    }

    public static uint Generation => Volatile.Read(ref generation);
    public IReadOnlyList<AngleRange> Ranges { get; }
    public bool Blocked { get; set; }

    public void Clear()
    {
        Blocked = false;
        ranges.Clear();
        silhouette = [];
        Interlocked.Increment(ref generation);
    }

    public void SetSilhouette()
    {
        if (silhouette.Length == 0)
            silhouette = ranges.ToArray();
    }

    public bool IsVisible(uint start, uint end) => start > end
        ? IsRangeVisible(start, uint.MaxValue) || IsRangeVisible(0, end)
        : IsRangeVisible(start, end);

    public void Add(uint start, uint end)
    {
        if (start > end)
        {
            AddRange(start, uint.MaxValue);
            AddRange(0, end);
        }
        else
        {
            AddRange(start, end);
        }
    }

    public void Remove(uint start, uint end)
    {
        if (start > end)
        {
            RemoveRange(start, uint.MaxValue);
            RemoveRange(0, end);
        }
        else
        {
            RemoveRange(start, end);
        }
    }

    private bool IsRangeVisible(uint start, uint end)
    {
        if (end == 0 && ranges.Count != 0 && ranges[0].Start == 0) return false;
        foreach (var range in ranges)
        {
            if (range.Start >= end) break;
            if (start >= range.Start && end <= range.End) return false;
        }
        return true;
    }

    private void AddRange(uint start, uint end)
    {
        var first = 0;
        while (first < ranges.Count && ranges[first].End < start)
            first++;

        // Apply native containment before merging touching endpoints.
        for (var index = first; index < ranges.Count && ranges[index].Start < end;)
        {
            var range = ranges[index];
            if (range.Start >= start && range.End <= end)
                ranges.RemoveAt(index);
            else if (range.Start <= start && range.End >= end)
                return;
            else
                index++;
        }

        var last = first;
        while (last < ranges.Count && ranges[last].Start <= end)
        {
            var range = ranges[last++];
            start = Math.Min(start, range.Start);
            end = Math.Max(end, range.End);
        }

        if (last == first)
        {
            ranges.Insert(first, new(start, end));
            return;
        }
        ranges[first] = new(start, end);
        if (last > first + 1)
            ranges.RemoveRange(first + 1, last - first - 1);
    }

    private void RemoveRange(uint start, uint end)
    {
        if (silhouette.Length != 0)
        {
            var index = 0;
            while (index < silhouette.Length && silhouette[index].End <= start)
                index++;
            if (index < silhouette.Length && silhouette[index].Start <= start)
            {
                if (silhouette[index].End >= end) return;
                start = silhouette[index++].End;
            }
            while (index < silhouette.Length && silhouette[index].Start < end)
            {
                var protectedRange = silhouette[index++];
                RemoveUnprotectedRange(start, protectedRange.Start);
                start = protectedRange.End;
            }
            if (start >= end) return;
        }
        RemoveUnprotectedRange(start, end);
    }

    private void RemoveUnprotectedRange(uint start, uint end)
    {
        for (var index = 0; index < ranges.Count && ranges[index].Start < end;)
        {
            var range = ranges[index];
            if (range.Start >= start && range.End <= end)
                ranges.RemoveAt(index);
            else
                index++;
        }

        for (var index = 0; index < ranges.Count; index++)
        {
            var range = ranges[index];
            if (range.Start >= start && range.Start <= end)
            {
                ranges[index] = range with { Start = end };
                break;
            }
            if (range.End >= start && range.End <= end)
            {
                ranges[index] = range with { End = start };
            }
            else if (range.Start < start && range.End > end)
            {
                ranges[index] = range with { End = start };
                ranges.Insert(index + 1, range with { Start = end });
                break;
            }
        }
    }
}
