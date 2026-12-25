using System.Numerics;

namespace HCDE.Client;

/// <summary>Builds hardware draw-list sort chains and partitions them around horizontal planes.</summary>
public sealed partial class VmHardwareDrawList1529Slice
{
    private readonly List<Item> _items = [];
    private readonly List<Node> _nodes = [];
    private int _usedNodes;

    public abstract record Item
    {
        public object? RenderData { get; init; }
    }
    public sealed record Flat(float Height, bool Ceiling) : Item
    {
        public int TextureSortKey { get; init; }
    }
    public sealed record Wall(Vector2 First, Vector2 Second, Vector2 Top, Vector2 Bottom, Quad Texture,
        Quad Lightmap, float ViewDistance, int VertexCount) : Item
    {
        public bool FogBoundary { get; init; }
        public float LeftFraction { get; init; }
        public float RightFraction { get; init; } = 1;
        public int TextureSortKey { get; init; }
        public int Flags { get; init; }
    }
    public sealed record Sprite(Vector2 First, Vector2 Second, float Z1, float Z2, float VTop, float VBottom,
        bool Model) : Item
    {
        public Vector2 Center { get; init; }
        public float ULeft { get; init; }
        public float URight { get; init; } = 1;
        public float Depth { get; init; }
        public int Index { get; init; }
        public int VertexIndex { get; init; } = -1;
        public bool Particle { get; init; }
        public SpriteActor? Actor { get; init; }
    }

    public readonly record struct Quad(Vector2 LowerLeft, Vector2 UpperLeft, Vector2 UpperRight, Vector2 LowerRight)
    {
        public Quad WithTopV(float value) => this with
        {
            UpperLeft = new(UpperLeft.X, value),
            UpperRight = new(UpperRight.X, value)
        };

        public Quad WithBottomV(float value) => this with
        {
            LowerLeft = new(LowerLeft.X, value),
            LowerRight = new(LowerRight.X, value)
        };
    }

    public interface Host
    {
        bool HasClipPlanes { get; }
        Wall MakeWallVertices(Wall wall, bool noSplit);
    }

    public sealed class Node
    {
        internal Node() { }
        public int ItemIndex { get; internal set; }
        public Node? Parent { get; internal set; }
        public Node? Next { get; internal set; }
        public Node? Left { get; internal set; }
        public Node? Equal { get; internal set; }
        public Node? Right { get; internal set; }

        internal void UnlinkFromChain()
        {
            if (Parent is not null)
                Parent.Next = Next;
            if (Next is not null)
                Next.Parent = Parent;
            Parent = Next = null;
        }

        internal void Link(Node? hook)
        {
            if (hook is not null)
            {
                Parent = hook.Parent;
                hook.Parent = this;
            }
            Next = hook;
            if (Parent is not null)
                Parent.Next = this;
        }

        internal void AddToEqual(Node child)
        {
            child.UnlinkFromChain();
            child.Equal = Equal;
            Equal = child;
        }

        internal void AddToLeft(Node child)
        {
            child.UnlinkFromChain();
            child.Link(Left);
            Left = child;
        }

        internal void AddToRight(Node child)
        {
            child.UnlinkFromChain();
            child.Link(Right);
            Right = child;
        }
    }

    public IReadOnlyList<Item> Items => _items;

    public void Add(Item item) => _items.Add(item);

    public void Reset()
    {
        Sorted = null;
        _usedNodes = 0;
        _items.Clear();
    }

    public Node? MakeSortList()
    {
        Sorted = null;
        _usedNodes = 0;
        Node? head = null;
        Node? previous = null;
        for (var index = 0; index < _items.Count; index++)
        {
            var node = GetNewNode(index);
            node.Parent = previous;
            if (previous is null)
                head = node;
            else
                previous.Next = node;
            previous = node;
        }
        return head;
    }

    private Node GetNewNode(int itemIndex)
    {
        if (_usedNodes == _nodes.Count)
            _nodes.Add(new());
        var node = _nodes[_usedNodes++];
        node.ItemIndex = itemIndex;
        node.Parent = node.Next = node.Left = node.Right = node.Equal = null;
        return node;
    }

    public Node? FindSortPlane(Node? head)
    {
        for (var node = head; node is not null; node = node.Next)
        {
            if (_items[node.ItemIndex] is Flat)
                return node;
        }
        return null;
    }

