using System.Collections;
using System.Numerics;
using HCDE.Playsim;
using Clip = HCDE.Client.VmVisibilityClipper1463Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Sky = HCDE.Client.VmSkyPortal1461Slice;
using Hacks = HCDE.Client.VmHardwareRenderHacks1535Slice;

namespace HCDE.Client;

/// <summary>Manages pooled hardware draw information for the main scene and nested portals.</summary>
public sealed class VmHardwareDrawInfo1525Slice(VmHardwareDrawInfo1525Slice.Host host)
{
    private readonly Stack<DrawInfo> _available = new();
    private readonly object _poolLock = new();
    private readonly Clip _horizontal = new();
    private readonly Clip _vertical = new();
    private readonly Clip _radar = new();
    public DrawInfo? Current { get; private set; }

    public interface Host
    {
        double GetGlobalVisibility(double viewWindow, double visibility);
        void ResetRenderDataAllocator();
    }

    public interface Level
    {
        int MapSectionCount { get; }
        int SectionCount { get; }
        int SubsectorCount { get; }
        int NodeCount { get; }
        bool HasHeightSectors { get; }
        int LightMode { get; }
        int LightBlendMode { get; }
        float ThickFogDistance { get; }
        float ThickFogMultiplier { get; }
        RenderSubsector FindRenderSubsector(Projection.Point position);
    }

    public sealed record RenderSubsector(int MapSection, Fake.Sector RenderSector);
    public sealed record View(Projection.View Projection, Projection.Point CameraPosition,
        bool OutOfBounds, Fake.Sector? Sector = null)
    {
        public Projection.Point ActorPosition { get; init; }
        public Projection.Point PathStart { get; init; }
        public Projection.Point PathEnd { get; init; }
        public bool ShowViewer { get; init; }
        public object? ViewActor { get; init; }
        public int ExtraLight { get; init; }
        public double TicFraction { get; init; }
    }
    public sealed record Settings(int ViewHeight, int FogMode, bool BandedSoftwareLight, int ShadowMapFilter,
        double ViewWindow, double Visibility, int MapLightMode, int LightMode);

    // Matrices are value snapshots so portal setup cannot mutate the parent uniforms.
    public sealed record Uniforms
    {
        public Matrix4x4 Projection { get; init; } = Matrix4x4.Identity;
        public Matrix4x4 ViewMatrix { get; init; } = Matrix4x4.Identity;
        public Matrix4x4 NormalView { get; init; } = Matrix4x4.Identity;
        public Vector4 CameraPosition { get; init; }
        public Vector4 ClipLine { get; init; }
        public float GlobalVisibility { get; init; } = 1;
        public int PaletteLightLevels { get; init; }
        public int ViewHeight { get; init; }
        public float ClipHeight { get; init; }
        public float ClipHeightDirection { get; init; }
        public int ShadowMapFilter { get; init; } = 1;
        public int LightBlendMode { get; init; }
        public float ThickFogDistance { get; init; } = -1;
        public float ThickFogMultiplier { get; init; } = 30;
    }

    public enum DrawListKind { PlainWalls, PlainFlats, MaskedWalls, MaskedFlats, OffsetMaskedWalls, Models,
        Translucent, TranslucentBorder }

