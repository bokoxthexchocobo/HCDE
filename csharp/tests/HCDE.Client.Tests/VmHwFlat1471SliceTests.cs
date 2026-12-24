using System.Numerics;
using FlatDraw = HCDE.Client.VmHwFlat1470Slice;
using Flat = HCDE.Client.VmHwFlat1471Slice;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client.Tests;

public class VmHwFlat1471SliceTests
{
    private static Flat.Flat MakeFlat(bool skybox = false, bool ceiling = false)
    {
        var floor = new Flat.Surface(new(new(0, 0, 1), -4), 9, new(Vector2.Zero, Vector2.One, 0),
            Color: 12, AddColor: 13) { Dither = true };
        var top = new Flat.Surface(new(new(0, 0, -1), 16), 10, new(Vector2.Zero, Vector2.One, 0))
            { Dither = true };
        return new(new(7, skybox, [new(new(0, 0), new(4, 6))], floor, top),
            new(0, 4, 6, 2), ceiling, !ceiling, Flat.Hack.None, floor, 20)
        {
            LightLevel = -70,
            Map = new(5, 6, 7, 8, 9)
        };
    }

    [Fact]
    public void ProcessCopiesDitherBeforeResetFlipsPlaneAndPreparesSkybox()
    {
        var host = new RecordingHost();
        var renderer = new Flat(host);
        var flat = MakeFlat(skybox: true, ceiling: true);
        renderer.Process(flat, flat.Sector, sourceCeiling: false, fog: false);
        var submitted = Assert.Single(host.Submitted).Flat;
        Assert.False(flat.Sector.Floor.Dither);
        Assert.False(flat.Sector.Ceiling.Dither);
        Assert.True(submitted.Surface.Dither);
        Assert.Equal(-1, submitted.Surface.Equation.Normal.Z);
        Assert.Equal(4, submitted.Height);
        Assert.Equal(255, submitted.LightLevel);
        Assert.Equal(new Colormap(0xffffff, 6, 7, 8, 9), submitted.Map);
        Assert.Equal(40, submitted.IndexStart);
        Assert.Equal(new Vector3(4, 4, 6), host.Vertices[3].Position);
        Assert.Equal(1, renderer.RenderedFlats);

        renderer.Process(flat, flat.Sector, sourceCeiling: true, fog: false);
        Assert.Single(host.Submitted);
        Assert.Equal(1, renderer.RenderedFlats);
        renderer.Process(flat, flat.Sector, sourceCeiling: true, fog: true);
        Assert.True(host.Submitted[1].Fog);
        Assert.Null(host.Submitted[1].Flat.Texture);
        Assert.Equal(70, host.Submitted[1].Flat.LightLevel);
    }

    [Fact]
    public void PutFlatUploadsLightsForNonPersistentBuffersAndClearsFullbrightColormap()
    {
        var host = new RecordingHost { HasDynamicLights = true };
        var renderer = new Flat(host);
        var flat = MakeFlat() with { Texture = host.AvailableTexture };
        var prepared = renderer.PutFlat(flat, fog: false);
        Assert.Equal(22, prepared.LightIndex);
        prepared.LightIndex = 90;
        Assert.Equal(22, host.Submitted[0].Flat.LightIndex);
        Assert.Equal(1, host.Uploads);

        renderer.PutFlat(flat with { Hacks = Flat.Hack.Flood }, fog: false);
        Assert.Equal(-1, host.Submitted[1].Flat.LightIndex);
        Assert.Equal(1, host.Uploads);

        host.Fullbright = true;
        renderer.PutFlat(flat, fog: true);
        Assert.Equal(new Colormap(0xffffff, 0, 0, 0, 0), host.Submitted[2].Flat.Map);
        Assert.Equal(1, host.Uploads);
    }

