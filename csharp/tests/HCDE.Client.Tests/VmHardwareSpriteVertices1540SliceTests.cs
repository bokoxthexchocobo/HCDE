using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using List = HCDE.Client.VmHardwareDrawList1529Slice;
using Render = HCDE.Client.VmHardwareSpriteRender1539Slice;
using Vertices = HCDE.Client.VmHardwareSpriteVertices1540Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client.Tests;

public class VmHardwareSpriteVertices1540SliceTests
{
    private static readonly List.Sprite Quad = new(new(0, 4), new(4, 4), 8, 2, .1f, .9f, false);
    private static readonly Vertices.Geometry Geometry = new(new(2, 4, 5), default, 270, 0, 0);
    private static readonly Vertices.Options Options = new(1, 270, 0);

    [Fact]
    public void TraditionalBillboardUsesSwizzledWorldCoordinatesAndQuaternionOffsets()
    {
        var sprite = new Render.Sprite();
        var submission = new Vertices.Submission(sprite, Geometry, Options);
        var output = new Vector3[4];
        Assert.False(Vertices.CalculateVertices(CreateInfo(), Quad, submission, output));
        Assert.Equal(new[] { new Vector3(0, 8, 4), new(4, 8, 4), new(0, 2, 4), new(4, 2, 4) }, output);
        var offset = Geometry with { Offset = new(2, 1) };
        Vertices.CalculateVertices(CreateInfo(), Quad, submission with { Geometry = offset }, output);
        Assert.Equal(new Vector3(0, 9, 6), output[0]);
        Assert.Equal(new Vector3(4, 3, 6), output[3]);

        var matrix = Matrix4x4.Identity;
        Vertices.HandleSpriteOffsets(ref matrix, Options with { HardwareYaw = 180 }, new Vector2(2, 1), false);
        AssertVector(new(-2, 1, 0), matrix.Translation);
    }

    [Fact]
    public void FlatSpritesUseFlatStripOrderAndRequestPolygonOffset()
    {
        var sprite = new Render.Sprite { Actor = new(new(), Render.SpriteType.Flat, null) };
        var item = Quad with { First = new(0, 2), Second = new(4, 6) };
        var output = new Vector3[4];
        Assert.True(Vertices.CalculateVertices(CreateInfo(), item, new(sprite, Geometry, Options), output));
        Assert.Equal(new[] { new Vector3(4, 5, 6), new(0, 5, 6), new(4, 5, 2), new(0, 5, 2) }, output);
    }

    [Fact]
    public void FacingCameraAndXYBillboardApplyDistinctYawAndPitchTransforms()
    {
        var info = CreateInfo(new(2, 8, 5));
        var sprite = new Render.Sprite { Actor = new(new(), Render.SpriteType.Face, null) };
        var output = new Vector3[4];
        Vertices.CalculateVertices(info, Quad, new(sprite, Geometry, Options with { FacesCamera = true }), output);
        AssertVector(new(2, 8, 6), output[0]);
        AssertVector(new(2, 8, 2), output[1]);

        var xy = Quad with { Actor = List.SpriteActor.ForceXY };
        Vertices.CalculateVertices(info, xy, new(sprite, Geometry, Options with { HardwarePitch = 90, PixelStretch = 2 }), output);
        AssertVector(new(8, 6, 4), output[0]);
        AssertVector(new(-4, 4, 4), output[3]);
    }

    [Fact]
    public void IsometricTiltPivotsAtBottomOnlyInOrthographicView()
    {
        var sprite = new Render.Sprite { Actor = new(new(), Render.SpriteType.Face, null) };
        var item = Quad with { Actor = List.SpriteActor.Isometric };
        var submission = new Vertices.Submission(sprite, Geometry with { IsometricTilt = 90 }, Options);
        var output = new Vector3[4];
        Vertices.CalculateVertices(CreateInfo(), item, submission, output);
        Assert.Equal(new Vector3(0, 8, 4), output[0]);
        Vertices.CalculateVertices(CreateInfo(ortho: true), item, submission, output);
        AssertVector(new(8, 4, 4), output[0]);
        AssertVector(new(2, 2, 4), (output[2] + output[3]) / 2);
    }