    public sealed class DrawInfo
    {
        public Level? Level { get; internal set; }
        public DrawInfo? Outer { get; internal set; }
        public View Viewpoint { get; internal set; } = null!;
        public Uniforms ViewUniforms { get; set; } = new();
        public Matrix4x4 SecondaryProjection { get; set; } = Matrix4x4.Identity;
        public int LightMode { get; internal set; }
        public int FullbrightFlags { get; set; }
        public int ViewpointIndex { get; set; }
        public int SpriteIndex { get; set; }
        public ulong LastFrameTime { get; internal set; }
        public Clip Horizontal { get; internal set; } = null!;
        public Clip Vertical { get; internal set; } = null!;
        public Clip Radar { get; internal set; } = null!;
        public Fake.Area Area { get; set; }
        public object? ClipPortal { get; set; }
        public object? CurrentPortal { get; set; }
        public BitArray CurrentMapSections { get; } = new(0);
        internal byte[] Sections = [];
        internal byte[] Subsectors = [];
        internal byte[] Nodes = [];
        public Span<byte> SectionFlags => Sections;
        public Span<byte> SubsectorFlags => Subsectors;
        public Span<byte> NodeFlags => Nodes;
        public VmHardwareDrawList1529Slice[] DrawLists { get; } =
            Enum.GetValues<DrawListKind>().Select(_ => new VmHardwareDrawList1529Slice()).ToArray();
        public List<object> HudSprites { get; } = [];
        public Dictionary<int, Hacks.PlaneNode> OtherFloors { get; } = [];
        public Dictionary<int, Hacks.PlaneNode> OtherCeilings { get; } = [];
        public Dictionary<int, Hacks.FloodNode> FloodFloors { get; } = [];
        public Dictionary<int, Hacks.FloodNode> FloodCeilings { get; } = [];
        public List<Hacks.MissingTexture> MissingUpperTextures { get; } = [];
        public List<Hacks.MissingTexture> MissingLowerTextures { get; } = [];
        public List<Hacks.MissingSegment> MissingUpperSegments { get; } = [];
        public List<Hacks.MissingSegment> MissingLowerSegments { get; } = [];
        public List<Hacks.Subsector> SubsectorHacks { get; } = [];
        public List<Hacks.Subsector> HandledSubsectors { get; } = [];
        public List<object> Decals { get; } = [];
        public List<object> MirrorDecals { get; } = [];
    }

    public DrawInfo StartDrawInfo(Level level, View viewpoint, Settings settings, Uniforms? inherited = null)
    {
        var info = GetNew();
        info.Level = level;
        try
        {
            StartScene(info, viewpoint, settings, inherited);
            return info;
        }
        catch
        {
            Release(info);
            throw;
        }
    }

    public DrawInfo? EndDrawInfo(DrawInfo info)
    {
        if (!ReferenceEquals(info, Current))
            throw new InvalidOperationException("Draw info must be ended in scene stack order.");
        foreach (var list in info.DrawLists)
            list.Reset();
        Current = info.Outer;
        Release(info);
        if (Current is null)
            host.ResetRenderDataAllocator();
        return Current;
    }

    public void UpdateCurrentMapSection(DrawInfo info)
    {
        var level = ActiveLevel(info);
        var viewpoint = info.Viewpoint;
        var section = level.FindRenderSubsector(viewpoint.Projection.Position).MapSection;
        if (viewpoint.OutOfBounds || viewpoint.Projection.Orthographic)
            section = level.FindRenderSubsector(viewpoint.Projection.OffsetPosition).MapSection;
        info.CurrentMapSections[section] = true;
    }

    public void SetViewArea(DrawInfo info)
    {
        var level = ActiveLevel(info);
        var view = info.Viewpoint;
        var point = view.Projection.Position;
        var sector = level.FindRenderSubsector(point).RenderSector;
        if (view.OutOfBounds)
            sector = level.FindRenderSubsector(view.CameraPosition).RenderSector;
        info.Viewpoint = view with { Sector = sector };
        if (sector.IgnoreHeightSector || sector.HeightSector is not { } control)
        {
            info.Area = level.HasHeightSectors ? Fake.Area.Default : Fake.Area.Normal;
            return;
        }

        var sample = new Sky.Point(point.X, point.Y, point.Z);
        if (point.Z <= control.Floor.Plane.HeightAt(sample))
            info.Area = Fake.Area.Below;
        else if (point.Z > control.Ceiling.Plane.HeightAt(sample) && !control.FakeFloorOnly)
            info.Area = Fake.Area.Above;
        else
            info.Area = Fake.Area.Normal;
    }

