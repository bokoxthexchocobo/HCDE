using Bsp = HCDE.MapLoader.VmMapLoaderLoadGlSubsectorsAndNodes;
using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Dispatch = HCDE.Client.VmHardwareSubsectorDispatch1522Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Lines = HCDE.Client.VmHardwareBspLines1521Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sub = HCDE.Client.VmHardwareSubsector1523Slice;

namespace HCDE.Client;

/// <summary>Runs a hardware BSP pass and joins its render worker before deferred sight checks.</summary>
public sealed class VmHardwareBspTraversal1524Slice(Sub subsectors, Dispatch sprites, Fake fakeFlat,
    Clip horizontal, Clip vertical, VmHardwareBspTraversal1524Slice.Host host)
{
    private const int MaxDitherActors = 20;
    private readonly Projection _horizontal = new(horizontal);
    private readonly Projection _vertical = new(vertical);
    private readonly List<Dispatch.Actor> _targets = new(MaxDitherActors);
    private JobQueue? _jobs;
    [ThreadStatic] private static bool _isWorkerThread;
    public static bool IsWorkerThread => _isWorkerThread;

    public sealed record Leaf(Sub.Subsector Subsector, Projection.Box Bounds);
    public sealed record Scene(IReadOnlyList<Bsp.BspNode> Nodes, IReadOnlyList<Leaf> Leaves,
        IReadOnlyList<bool> SeenNodes, IReadOnlyList<Sub.Particle> Particles)
    {
        public VmHardwareDrawInfo1525Slice.DrawInfo? PortalCoverage { get; init; }
    }
    public enum Timer { Bsp, Worker, WorkerWait, Wall, Flat, Sprite }

    public interface Host
    {
        void SetTiming(Timer timer, bool start);
        Fake.Sector? GetFrontSidePortalDestination(Lines.Segment segment);
        void ProcessWall(Lines.Segment segment, Fake.Sector front, Fake.Sector? back);
        void ProcessFlat(Sub.Section section, Fake.Sector front);
        void AddSubsectorToPortal(int group, Sub.Subsector sub);
        bool CheckSight(Dispatch.Actor actor);
        void SetDitherTransparency(Dispatch.Actor actor);
        void RenderAttachedSprites();
        void PreparePlayerSprites(Fake.Area area);
    }

    public uint RenderBsp(Scene scene, Bsp.BspChild root, Lines.View view, Lines.State state,
        Sub.Options options, bool drawPlayerSprites)
    {
        _targets.Clear();
        var projection = view.Projection;
        var origin = view.RadarEnabled && !view.NoFogOfWar && view.OutOfBounds
            ? projection.OffsetPosition : projection.Position;
        var x = unchecked((int)Math.Round(origin.X * 65536));
        var y = unchecked((int)Math.Round(origin.Y * 65536));
        view = view with { ValidCount = unchecked(view.ValidCount + 1) };
        options = options with { DitherCapacity = MaxDitherActors };
        var originalSubmit = state.SubmitWall;
        Task? worker = null;
        JobQueue? queue = null;
        host.SetTiming(Timer.Bsp, true);
        try
        {
            if (view.Multithread)
            {
                queue = _jobs ??= new();
                queue.Reset();
                worker = Task.Run(() =>
                {
                    _isWorkerThread = true;
                    try
                    {
                        WorkerThread(queue, scene, view, state, options);
                    }
                    finally
                    {
                        _isWorkerThread = false;
                    }
                });
            }

            if (projection.Orthographic && (view.NoFogOfWar || !view.RadarEnabled))
                RenderOrthoNoFog(scene, projection, VisitLeaf);
            else if (scene.Nodes.Count == 0)
                VisitLeaf(0);
            else
                RenderBspNode(scene, root, projection, x, y, VisitLeaf);

            queue?.Add(default);
        }
        finally
        {
            state.SubmitWall = originalSubmit;
            queue?.Complete();
            try
            {
                host.SetTiming(Timer.Bsp, false);
            }
            finally
            {
                if (worker is not null)
                    During(Timer.WorkerWait, () => worker.GetAwaiter().GetResult());
            }
        }

        foreach (var actor in _targets)
        {
            if (host.CheckSight(actor))
                host.SetDitherTransparency(actor);
        }
        if (options.CurrentPortal)
            host.RenderAttachedSprites();
        if (drawPlayerSprites)
            host.PreparePlayerSprites(state.Area);
        return view.ValidCount;

        void VisitLeaf(int index)
        {
            var leaf = scene.Leaves[index];
            if (scene.PortalCoverage is { } coverage)
            {
                if ((coverage.SubsectorFlags[index] & VmHardwarePlanePortals1534Slice.Seen) != 0)
                    leaf.Subsector.Flags |= Sub.RenderFlags.Seen;
                else
                    leaf.Subsector.Flags &= ~Sub.RenderFlags.Seen;
            }
            if (queue is not null)
                state.SubmitWall = segment => queue.Add(new(WorkKind.Wall, null, segment));
            subsectors.DoSubsector(leaf.Subsector, view, state, options, scene.Particles, _targets,
                queue is null ? null : SubmitSubsectorJob);
        }

        void SubmitSubsectorJob(Sub.Job job, Sub.Subsector sub, int? portal)
        {
            var kind = job switch
            {
                Sub.Job.Flat => WorkKind.Flat,
                Sub.Job.Sprite => WorkKind.Sprite,
                Sub.Job.Particle => WorkKind.Particle,
                Sub.Job.Portal => WorkKind.Portal,
                _ => throw new ArgumentOutOfRangeException(nameof(job))
            };
            queue!.Add(new(kind, sub, Portal: portal));
        }
    }

    private void RenderBspNode(Scene scene, Bsp.BspChild child, Projection.View view, int x, int y,
        Action<int> visit)
    {
        while (!child.IsSubsector)
        {
            var node = scene.Nodes[child.Index];
            var cross = unchecked((long)(y - node.Y) * node.Dx + (long)(node.X - x) * node.Dy);
            var near = unchecked((int)(cross >> 32)) > 0 ? 1 : 0;
            RenderBspNode(scene, node.Children[near], view, x, y, visit);

            var far = near ^ 1;
            var bounds = node.Bbox[far];
            var box = new Projection.Box(bounds[0], bounds[1], bounds[2], bounds[3]);
            var seen = scene.SeenNodes[child.Index] || (scene.PortalCoverage is { } coverage &&
                (coverage.NodeFlags[child.Index] & VmHardwarePlanePortals1534Slice.Seen) != 0);
            if (!seen && (!_horizontal.CheckBox(view, box) ||
                (view.Orthographic && !_vertical.CheckBoxOrthoPitch(view, box))))
                return;
            child = node.Children[far];
        }
        visit(child.Index);
    }

    private static void RenderOrthoNoFog(Scene scene, Projection.View view, Action<int> visit)
    {
        var extent = view.CameraOffsetLength == 0 ? 100 :
            3 * view.CameraOffsetLength * Math.Tan(view.FieldOfView * Math.PI / 360);
        var center = view.OffsetPosition;
        for (var i = 0; i < scene.Leaves.Count; i++)
        {
            var bounds = scene.Leaves[i].Bounds;
            if (bounds.Left <= center.X + extent && bounds.Right >= center.X - extent &&
                bounds.Bottom <= center.Y + extent && bounds.Top >= center.Y - extent)
                visit(i);
        }
    }

    private void WorkerThread(JobQueue queue, Scene scene, Lines.View view, Lines.State state, Sub.Options options)
    {
        During(Timer.Worker, () =>
        {
            var spin = new SpinWait();
            while (true)
            {
                if (!queue.TryTake(out var work))
                {
                    if (!queue.Completed)
                    {
                        spin.SpinOnce();
                        continue;
                    }
                    if (!queue.TryTake(out work))
                        return;
                }
                spin.Reset();
                if (work.Kind == WorkKind.Terminate)
                    return;
                var sub = work.Subsector!;
                switch (work.Kind)
                {
                    case WorkKind.Wall:
                        During(Timer.Wall, () => ProcessWall(work.Segment!, state));
                        break;
                    case WorkKind.Flat:
                        During(Timer.Flat, () => host.ProcessFlat(sub.Section,
                            fakeFlat.GetSector(sub.RenderSector.Geometry, state.Area)));
                        break;
                    case WorkKind.Sprite:
                        During(Timer.Sprite, () => sprites.RenderThings(sub.Sector!.Things,
                            fakeFlat.GetSector(sub.Sector.Geometry, state.Area), view, state, options.ShadowDistance));
                        break;
                    case WorkKind.Particle:
                        During(Timer.Sprite, () => subsectors.RenderParticles(sub, scene.Particles,
                            fakeFlat.GetSector(sub.Sector!.Geometry, state.Area), view.PortalClip));
                        break;
                    case WorkKind.Portal:
                        host.AddSubsectorToPortal(work.Portal!.Value, sub);
                        break;
                }
            }
        });
    }

    private void ProcessWall(Lines.Segment segment, Lines.State state)
    {
        var front = fakeFlat.GetSector(segment.Front, state.Area);
        Fake.Sector? back = null;
        if (segment.Back is { } source)
        {
            back = front.Id == source.Id || segment.Side?.Polyobject == true
                ? front : fakeFlat.GetSector(source, state.Area, back: true);
        }
        else if (segment.Line?.VisualPortal == true && host.GetFrontSidePortalDestination(segment) is { } destination)
        {
            var portalBack = fakeFlat.GetSector(destination, state.Area, back: true);
            if (!HasSlope(front) && !HasSlope(portalBack))
                back = portalBack;
        }

        host.ProcessWall(segment, front, back);
        state.RenderedLines++;
    }

    private static bool HasSlope(Fake.Sector sector) =>
        sector.Floor.Plane.Normal.X != 0 || sector.Floor.Plane.Normal.Y != 0 ||
        sector.Ceiling.Plane.Normal.X != 0 || sector.Ceiling.Plane.Normal.Y != 0;

    private void During(Timer timer, Action run)
    {
        host.SetTiming(timer, true);
        try
        {
            run();
        }
        finally
        {
            host.SetTiming(timer, false);
        }
    }

    private enum WorkKind { Terminate, Wall, Flat, Sprite, Particle, Portal }
    private readonly record struct Work(WorkKind Kind, Sub.Subsector? Subsector,
        Lines.Segment? Segment = null, int? Portal = null);

    // One producer owns the write cursor and one worker owns the read cursor.
    private sealed class JobQueue
    {
        private readonly Work[] _work = new Work[300000];
        private int _read;
        private int _written;
        private bool _completed;

        public bool Completed => Volatile.Read(ref _completed);

        public void Add(Work work)
        {
            var index = _written;
            if (index >= _work.Length)
                throw new InvalidOperationException($"Render job queue overflow ({_work.Length} jobs).");
            _work[index] = work;
            Volatile.Write(ref _written, index + 1);
        }

        public bool TryTake(out Work work)
        {
            if (_read >= Volatile.Read(ref _written))
            {
                work = default;
                return false;
            }
            work = _work[_read];
            _work[_read++] = default;
            return true;
        }

        public void Complete() => Volatile.Write(ref _completed, true);

        public void Reset()
        {
            Array.Clear(_work, _read, _written - _read);
            _read = _written = 0;
            _completed = false;
        }
    }
}
