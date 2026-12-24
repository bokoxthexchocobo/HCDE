using System.Numerics;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;

namespace HCDE.Client.Tests;

public class VmHwFlat1470SliceTests
{
    [Fact]
    public void TextureMatrixPreservesNoOpAndUsesCanvasFlipAndNativeTransformOrder()
    {
        var state = new RecordingState();
        state.TextureMatrix.Translate(7, 0, 0);
        var flat = new Flat(state);
        flat.SetPlaneTextureRotation(new(Vector2.Zero, Vector2.One, 0), new(64, 64, false));
        Assert.Empty(state.Calls);
        Assert.Equal(7, state.TextureMatrix.Matrix[12]);

        flat.SetPlaneTextureRotation(new(new(32, 8), new(2, 3), 90), new(128, 32, true));
        var matrix = state.TextureMatrix.Matrix;
        Assert.Equal(0.5f, matrix[12]);
        Assert.Equal(-0.75f, matrix[13]);
        Assert.Equal(6, matrix[1], 5);
        Assert.Equal(1, matrix[4], 5);
        Assert.Equal(0, matrix[3]);
        Assert.Equal(0, matrix[7]);
        Assert.Equal(0, matrix[11]);
        Assert.Equal(1, matrix[15]);
        Assert.Equal(["matrix:True"], state.Calls);
    }

    [Fact]
    public void SkyboxVerticesUseBothEndpointsAndFloorNegativeQuarterTurns()
    {
        var vertices = Flat.CreateSkyboxVertices([new(new(3, -4), new(-2, 7))], 9, -1);
        Assert.Equal(new Flat.Vertex(new(-2, 9, -4), new(0, 0)), vertices[0]);
        Assert.Equal(new Flat.Vertex(new(-2, 9, 7), new(1, 0)), vertices[1]);
        Assert.Equal(new Flat.Vertex(new(3, 9, -4), new(0, 1)), vertices[2]);
        Assert.Equal(new Flat.Vertex(new(3, 9, 7), new(1, 1)), vertices[3]);
    }

    [Fact]
    public void IndexedDrawFiltersLightSideAndPreservesIndexWhenSetupIsSkipped()
    {
        var state = new RecordingState();
        var flat = new Flat(state);
        var lights = new RecordingLights(
        [
            null, new(new(0, 0, 1), false, false), new(new(0, 0, 1), true, true),
            new(new(0, 0, 5), true, false), new(new(0, 0, 0), true, false)
        ]);
        var section = new Flat.Section(0, 3, 9, 7);
        var plane = new Plane(new(0, 2, 1), -2);
        flat.DrawSubsectors(section, 20, true, true, false, lights, plane, true, false, false);
        flat.DrawSubsectors(section, 30, true, true, true, lights, plane, true, false, false);
        Assert.Equal((2, 1, 18, 2), (flat.IteratedLights, flat.DrawnLights, flat.FlatVertices, flat.FlatPrimitives));
        Assert.Equal((7, new Vector3(0, 1, 2), -2f, false), Assert.Single(lights.Added));
        Assert.Equal(1, lights.Clears);
        Assert.Equal(1, lights.Uploads);
        Assert.Equal(["light:12", "Triangles:23:9:True", "light:12", "Triangles:33:9:True"], state.Calls);
        flat.SetupLights(lights, section, plane, true, true, false);
        Assert.Equal(-1, flat.LightIndex);
        Assert.Equal(2, lights.Clears);
        Assert.Equal(1, lights.Uploads);
    }

    [Fact]
    public void FloodDrawRestoresStencilDepthAndTextureStateAfterThreePasses()
    {
        var state = new RecordingState();
        var flat = new Flat(state);
        flat.DrawOtherPlanes(8, 4, floor: false, new(
            new Dictionary<int, IReadOnlyList<Flat.PlaneDraw>>(),
            new Dictionary<int, IReadOnlyList<Flat.PlaneDraw>> { [4] = [new(3, 5, 7)] }));
        flat.DrawFloodPlanes(9, 5, floor: true, new(
            new Dictionary<int, IReadOnlyList<int>> { [5] = [12] },
            new Dictionary<int, IReadOnlyList<int>>()));
        Assert.Equal((17, 4), (flat.FlatVertices, flat.FlatPrimitives));
        Assert.Equal(
        [
            "material:8", "light:7", "TriangleFan:3:5:False", "material:9", "light:-1", "bias:1:128",
            "effect:Stencil", "texture:False", "stencil:0:Increment:1", "TriangleStrip:12:4:False",
            "texture:True", "effect:None", "stencil:1:Keep:2", "depth:False", "TriangleStrip:16:4:False",
            "effect:Stencil", "texture:False", "stencil:1:Decrement:3", "TriangleStrip:12:4:False",
            "texture:True", "depth:True", "effect:None", "bias:0:0", "stencil:0:Keep:0"
        ], state.Calls);
    }

    private sealed class RecordingState : Flat.RenderState
    {
        public VmVsMatrix TextureMatrix { get; } = new();
        public List<string> Calls { get; } = [];
        public void EnableTextureMatrix(bool enabled) => Calls.Add($"matrix:{enabled}");
        public void SetUnclampedMaterial(int texture) => Calls.Add($"material:{texture}");
        public void SetLightIndex(int index) => Calls.Add($"light:{index}");
        public void Draw(Flat.Primitive primitive, int start, int count, bool indexed) =>
            Calls.Add($"{primitive}:{start}:{count}:{indexed}");
        public void SetDepthBias(float factor, float units) => Calls.Add($"bias:{factor}:{units}");
        public void SetEffect(Flat.Effect effect) => Calls.Add($"effect:{effect}");
        public void EnableTexture(bool enabled) => Calls.Add($"texture:{enabled}");
        public void SetStencil(int reference, Flat.StencilOperation operation, Flat.StencilFlags flags) =>
            Calls.Add($"stencil:{reference}:{operation}:{(int)flags}");
        public void EnableDepthTest(bool enabled) => Calls.Add($"depth:{enabled}");
    }

    private sealed class RecordingLights(IReadOnlyList<Flat.Light?> lights) : Flat.DynamicLights
    {
        public IReadOnlyList<IReadOnlyList<Flat.Light?>> Sections { get; } = [lights];
        public List<(int Group, Vector3 Normal, float Distance, bool CheckSide)> Added { get; } = [];
        public int Clears { get; private set; }
        public int Uploads { get; private set; }
        public void Clear() => Clears++;
        public int Add(int portalGroup, Vector3 normal, float distance, Flat.Light light, bool checkSide)
        {
            Added.Add((portalGroup, normal, distance, checkSide));
            return 1;
        }

        public int Upload()
        {
            Uploads++;
            return 12;
        }
    }
}