    private DrawInfo GetNew()
    {
        lock (_poolLock)
            return _available.TryPop(out var info) ? info : new();
    }

    private void Release(DrawInfo info)
    {
        lock (_poolLock)
        {
            ClearBuffers(info);
            info.Level = null;
            info.Outer = null;
            _available.Push(info);
        }
    }

    private void StartScene(DrawInfo info, View viewpoint, Settings settings, Uniforms? inherited)
    {
        var level = ActiveLevel(info);
        _horizontal.Clear();
        _vertical.Clear();
        _radar.Clear();
        info.Horizontal = _horizontal;
        info.Vertical = _vertical;
        info.Radar = _radar;
        info.Viewpoint = viewpoint;
        var mode = VmGLevelLightAndDefer1011Slice.ResolveRealLightMode(
            level.LightMode, settings.MapLightMode, settings.LightMode, for3d: true);
        info.LightMode = mode;
        if (inherited is not null)
        {
            info.ViewUniforms = inherited with
            {
                ClipLine = inherited.ClipLine with { X = -1000001f },
                ClipHeight = 0
            };
        }
        else
        {
            var build = mode == VmLighting1277.Build;
            info.ViewUniforms = info.ViewUniforms with
            {
                Projection = Matrix4x4.Identity,
                ViewMatrix = Matrix4x4.Identity,
                NormalView = Matrix4x4.Identity,
                ViewHeight = settings.ViewHeight,
                GlobalVisibility = build ? 1 / 64f : (float)host.GetGlobalVisibility(settings.ViewWindow, settings.Visibility) / 32f,
                PaletteLightLevels = (build ? 32 : settings.BandedSoftwareLight ? 1 : 0) |
                    (settings.FogMode << 8) | (mode << 16),
                ClipLine = info.ViewUniforms.ClipLine with { X = -10000000f },
                ShadowMapFilter = settings.ShadowMapFilter,
                LightBlendMode = level.LightBlendMode,
                ThickFogDistance = level.ThickFogDistance,
                ThickFogMultiplier = level.ThickFogMultiplier
            };
            info.SecondaryProjection = Matrix4x4.Identity;
        }

        ClearBuffers(info);
        foreach (var list in info.DrawLists)
            list.Reset();
        info.HudSprites.Clear();
        info.ViewpointIndex = 0;
        info.Outer = Current;
        info.FullbrightFlags = Current?.FullbrightFlags ?? 0;
        Current = info;
    }

    private static void ClearBuffers(DrawInfo info)
    {
        info.OtherFloors.Clear();
        info.OtherCeilings.Clear();
        info.FloodFloors.Clear();
        info.FloodCeilings.Clear();
        info.MissingUpperTextures.Clear();
        info.MissingLowerTextures.Clear();
        info.MissingUpperSegments.Clear();
        info.MissingLowerSegments.Clear();
        info.SubsectorHacks.Clear();
        info.HandledSubsectors.Clear();
        info.SpriteIndex = 0;

        if (info.Level is { } level)
        {
            info.CurrentMapSections.Length = level.MapSectionCount;
            info.CurrentMapSections.SetAll(false);
            ResizeAndClear(ref info.Sections, level.SectionCount);
            ResizeAndClear(ref info.Subsectors, level.SubsectorCount);
            ResizeAndClear(ref info.Nodes, level.NodeCount);
        }

        info.Decals.Clear();
        info.MirrorDecals.Clear();
        info.ClipPortal = null;
        info.CurrentPortal = null;
    }

    private static void ResizeAndClear(ref byte[] flags, int length)
    {
        if (flags.Length == length)
            Array.Clear(flags);
        else
            flags = new byte[length];
    }

    private static Level ActiveLevel(DrawInfo info) =>
        info.Level ?? throw new InvalidOperationException("Draw info has no active level.");
}
