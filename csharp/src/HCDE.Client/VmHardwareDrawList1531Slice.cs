using DrawInfo = HCDE.Client.VmHardwareDrawInfo1525Slice.DrawInfo;

namespace HCDE.Client;

public sealed partial class VmHardwareDrawList1529Slice
{
    public enum GeometryKind { Flat, Wall, Sprite }
    public readonly record struct ClipSplit(float Bottom, float Top);

    public interface DrawHost : SortHost
    {
        void SetGeometryTiming(GeometryKind kind, bool start);
        void DrawFlat(DrawInfo info, Flat flat, bool translucent);
        void DrawWall(DrawInfo info, Wall wall, bool translucent);
        void DrawSprite(DrawInfo info, Sprite sprite, bool translucent);
        void MapVertexBuffer();
        void UnmapVertexBuffer();
        ClipSplit GetClipSplit();
        void SetClipSplit(ClipSplit split);
        void ClearClipSplit();
        void EnableClipDistance(int index, bool enabled);
    }

    public void SortWalls()
    {
        if (_items.Count < 2)
            return;
        _items.Sort(static (a, b) =>
        {
            var first = (Wall)a;
            var second = (Wall)b;
            var byTexture = first.TextureSortKey.CompareTo(second.TextureSortKey);
            return byTexture != 0 ? byTexture : (first.Flags & 3).CompareTo(second.Flags & 3);
        });
        Sorted = null;
    }

    public void SortFlats()
    {
        if (_items.Count < 2)
            return;
        _items.Sort(static (a, b) => ((Flat)a).TextureSortKey.CompareTo(((Flat)b).TextureSortKey));
        Sorted = null;
    }

    public void Draw(DrawInfo info, DrawHost host, bool translucent)
    {
        foreach (var item in _items)
            DoDraw(info, host, item, translucent);
    }

    public void DrawWalls(DrawInfo info, DrawHost host, bool translucent)
    {
        host.SetGeometryTiming(GeometryKind.Wall, true);
        try
        {
            foreach (var item in _items)
                host.DrawWall(info, (Wall)item, translucent);
        }
        finally
        {
            host.SetGeometryTiming(GeometryKind.Wall, false);
        }
    }

    public void DrawFlats(DrawInfo info, DrawHost host, bool translucent)
    {
        host.SetGeometryTiming(GeometryKind.Flat, true);
        try
        {
            foreach (var item in _items)
                host.DrawFlat(info, (Flat)item, translucent);
        }
        finally
        {
            host.SetGeometryTiming(GeometryKind.Flat, false);
        }
    }

    public void DrawSorted(DrawInfo info, DrawHost host, SortOptions options)
    {
        if (_items.Count == 0)
            return;
        if (Sorted is null)
        {
            host.MapVertexBuffer();
            try
            {
                Sort(options, host);
            }
            finally
            {
                host.UnmapVertexBuffer();
            }
        }

        host.ClearClipSplit();
        host.EnableClipDistance(1, true);
        host.EnableClipDistance(2, true);
        try
        {
            DrawSorted(info, host, Sorted!, options.ViewHeight);
        }
        finally
        {
            host.EnableClipDistance(1, false);
            host.EnableClipDistance(2, false);
            host.ClearClipSplit();
        }
    }

    private void DrawSorted(DrawInfo info, DrawHost host, Node head, double viewHeight)
    {
        var clips = host.GetClipSplit();
        var flat = _items[head.ItemIndex] as Flat;
        DrawChild(head.Left, far: true);
        for (Node? node = head; node is not null; node = node.Equal)
            DoDraw(info, host, _items[node.ItemIndex], translucent: true);
        DrawChild(head.Right, far: false);

        void DrawChild(Node? child, bool far)
        {
            if (child is null)
                return;
            try
            {
                if (flat is not null)
                {
                    var renderAbove = (flat.Height > viewHeight) == far;
                    host.SetClipSplit(renderAbove ? clips with { Bottom = flat.Height } : clips with { Top = flat.Height });
                }
                DrawSorted(info, host, child, viewHeight);
            }
            finally
            {
                host.SetClipSplit(clips);
            }
        }
    }

    private static void DoDraw(DrawInfo info, DrawHost host, Item item, bool translucent)
    {
        var kind = item switch
        {
            Flat => GeometryKind.Flat,
            Wall => GeometryKind.Wall,
            Sprite => GeometryKind.Sprite,
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };
        host.SetGeometryTiming(kind, true);
        try
        {
            switch (item)
            {
                case Flat flat: host.DrawFlat(info, flat, translucent); break;
                case Wall wall: host.DrawWall(info, wall, translucent); break;
                case Sprite sprite: host.DrawSprite(info, sprite, translucent); break;
            }
        }
        finally
        {
            host.SetGeometryTiming(kind, false);
        }
    }
}