    [Fact]
    public void DrawFlatSelectsTranslucentTextureStateAndRestoresDrawState()
    {
        var host = new RecordingHost();
        var renderer = new Flat(host);
        var flat = MakeFlat() with { Style = Flat.Style.Add, AddColor = 2, Color = 3 };
        renderer.DrawFlat(flat, translucent: true);
        Assert.Equal(new[]
        {
            "normal:0:1:0", "color", "fog:False", "object:ff000003", "add:ff000002", "fx:False",
            "dither:True", "style:Add", "alpha:0", "texture:False", "light:-1", "Triangles:24:6:True",
            "texture:True", "style:Default", "object:ffffffff", "add:00000000", "fx:False", "dither:False"
        }, host.Calls);

        host.Calls.Clear();
        renderer.DrawFlat(flat with { Texture = host.AvailableTexture }, translucent: true);
        Assert.Contains("alpha:0.75", host.Calls);
        Assert.Contains("material:9", host.Calls);
        Assert.Contains("matrix:False", host.Calls);

        host.Calls.Clear();
        renderer.DrawFlat(MakeFlat(skybox: true) with { Texture = host.AvailableTexture }, translucent: false);
        Assert.Contains("clamp:9", host.Calls);
        Assert.Contains("TriangleStrip:20:4:False", host.Calls);
        Assert.Equal((16, 3), (renderer.FlatVertices, renderer.FlatPrimitives));
    }

    [Fact]
    public void PlaneHackTakesPrecedenceOverFloodAndTranslucency()
    {
        var host = new RecordingHost
        {
            OtherPlanes = new(
                new Dictionary<int, IReadOnlyList<FlatDraw.PlaneDraw>> { [7] = [new(15, 8, 3)] },
                new Dictionary<int, IReadOnlyList<FlatDraw.PlaneDraw>>())
        };
        var renderer = new Flat(host);
        var flat = MakeFlat() with
        {
            Texture = host.AvailableTexture,
            Hacks = Flat.Hack.Plane | Flat.Hack.Flood
        };
        renderer.DrawFlat(flat, translucent: true);
        Assert.Contains("TriangleFan:15:8:False", host.Calls);
        Assert.DoesNotContain(host.Calls, call => call.StartsWith("style:", StringComparison.Ordinal));
        Assert.DoesNotContain(host.Calls, call => call.StartsWith("TriangleStrip:", StringComparison.Ordinal));
        Assert.Equal((8, 1), (renderer.FlatVertices, renderer.FlatPrimitives));
    }

    [Fact]
    public void ThreeDFloorUsesSelectedPlaneLightAndPreservesFogRules()
    {
        var host = new RecordingHost();
        var renderer = new Flat(host);
        var flat = MakeFlat();
        var top = new Flat.PlaneRef(flat.Sector.Ceiling.Equation, flat.Sector, true, 21);
        var bottom = new Flat.PlaneRef(flat.Sector.Floor.Equation, flat.Sector, false, 31);
        var rover = new Flat.Floor3D(top, bottom, 128, false, true);
        var regular = renderer.SetFrom3DFloor(flat, rover, top: false, underside: true);
        Assert.Equal((flat.Sector, bottom.Equation, true), host.LightRequest!.Value);
        Assert.Equal(new Colormap(4, 3, 2, 1, 5), regular.Map);
        Assert.Equal((12u, 13u, 31, 128, Flat.Style.Add), (regular.Color, regular.AddColor,
            regular.IndexStart, regular.LightLevel, regular.Style));
        Assert.Equal(128 / 255f, regular.Alpha);

        var fog = renderer.SetFrom3DFloor(flat, rover with { Fog = true, Additive = false }, top: true, underside: false);
        Assert.Equal((flat.Sector, top.Equation, false), host.LightRequest!.Value);
        Assert.Equal(new Colormap(3, 6, 7, 8, 9), fog.Map);
        Assert.Equal((0xffffffffu, 0u, 21, Flat.Style.Translucent), (fog.Color, fog.AddColor, fog.IndexStart, fog.Style));
        Assert.Null(fog.TextureFx);
    }

    internal class RecordingHost : Flat.Host, FlatDraw.DynamicLights
    {
        public RecordingHost()
        {
            OtherPlanes = new(new Dictionary<int, IReadOnlyList<FlatDraw.PlaneDraw>>(),
                new Dictionary<int, IReadOnlyList<FlatDraw.PlaneDraw>>());
            FloodSegments = new(new Dictionary<int, IReadOnlyList<int>>(), new Dictionary<int, IReadOnlyList<int>>());
        }

