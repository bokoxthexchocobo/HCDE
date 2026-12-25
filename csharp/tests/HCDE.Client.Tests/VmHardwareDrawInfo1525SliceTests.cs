using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;
using Fixture = HCDE.Client.Tests.VmHardwareSubsector1523SliceTests;

namespace HCDE.Client.Tests;

public class VmHardwareDrawInfo1525SliceTests
{
    private static readonly Draw.Settings Settings = new(480, 2, true, 3, 4, 5, -1, 0);
    private static readonly Draw.View View = new(new(new(0, 0, 4), new(1, 0, 4),
        0, 0, 1, 0, 1, 0), new(2, 0, 0), false);
    private static readonly Fake.Sector BaseSector = Fixture.CreateSub().Sector!.Geometry;

    [Theory]
    [InlineData(VmLighting1277.Build, 32, 0.015625f, 0)]
    [InlineData(VmLighting1277.Doom, 1, 2f, 1)]
    public void RootSceneInitializesLightingAndIndependentBspFlagDimensions(int mode, int band, float visibility, int queries)
    {
        var host = new Recorder();
        var pool = new Draw(host);
        var root = pool.StartDrawInfo(new Level { LightMode = mode }, View, Settings);
        Assert.Equal(visibility, root.ViewUniforms.GlobalVisibility);
        Assert.Equal(band | (2 << 8) | (mode << 16), root.ViewUniforms.PaletteLightLevels);
        Assert.Equal(queries, host.VisibilityQueries);
        Assert.Equal(Matrix4x4.Identity, root.ViewUniforms.Projection);
        Assert.Equal(-10000000f, root.ViewUniforms.ClipLine.X);
        Assert.Equal((4, 2, 3, 6), (root.CurrentMapSections.Length, root.SectionFlags.Length,
            root.SubsectorFlags.Length, root.NodeFlags.Length));
        Assert.Equal(7, root.ViewUniforms.LightBlendMode);
        Assert.Equal(100f, root.ViewUniforms.ThickFogDistance);
        Assert.Equal(2f, root.ViewUniforms.ThickFogMultiplier);
        pool.EndDrawInfo(root);
    }

    [Fact]
    public void NestedSceneSnapshotsUniformsAndRecycledDrawInfoClearsTransientBuffers()
    {
        var host = new Recorder();
        var pool = new Draw(host);
        var level = new Level();
        var root = pool.StartDrawInfo(level, View, Settings);
        root.FullbrightFlags = 3;
        root.ViewUniforms = root.ViewUniforms with
        {
            ViewMatrix = Matrix4x4.CreateTranslation(1, 2, 3),
            ClipHeight = 24,
            ClipLine = new(1, 2, 3, 4)
        };
        root.Horizontal.Add(0, 10);
        var portal = pool.StartDrawInfo(level, View, Settings, root.ViewUniforms);
        Assert.Same(root, portal.Outer);
        Assert.Same(root.Horizontal, portal.Horizontal);
        Assert.True(portal.Horizontal.IsVisible(1, 9));
        Assert.Equal(3, portal.FullbrightFlags);
        Assert.Equal(root.ViewUniforms.ViewMatrix, portal.ViewUniforms.ViewMatrix);
        Assert.Equal(new Vector4(-1000001f, 2, 3, 4), portal.ViewUniforms.ClipLine);
        Assert.Equal(0, portal.ViewUniforms.ClipHeight);
        Assert.Equal(24, root.ViewUniforms.ClipHeight);
        Assert.Throws<InvalidOperationException>(() => pool.EndDrawInfo(root));
        portal.DrawLists[0].Add(new VmHardwareDrawList1529Slice.Flat(0, false));
        portal.HudSprites.Add(new());
        portal.NodeFlags[^1] = 16;
        portal.CurrentMapSections[2] = true;
        portal.MirrorDecals.Add(new());
        portal.CurrentPortal = new();
        Assert.Same(root, pool.EndDrawInfo(portal));
        Assert.Equal(0, host.AllocatorResets);
        Assert.Null(portal.Level);

        var recycled = pool.StartDrawInfo(level, View, Settings, root.ViewUniforms);
        Assert.Same(portal, recycled);
        Assert.Empty(recycled.DrawLists[0].Items);
        Assert.Empty(recycled.HudSprites);
        Assert.Empty(recycled.MirrorDecals);
        Assert.Null(recycled.CurrentPortal);
        Assert.False(recycled.CurrentMapSections[2]);
        Assert.Equal(0, recycled.NodeFlags[^1]);
        pool.EndDrawInfo(recycled);
        Assert.Null(pool.EndDrawInfo(root));
        Assert.Equal(1, host.AllocatorResets);
        Assert.Equal(0, pool.StartDrawInfo(level, View, Settings).FullbrightFlags);
    }

    [Fact]
    public void OffsetMarksMapSectionWhileCameraSectorControlsHeightTransfer()
    {
        var pool = new Draw(new Recorder());
        var control = BaseSector with { Id = 2 };
        var camera = BaseSector with { Id = 3, HeightSector = control };
        var level = new Level { CameraSector = camera };
        var raised = View with { OutOfBounds = true, Projection = View.Projection with { Position = new(0, 0, 9) } };
        var info = pool.StartDrawInfo(level, raised, Settings);
        pool.UpdateCurrentMapSection(info);
        pool.SetViewArea(info);
        Assert.True(info.CurrentMapSections[1]);
        Assert.False(info.CurrentMapSections[0]);
        Assert.Same(camera, info.Viewpoint.Sector);
        Assert.Equal(Fake.Area.Above, info.Area);
        pool.EndDrawInfo(info);

        level.CameraSector = camera with { HeightSector = control with { FakeFloorOnly = true } };
        info = pool.StartDrawInfo(level, raised, Settings);
        pool.SetViewArea(info);
        Assert.Equal(Fake.Area.Normal, info.Area);
        pool.EndDrawInfo(info);
        var onFloor = raised with { Projection = raised.Projection with { Position = new(0, 0, -4) } };
        info = pool.StartDrawInfo(level, onFloor, Settings);
        pool.SetViewArea(info);
        Assert.Equal(Fake.Area.Below, info.Area);
        pool.EndDrawInfo(info);
    }

    private sealed class Recorder : Draw.Host
    {
        public int VisibilityQueries { get; private set; }
        public int AllocatorResets { get; private set; }
        public double GetGlobalVisibility(double viewWindow, double visibility)
        {
            VisibilityQueries++;
            return 64;
        }
        public void ResetRenderDataAllocator() => AllocatorResets++;
    }

    private sealed class Level : Draw.Level
    {
        public int MapSectionCount => 4;
        public int SectionCount => 2;
        public int SubsectorCount => 3;
        public int NodeCount => 6;
        public bool HasHeightSectors => true;
        public int LightMode { get; init; } = VmLighting1277.Doom;
        public int LightBlendMode => 7;
        public float ThickFogDistance => 100;
        public float ThickFogMultiplier => 2;
        public Fake.Sector CameraSector { get; set; } = BaseSector;
        public Draw.RenderSubsector FindRenderSubsector(Projection.Point position)
            => new((int)position.X, position.X == 2 ? CameraSector : BaseSector);
    }
}