    [Fact]
    public void SpriteSubmissionAllocatesNonpersistentVerticesAndSelectsNativeDrawList()
    {
        var host = new Recorder();
        var renderer = new Vertices(host);
        var info = CreateInfo();
        var wall = new Render.Sprite { Actor = new(new(), Render.SpriteType.Wall, null) };
        var item = renderer.PutSprite(info, Quad, new(wall, Geometry, Options), false);
        Assert.Equal(17, item.VertexIndex);
        Assert.Same(item, Assert.Single(info.DrawLists[(int)Draw.DrawListKind.Models].Items));
        Assert.Equal(new Vector2(0, .1f), host.Uploads[0][0].Uv);
        Assert.Equal(new Vector2(1, .9f), host.Uploads[0][3].Uv);
        var face = new Render.Sprite { Actor = new(new(), Render.SpriteType.Face, null) };
        var sorted = renderer.PutSprite(info, Quad, new(face, Geometry, Options), false);
        Assert.Same(sorted, Assert.Single(info.DrawLists[(int)Draw.DrawListKind.Translucent].Items));
        Assert.NotSame(wall, Assert.IsType<Vertices.Submission>(item.RenderData).Sprite);
    }

    [Fact]
    public void PersistentDrawBuildsVerticesFromTheSplitItemAndModelsUploadLightsOnlyWhenEligible()
    {
        var host = new Recorder { PersistentBuffers = true };
        var renderer = new Vertices(host);
        var info = CreateInfo();
        var actor = new Render.Actor(new(), Render.SpriteType.Face, null);
        var model = new Render.Sprite { ModelFrame = new(), Actor = actor };
        var modelItem = renderer.PutSprite(info, Quad, new(model, Geometry, Options), false);
        Assert.Equal(23, model.DynamicLightIndex);
        Assert.True(modelItem.Model);
        renderer.PutSprite(info, Quad with { Actor = List.SpriteActor.NoDynamicLighting },
            new(model with { }, Geometry, Options), false);
        Assert.Same(actor, Assert.Single(host.LitModels));
        Assert.Empty(host.Uploads);

        var face = new Render.Sprite { Style = ActorRenderStyle.Translucent, Actor = actor };
        var item = renderer.PutSprite(info, Quad, new(face, Geometry, Options), true);
        Assert.Equal(-1, item.VertexIndex);
        Assert.Empty(host.Uploads);
        var drawHost = new VmHardwareSpriteRender1539SliceTests.Recorder { PersistentBuffers = true };
        new Render(drawHost).DrawSprite(info, item with { Second = new(2, 4), URight = .5f }, true, renderer);
        var written = Assert.Single(host.Uploads);
        Assert.Equal(new Vector3(2, 8, 4), written[1].Position);
        Assert.Equal(.5f, written[1].Uv.X);
        Assert.Equal(17, Assert.Single(drawHost.Strips));
    }

    private static Draw.DrawInfo CreateInfo(Projection.Point camera = default, bool ortho = false) => new()
    {
        Viewpoint = new(new(camera, camera, 0, 0, 1, 0, 1, 0) { Orthographic = ortho }, camera, false)
    };

    private static void AssertVector(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 5);
        Assert.Equal(expected.Y, actual.Y, 5);
        Assert.Equal(expected.Z, actual.Z, 5);
    }

    private sealed class Recorder : Vertices.Host
    {
        public bool LightSprites => true;
        public bool HasDynamicLights => true;
        public bool PersistentBuffers { get; init; }
        public List<Render.Actor> LitModels { get; } = [];
        public List<Flat.Vertex[]> Uploads { get; } = [];
        public int UploadModelLights(Render.Actor actor) { LitModels.Add(actor); return 23; }
        public int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices)
        {
            Uploads.Add(vertices.ToArray());
            return 16 + Uploads.Count;
        }
    }
}
