namespace HCDE.MapLoader;

/// <summary>Fixed-point BSP polygon coverage from r_data/portalgroups.cpp.</summary>
public static class VmPortalCoverage1401Slice
{
    public readonly record struct Vertex(int X, int Y);
    public abstract record Tree;
    public sealed record Subsector(int Index) : Tree;
    public sealed record Partition : Tree
    {
        public int X { get; }
        public int Y { get; }
        public int Dx { get; }
        public int Dy { get; }
        public double Length { get; }
        public Tree Front { get; }
        public Tree Back { get; }

        public Partition(int x, int y, int dx, int dy, Tree front, Tree back)
        {
            if (dx == 0 && dy == 0) throw new ArgumentException("A BSP partition must have a direction.");
            ArgumentNullException.ThrowIfNull(front);
            ArgumentNullException.ThrowIfNull(back);
            X = x;
            Y = y;
            Dx = dx;
            Dy = dy;
            Length = (float)(Math.Sqrt((double)dx * dx + (double)dy * dy) / 65536.0);
            Front = front;
            Back = back;
        }
    }

    public static bool GetIntersection(Vertex first, Vertex second, Partition node, out Vertex intersection)
    {
        intersection = default;
        var dx = (double)unchecked(second.X - first.X);
        var dy = (double)unchecked(second.Y - first.Y);
        var denominator = node.Dy * dx - node.Dx * dy;
        if (denominator == 0) return false;
        var numerator = ((double)node.X - first.X) * node.Dy + ((double)first.Y - node.Y) * node.Dx;
        var fraction = numerator / denominator;
        if (fraction < 0 || fraction > 1) return false;
        intersection = new Vertex((int)Math.Floor(first.X + fraction * dx + 0.5),
            (int)Math.Floor(first.Y + fraction * dy + 0.5));
        return true;
    }

    public static double PartitionDistance(Vertex vertex, Partition node) =>
        Math.Abs((double)unchecked(-node.Dy) * unchecked(vertex.X - node.X)
            + (double)node.Dx * unchecked(vertex.Y - node.Y)) / (node.Length * 65536.0);

    public static int PointOnSide(Vertex vertex, Partition node)
    {
        // Preserve DMulScale's shift before comparison, including its near-line dead band.
        var cross = unchecked((long)unchecked(vertex.Y - node.Y) * node.Dx
            + (long)unchecked(node.X - vertex.X) * node.Dy);
        return unchecked((int)(cross >> 32)) > 0 ? 1 : 0;
    }

    public static int[] BuildPortalCoverage(Tree root, IReadOnlyList<(double X, double Y)> polygon,
        double displacementX, double displacementY)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (polygon.Count == 0) throw new ArgumentException("A subsector polygon must not be empty.", nameof(polygon));
        var shape = new Vertex[polygon.Count];
        double centerX = 0, centerY = 0;
        for (var i = 0; i < shape.Length; i++)
        {
            shape[i] = new Vertex(ToFixed(polygon[i].X + displacementX), ToFixed(polygon[i].Y + displacementY));
            centerX += shape[i].X;
            centerY += shape[i].Y;
        }
        var center = new Vertex((int)Math.Round(centerX / shape.Length, MidpointRounding.ToEven),
            (int)Math.Round(centerY / shape.Length, MidpointRounding.ToEven));
        var collected = new List<int>();
        CollectNode(root, shape, center, collected);
        return collected.ToArray();
    }

    public static void CollectNode(Tree tree, IReadOnlyList<Vertex> shape, Vertex center, ICollection<int> collected)
    {
        if (tree is Subsector leaf)
        {
            collected.Add(leaf.Index);
            return;
        }
        if (tree is not Partition node) throw new ArgumentException("Unknown BSP tree node.", nameof(tree));
        List<(Vertex First, Vertex Second)>[] sides = [[], []];
        var centerSide = PointOnSide(center, node);
        for (var i = 0; i < shape.Count; i++)
        {
            var first = shape[i];
            var second = shape[(i + 1) % shape.Count];
            var firstDistance = PartitionDistance(first, node);
            var secondDistance = PartitionDistance(second, node);
            if (firstDistance <= 6)
                sides[secondDistance <= 6 ? centerSide : PointOnSide(second, node)].Add((first, second));
            else if (secondDistance <= 6)
                sides[PointOnSide(first, node)].Add((first, second));
            else
            {
                var firstSide = PointOnSide(first, node);
                var secondSide = PointOnSide(second, node);
                if (firstSide != secondSide && GetIntersection(first, second, node, out var intersection))
                {
                    sides[firstSide].Add((first, intersection));
                    sides[secondSide].Add((intersection, second));
                }
                else sides[firstSide].Add((first, second));
            }
        }
        if (sides[1].Count == 0) CollectNode(node.Front, shape, center, collected);
        else if (sides[0].Count == 0) CollectNode(node.Back, shape, center, collected);
        else
        {
            // Each recursion owns its polygons; sibling traversal cannot overwrite them.
            for (var side = 0; side < 2; side++)
            {
                var vertices = new List<Vertex>();
                var edges = sides[side];
                for (var i = 0; i < edges.Count; i++)
                {
                    vertices.Add(edges[i].First);
                    if (edges[(i + 1) % edges.Count].First != edges[i].Second) vertices.Add(edges[i].Second);
                }
                CollectNode(side == 0 ? node.Front : node.Back, vertices, center, collected);
            }
        }
    }

    private static int ToFixed(double value)
    {
        var scaled = Math.Round(value * 65536.0, MidpointRounding.ToEven);
        if (!double.IsFinite(scaled) || scaled < int.MinValue || scaled > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "Portal coordinates exceed signed 16.16 storage.");
        return (int)scaled;
    }
}
