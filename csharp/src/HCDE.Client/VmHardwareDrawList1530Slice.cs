using System.Numerics;

namespace HCDE.Client;

public sealed partial class VmHardwareDrawList1529Slice
{
    private const float SideTolerance = .0005f;

    [Flags]
    public enum SpriteActor
    {
        ForceY = 1, ForceXY = 2, NoFaceCamera = 4, FaceCamera = 8, Roll = 16, Wall = 32, Flat = 64,
        RollCenter = 128, AngledRoll = 256, Isometric = 512, NoDynamicLighting = 1024
    }

    public sealed record SortOptions(double ViewHeight, bool ReverseSpriteTies, int BillboardMode = 0,
        bool BillboardParticles = false, bool BillboardFacesCamera = false, bool ForceCameraBillboardPreference = false);

    public interface SortHost : Host
    {
        bool BuffersArePersistent { get; }
        Sprite CreateSpriteVertices(Sprite sprite);
    }

    public Node? Sorted { get; private set; }

    public Node? Sort(SortOptions options, SortHost host)
    {
        var head = MakeSortList();
        Sorted = head is null ? null : DoSort(head, options, host);
        return Sorted;
    }

    private Node DoSort(Node head, SortOptions options, SortHost host)
    {
        var plane = FindSortPlane(head);
        var pivot = plane ?? FindSortWall(head);
        if (pivot is null)
            return SortSpriteList(head, options.ReverseSpriteTies);

        var remaining = ReferenceEquals(pivot, head) ? head.Next : head;
        pivot.UnlinkFromChain();
        for (var candidate = remaining; candidate is not null;)
        {
            var next = candidate.Next;
            if (plane is not null)
            {
                switch (_items[candidate.ItemIndex])
                {
                    case Flat: SortPlaneIntoPlane(pivot, candidate); break;
                    case Wall: SortWallIntoPlane(pivot, candidate, (float)options.ViewHeight, host); break;
                    case Sprite: SortSpriteIntoPlane(pivot, candidate, (float)options.ViewHeight, host.HasClipPlanes); break;
                }
            }
            else
            {
                switch (_items[candidate.ItemIndex])
                {
                    case Wall: SortWallIntoWall(pivot, candidate, host); break;
                    case Sprite: SortSpriteIntoWall(pivot, candidate, options, host); break;
                }
            }
            candidate = next;
        }

        if (pivot.Left is { } left)
            pivot.Left = DoSort(left, options, host);
        if (pivot.Right is { } right)
            pivot.Right = DoSort(right, options, host);
        return pivot;
    }

    public void SortWallIntoWall(Node partition, Node node, Host host)
    {
        var wall = (Wall)_items[partition.ItemIndex];
        var candidate = (Wall)_items[node.ItemIndex];
        var first = PointOnSide(wall, candidate.First);
        var second = PointOnSide(wall, candidate.Second);
        if (Coplanar(first, second))
        {
            if (candidate.FogBoundary == wall.FogBoundary)
                partition.AddToEqual(node);
            else if (candidate.FogBoundary)
                partition.AddToRight(node);
            else
                partition.AddToLeft(node);
        }
        else if (first < SideTolerance && second < SideTolerance)
        {
            partition.AddToLeft(node);
        }
        else if (first > -SideTolerance && second > -SideTolerance)
        {
            partition.AddToRight(node);
        }
        else
        {
            var ratio = Intersection(candidate.First, candidate.Second, wall);
            var position = new Vector2(Interpolate(candidate.First.X, candidate.Second.X, ratio),
                Interpolate(candidate.First.Y, candidate.Second.Y, ratio));
            var u = Interpolate(candidate.Texture.UpperLeft.X, candidate.Texture.UpperRight.X, ratio);
            var top = Interpolate(candidate.Top.X, candidate.Top.Y, ratio);
            var bottom = Interpolate(candidate.Bottom.X, candidate.Bottom.Y, ratio);
            var fraction = Interpolate(candidate.LeftFraction, candidate.RightFraction, ratio);
            var firstHalf = candidate with
            {
                Second = position, RightFraction = fraction, Top = new(candidate.Top.X, top),
                Bottom = new(candidate.Bottom.X, bottom), Texture = WithRightU(candidate.Texture, u),
                Lightmap = WithRightU(candidate.Lightmap, u), VertexCount = 0
            };
            var secondHalf = candidate with
            {
                First = position, LeftFraction = fraction, Top = new(top, candidate.Top.Y),
                Bottom = new(bottom, candidate.Bottom.Y), Texture = WithLeftU(candidate.Texture, u),
                Lightmap = WithLeftU(candidate.Lightmap, u), VertexCount = 0
            };
            _items[node.ItemIndex] = host.MakeWallVertices(firstHalf, noSplit: false);
            _items.Add(host.MakeWallVertices(secondHalf, noSplit: false));
            AttachSplit(partition, node, first);
        }
    }