        public virtual Flat.Texture AvailableTexture { get; } = new(9, new(64, 64, false), true, true, false);
        public bool Fullbright { get; set; }
        public bool PersistentBuffers => false;
        public bool HasDynamicLights { get; init; }
        public bool LightAdditiveSurfaces => true;
        public int RelativeLight => 3;
        public int ExtraLight => 1;
        public float MaskThreshold => 0.75f;
        public FlatDraw.DynamicLights Lights => this;
        public FlatDraw.PlaneLists<FlatDraw.PlaneDraw> OtherPlanes { get; init; }
        public FlatDraw.PlaneLists<int> FloodSegments { get; }
        public IReadOnlyList<IReadOnlyList<FlatDraw.Light?>> Sections => [];
        public List<(Flat.Flat Flat, bool Fog)> Submitted { get; } = [];
        public IReadOnlyList<FlatDraw.Vertex> Vertices { get; private set; } = [];
        public (Flat.Sector Sector, VmSkyPortal1461Slice.PlaneEquation Plane, bool Underside)? LightRequest { get; private set; }
        public int Uploads { get; private set; }

        public Flat.Texture? FindTexture(int textureId, bool allowReplacement)
        {
            Assert.True(allowReplacement);
            return textureId == AvailableTexture.Id ? AvailableTexture : null;
        }

        public Flat.PlaneLight FindPlaneLight(Flat.Sector sector, VmSkyPortal1461Slice.PlaneEquation plane, bool underside)
        {
            LightRequest = (sector, plane, underside);
            return new(128, new(4, 3, 2, 1, 5), FadeWalls: true);
        }

        public int AllocateVertices(IReadOnlyList<FlatDraw.Vertex> vertices)
        {
            Vertices = vertices;
            return 40;
        }

        public void AddFlat(Flat.Flat flat, bool fog) => Submitted.Add((flat, fog));
        public void Clear() { }
        public int Add(int portalGroup, Vector3 normal, float distance, FlatDraw.Light light, bool checkSide) => 0;
        public int Upload()
        {
            Uploads++;
            return 22;
        }

        public VmVsMatrix TextureMatrix { get; } = new();
        public List<string> Calls { get; } = [];
        public void SetNormal(Vector3 normal) => Calls.Add($"normal:{normal.X}:{normal.Y}:{normal.Z}");
        public void SetColor(int level, int relative, bool fullbright, Colormap map, float alpha) => Calls.Add("color");
        public void SetFog(int level, int relative, bool fullbright, Colormap map, bool additive) => Calls.Add($"fog:{additive}");
        public void SetObjectColor(uint color) => Calls.Add($"object:{color:x8}");
        public void SetAddColor(uint color) => Calls.Add($"add:{color:x8}");
        public void ApplyTextureFx(object? textureFx) => Calls.Add($"fx:{textureFx is not null}");
        public void SetDitherEffect(bool enabled) => Calls.Add($"dither:{enabled}");
        public void SetClampedMaterial(int texture) => Calls.Add($"clamp:{texture}");
        public void SetRenderStyle(Flat.Style style) => Calls.Add($"style:{style}");
        public void SetAlphaGreaterOrEqual(float threshold) => Calls.Add(FormattableString.Invariant($"alpha:{threshold}"));
        public void EnableTextureMatrix(bool enabled) => Calls.Add($"matrix:{enabled}");
        public void SetUnclampedMaterial(int texture) => Calls.Add($"material:{texture}");
        public void SetLightIndex(int index) => Calls.Add($"light:{index}");
        public void Draw(FlatDraw.Primitive primitive, int start, int count, bool indexed) =>
            Calls.Add($"{primitive}:{start}:{count}:{indexed}");
        public void SetDepthBias(float factor, float units) { }
        public void SetEffect(FlatDraw.Effect effect) { }
        public void EnableTexture(bool enabled) => Calls.Add($"texture:{enabled}");
        public void SetStencil(int reference, FlatDraw.StencilOperation operation, FlatDraw.StencilFlags flags) { }
        public void EnableDepthTest(bool enabled) { }
    }
}
