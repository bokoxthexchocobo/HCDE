using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Projection = HCDE.Client.VmSwWallProjection1486Slice;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;

namespace HCDE.Client;

/// <summary>Traverses the software renderer's BSP in visibility order.</summary>
public sealed class VmSwOpaqueBsp1498Slice(VmSwOpaqueBsp1498Slice.Host host)
{
    private const double Epsilon = 1.0 / 65536;

    private static readonly (int LeftX, int LeftY, int RightX, int RightY)[] BoxCorners =
    [
        (3, 0, 2, 1), (3, 0, 2, 0), (3, 1, 2, 0), default,
        (2, 0, 2, 1), default, (3, 1, 3, 0), default,
        (2, 0, 3, 1), (2, 1, 3, 1), (2, 1, 3, 0)
    ];

    public sealed record View(Point Position, Projection.View Projection, bool Mirror);

    public sealed class SceneState
    {
        public List<uint> SubsectorDepths { get; } = [];
        public List<int> PvsSubsectors { get; } = [];
        public HashSet<int> SeenSpriteSectors { get; } = [];
        public HashSet<object> SeenActors { get; } = [];
        public int? InSubsector { get; set; }
    }

    public interface Host
    {
        bool MainThread { get; }
        void StartWallTimer();
        void StopWallTimer();
        bool IsVisible(int first, int last);
        void RenderSubsector(int index, SceneState state);
    }

    public void RenderScene(View view, IReadOnlyList<Bsp.BspNode> nodes, int subsectorCount, SceneState state)
    {
        var timed = host.MainThread;
        if (timed)
            host.StartWallTimer();
        try
        {
            foreach (var subsector in state.PvsSubsectors)
                state.SubsectorDepths[subsector] = uint.MaxValue;
            var depths = state.SubsectorDepths;
            if (depths.Count > subsectorCount)
                depths.RemoveRange(subsectorCount, depths.Count - subsectorCount);
            while (depths.Count < subsectorCount)
                depths.Add(uint.MaxValue);
            state.PvsSubsectors.Clear();
            state.SeenSpriteSectors.Clear();
            state.SeenActors.Clear();
            state.InSubsector = null;

            if (nodes.Count == 0)
                host.RenderSubsector(0, state);
            else
                RenderBspNode(view, nodes, new Bsp.BspChild { Index = nodes.Count - 1 }, state);
        }
        finally
        {
            if (timed)
                host.StopWallTimer();
        }
    }

    private void RenderBspNode(View view, IReadOnlyList<Bsp.BspNode> nodes, Bsp.BspChild child, SceneState state)
    {
        while (!child.IsSubsector)
        {
            var node = nodes[child.Index];
            var x = (int)Math.Round(view.Position.X * 65536);
            var y = (int)Math.Round(view.Position.Y * 65536);
            var cross = (long)unchecked(y - node.Y) * node.Dx + (long)unchecked(node.X - x) * node.Dy;
            var near = (cross >> 32) > 0 ? 1 : 0;
            RenderBspNode(view, nodes, node.Children[near], state);
            var far = near ^ 1;
            if (!CheckBoundingBox(view, node.Bbox[far]))
                return;
            child = node.Children[far];
        }
        host.RenderSubsector(child.Index, state);
    }

    public bool CheckBoundingBox(View view, ReadOnlySpan<float> box)
    {
        var position = view.Position;
        var column = position.X <= box[2] ? 0 : position.X < box[3] ? 1 : 2;
        var row = position.Y >= box[0] ? 0 : position.Y > box[1] ? 1 : 2;
        var index = row * 4 + column;
        if (index == 5)
            return true;

        var corners = BoxCorners[index];
        var x1 = box[corners.LeftX] - position.X;
        var y1 = box[corners.LeftY] - position.Y;
        var x2 = box[corners.RightX] - position.X;
        var y2 = box[corners.RightY] - position.Y;
        if (y1 * (x1 - x2) + x1 * (y2 - y1) >= -Epsilon)
            return true;

        var projection = view.Projection;
        var left = x1 * projection.Sin - y1 * projection.Cos;
        var right = x2 * projection.Sin - y2 * projection.Cos;
        var nearDepth = x1 * projection.TanCos + y1 * projection.TanSin;
        var farDepth = x2 * projection.TanCos + y2 * projection.TanSin;
        if (view.Mirror)
        {
            (left, right) = (-right, -left);
            (nearDepth, farDepth) = (farDepth, nearDepth);
        }

        int first;
        if (left >= -nearDepth)
        {
            if (left > nearDepth || nearDepth == 0)
                return false;
            first = (int)Math.Floor(projection.CenterX + left * projection.CenterX / nearDepth + 0.5);
        }
        else
        {
            if (right < -farDepth || left - right - farDepth + nearDepth == 0)
                return false;
            first = 0;
        }

        int last;
        if (right <= farDepth)
        {
            if (right < -farDepth || farDepth == 0)
                return false;
            last = (int)Math.Floor(projection.CenterX + right * projection.CenterX / farDepth + 0.5);
        }
        else
        {
            if (left > nearDepth || farDepth - nearDepth - right + left == 0)
                return false;
            last = projection.Width;
        }
        return host.IsVisible(first, last);
    }

    public static void ClearClip(Span<short> floor, Span<short> ceiling, int viewWidth, short viewHeight)
    {
        floor[..viewWidth].Fill(viewHeight);
        ceiling[..viewWidth].Clear();
    }
}