    public void SortSpriteIntoWall(Node partition, Node node, SortOptions options, SortHost host)
    {
        var wall = (Wall)_items[partition.ItemIndex];
        var sprite = (Sprite)_items[node.ItemIndex];
        var first = PointOnSide(wall, sprite.First);
        var second = PointOnSide(wall, sprite.Second);
        if (Coplanar(first, second))
        {
            if (wall.FogBoundary)
                partition.AddToLeft(node);
            else
                partition.AddToEqual(node);
        }
        else if (first < SideTolerance && second < SideTolerance)
        {
            partition.AddToLeft(node);
        }
        else if (first > -SideTolerance && second > -SideTolerance)
        {
            partition.AddToRight(node);
        }
        else
        {
            var flags = sprite.Actor.GetValueOrDefault();
            var xyBillboard = (sprite.Particle && options.BillboardParticles) ||
                ((flags & SpriteActor.ForceY) == 0 && (options.BillboardMode == 1 || (flags & SpriteActor.ForceXY) != 0));
            var facingCamera = options.ForceCameraBillboardPreference ? options.BillboardFacesCamera :
                (options.BillboardFacesCamera && sprite.Actor.HasValue && (flags & SpriteActor.NoFaceCamera) == 0) ||
                (flags & SpriteActor.FaceCamera) != 0;
            var rotated = (flags & (SpriteActor.Roll | SpriteActor.Wall | SpriteActor.Flat)) != 0;
            if (xyBillboard || facingCamera || rotated)
            {
                if (PointOnSide(wall, sprite.Center) < 0)
                    partition.AddToLeft(node);
                else
                    partition.AddToRight(node);
                return;
            }

            var ratio = Intersection(sprite.First, sprite.Second, wall);
            var position = new Vector2(Interpolate(sprite.First.X, sprite.Second.X, ratio),
                Interpolate(sprite.First.Y, sprite.Second.Y, ratio));
            var u = Interpolate(sprite.ULeft, sprite.URight, ratio);
            var firstHalf = sprite with { Second = position, URight = u };
            var secondHalf = sprite with { First = position, ULeft = u };
            if (host.BuffersArePersistent)
            {
                firstHalf = firstHalf with { VertexIndex = -1 };
                secondHalf = secondHalf with { VertexIndex = -1 };
            }
            else
            {
                secondHalf = host.CreateSpriteVertices(secondHalf);
                firstHalf = host.CreateSpriteVertices(firstHalf);
            }
            _items[node.ItemIndex] = firstHalf;
            _items.Add(secondHalf);
            AttachSplit(partition, node, first);
        }
    }

    private void AttachSplit(Node partition, Node original, float firstSide)
    {
        var second = GetNewNode(_items.Count - 1);
        partition.AddToLeft(firstSide > 0 ? second : original);
        partition.AddToRight(firstSide > 0 ? original : second);
    }

    private Node SortSpriteList(Node head, bool reverseTies)
    {
        var parent = head.Parent;
        var chain = new List<Node>();
        for (Node? node = head; node is not null; node = node.Next)
            chain.Add(node);
        // OrderBy preserves the native stable sort for identical keys.
        var sorted = chain.OrderBy(node => node, Comparer<Node>.Create((a, b) => CompareSprites(a, b, reverseTies))).ToArray();
        foreach (var node in sorted)
        {
            node.Next = null;
            if (parent is not null)
                parent.Equal = node;
            parent = node;
        }
        return sorted[0];
    }

    private int CompareSprites(Node first, Node second, bool reverseTies)
    {
        var a = (Sprite)_items[first.ItemIndex];
        var b = (Sprite)_items[second.ItemIndex];
        if (a.Depth < b.Depth)
            return 1;
        if (a.Depth > b.Depth)
            return -1;
        return reverseTies ? b.Index.CompareTo(a.Index) : a.Index.CompareTo(b.Index);
    }

    private static bool Coplanar(float first, float second) =>
        MathF.Abs(first) < SideTolerance && MathF.Abs(second) < SideTolerance;

    private static float PointOnSide(Wall wall, Vector2 point)
    {
        var delta = wall.Second - wall.First;
        var relative = point - wall.First;
        return -(relative.Y * delta.X - relative.X * delta.Y);
    }

    private static double Intersection(Vector2 first, Vector2 second, Wall wall)
    {
        var a = first - wall.First;
        var b = second - first;
        var c = wall.Second - wall.First;
        return (a.Y * c.X - a.X * c.Y) / (b.X * c.Y - b.Y * c.X);
    }

    private static float Interpolate(float first, float second, double ratio) => (float)(first + ratio * (second - first));

    private static Quad WithLeftU(Quad uv, float u) => uv with
    {
        LowerLeft = new(u, uv.LowerLeft.Y), UpperLeft = new(u, uv.UpperLeft.Y)
    };

    private static Quad WithRightU(Quad uv, float u) => uv with
    {
        LowerRight = new(u, uv.LowerRight.Y), UpperRight = new(u, uv.UpperRight.Y)
    };
}
