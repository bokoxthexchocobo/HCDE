namespace HCDE.Client;

/// <summary>Tracks the half-open pixel spans and optional color storage for voxel rendering.</summary>
public sealed class VmSwVoxelCoverage1492Slice
{
    public readonly record struct Span(int Start, int Stop);

    public sealed class CoverageBuffer
    {
        private struct Node
        {
            public int Start;
            public int Stop;
            public int Next;
        }

        private readonly int[] _heads;
        private Node[] _nodes = new Node[16];
        private int _count;
        private int _free;

        public CoverageBuffer(int columns)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(columns);
            _heads = new int[columns];
        }

        public int Columns => _heads.Length;

        public void Clear()
        {
            Array.Clear(_heads);
            _count = 0;
            _free = 0;
        }

        public void InsertSpan(int column, int start, int stop)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, stop);
            var previous = 0;
            var current = _heads[column];
            while (current != 0 && _nodes[current].Stop < start)
            {
                previous = current;
                current = _nodes[current].Next;
            }

            if (current == 0 || _nodes[current].Start > stop)
            {
                var index = AllocateSpan();
                _nodes[index] = new Node { Start = start, Stop = stop, Next = current };
                if (previous == 0)
                    _heads[column] = index;
                else
                    _nodes[previous].Next = index;
                return;
            }

            ref var merged = ref _nodes[current];
            merged.Start = Math.Min(merged.Start, start);
            merged.Stop = Math.Max(merged.Stop, stop);
            while (merged.Next != 0 && _nodes[merged.Next].Start <= merged.Stop)
            {
                var next = merged.Next;
                merged.Stop = Math.Max(merged.Stop, _nodes[next].Stop);
                merged.Next = _nodes[next].Next;
                _nodes[next].Next = _free;
                _free = next;
            }
        }

        public IEnumerable<Span> GetSpans(int column)
        {
            for (var index = _heads[column]; index != 0; index = _nodes[index].Next)
                yield return new Span(_nodes[index].Start, _nodes[index].Stop);
        }

        private int AllocateSpan()
        {
            if (_free != 0)
            {
                var index = _free;
                _free = _nodes[index].Next;
                return index;
            }

            if (_count == _nodes.Length - 1)
                Array.Resize(ref _nodes, checked(_nodes.Length * 2));
            return ++_count;
        }
    }

    private int _colorHeight;

    public CoverageBuffer? Coverage { get; private set; }
    public byte[]? ColorBuffer { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    public void CheckOffscreenBuffer(int width, int height, bool spansOnly)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);

        var columnsChanged = Coverage?.Columns != width;
        var coverage = columnsChanged ? new CoverageBuffer(width) : Coverage!;
        var color = columnsChanged ? null : ColorBuffer;
        if (!spansOnly && (color is null || _colorHeight != height))
        {
            color = new byte[checked(width * height * 4)];
            _colorHeight = height;
        }

        coverage.Clear();
        Coverage = coverage;
        ColorBuffer = color;
        Width = width;
        Height = height;
    }

    public void Deinitialize()
    {
        Coverage = null;
        ColorBuffer = null;
        Width = 0;
        Height = 0;
        _colorHeight = 0;
    }
}