    public Node? FindSortWall(Node? head)
    {
        var farthest = -float.MaxValue;
        var nearest = float.MaxValue;
        for (var node = head; node is not null; node = node.Next)
        {
            if (_items[node.ItemIndex] is Wall wall)
            {
                if (wall.ViewDistance > farthest)
                    farthest = wall.ViewDistance;
                if (wall.ViewDistance < nearest)
                    nearest = wall.ViewDistance;
            }
        }
        if (farthest == int.MinValue)
            return null;

        var midpoint = (farthest + nearest) / 2;
        Node? best = null;
        var bestDistance = float.MaxValue;
        for (var node = head; node is not null; node = node.Next)
        {
            if (_items[node.ItemIndex] is Wall wall)
            {
                var distance = MathF.Abs(wall.ViewDistance - midpoint);
                if (best is null || distance < bestDistance)
                {
                    best = node;
                    bestDistance = distance;
                }
            }
        }
        return best;
    }

    public void SortPlaneIntoPlane(Node partition, Node item)
    {
        var plane = (Flat)_items[partition.ItemIndex];
        var candidate = (Flat)_items[item.ItemIndex];
        if (plane.Height == candidate.Height)
            partition.AddToEqual(item);
        else if ((plane.Height < candidate.Height && plane.Ceiling) ||
            (plane.Height > candidate.Height && !plane.Ceiling))
            partition.AddToLeft(item);
        else
            partition.AddToRight(item);
    }

    public void SortWallIntoPlane(Node partition, Node item, float viewHeight, Host host)
    {
        var height = ((Flat)_items[partition.ItemIndex]).Height;
        var wall = (Wall)_items[item.ItemIndex];
        var ceiling = height > viewHeight;
        if ((wall.Top.X > height || wall.Top.Y > height) && (wall.Bottom.X < height || wall.Bottom.Y < height))
        {
            var other = wall with { };
            if (!host.HasClipPlanes)
            {
                var v = InterpolateV(wall.Texture, wall, height);
                var lmV = InterpolateV(wall.Lightmap, wall, height);
                var cut = new Vector2(height);
                wall = wall with { VertexCount = 0 };
                if (!ceiling)
                {
                    wall = wall with { Top = cut, Texture = wall.Texture.WithTopV(v), Lightmap = wall.Lightmap.WithTopV(lmV) };
                    other = other with { Bottom = cut, Texture = other.Texture.WithBottomV(v), Lightmap = other.Lightmap.WithBottomV(lmV) };
                }
                else
                {
                    wall = wall with { Bottom = cut, Texture = wall.Texture.WithBottomV(v), Lightmap = wall.Lightmap.WithBottomV(lmV) };
                    other = other with { Top = cut, Texture = other.Texture.WithTopV(v), Lightmap = other.Lightmap.WithTopV(lmV) };
                }
                other = host.MakeWallVertices(other, noSplit: false);
                wall = host.MakeWallVertices(wall, noSplit: false);
            }

            _items[item.ItemIndex] = wall;
            _items.Add(other);
            partition.AddToLeft(item);
            partition.AddToRight(GetNewNode(_items.Count - 1));
        }
        else if ((wall.Bottom.X < height && !ceiling) || (wall.Top.X > height && ceiling))
        {
            partition.AddToLeft(item);
        }
        else
        {
            partition.AddToRight(item);
        }
    }

    public void SortSpriteIntoPlane(Node partition, Node item, float viewHeight, bool hasClipPlanes)
    {
        var height = ((Flat)_items[partition.ItemIndex]).Height;
        var sprite = (Sprite)_items[item.ItemIndex];
        var ceiling = height > viewHeight;
        var highest = sprite.Z1 > sprite.Z2 ? sprite.Z1 : sprite.Z2;
        var lowest = sprite.Z1 < sprite.Z2 ? sprite.Z1 : sprite.Z2;
        if ((highest > height && lowest < height) || sprite.Model)
        {
            var other = sprite with { };
            if (!hasClipPlanes)
            {
                var v = sprite.VTop + (sprite.VBottom - sprite.VTop) / (sprite.Z2 - sprite.Z1) * (height - sprite.Z1);
                if (!ceiling)
                {
                    sprite = sprite with { Z1 = height, VTop = v };
                    other = other with { Z2 = height, VBottom = v };
                }
                else
                {
                    sprite = sprite with { Z2 = height, VBottom = v };
                    other = other with { Z1 = height, VTop = v };
                }
            }
            _items[item.ItemIndex] = sprite;
            _items.Add(other);
            partition.AddToLeft(item);
            partition.AddToRight(GetNewNode(_items.Count - 1));
        }
        else if ((sprite.Z2 < height && !ceiling) || (sprite.Z1 > height && ceiling))
        {
            partition.AddToLeft(item);
        }
        else
        {
            partition.AddToRight(item);
        }
    }

    private static float InterpolateV(Quad uv, Wall wall, float height) => uv.UpperLeft.Y +
        (uv.LowerLeft.Y - uv.UpperLeft.Y) / (wall.Bottom.X - wall.Top.X) * (height - wall.Top.X);
}
