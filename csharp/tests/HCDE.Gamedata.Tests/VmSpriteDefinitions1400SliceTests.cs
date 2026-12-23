namespace HCDE.Gamedata.Tests;

public class VmSpriteDefinitions1400SliceTests
{
    [Fact]
    public void Extend_EnforcesCapacityWithoutMutatingFullStorage()
    {
        var table = Create(Enumerable.Repeat("TROO", 2260).ToArray(), []);
        var voxel = new object();
        for (var i = 0; i < 2259; i++) table.AddVoxel(i, 28, voxel);
        table.AddVoxel(2259, 24, voxel);
        Assert.Equal(65536, table.Frames.Count);
        Assert.Equal(65511, table.Sprites[2259].FrameStart);
        Assert.Throws<InvalidOperationException>(() => table.AddVoxel(2259, 25, voxel));
        Assert.Equal(65536, table.Frames.Count);
        Assert.Equal(25, table.Sprites[2259].FrameCount);
        Assert.Same(voxel, table.Frames[65535].Voxel);
        table.AddVoxel(2259, 24, null);
        Assert.Null(table.Frames[65535].Voxel);
    }

    private static VmSpriteTextureAsset[] Textures(params string[] names) =>
        new[] { new VmSpriteTextureAsset("", false) }.Concat(names.Select(name => new VmSpriteTextureAsset(name))).ToArray();

    private static VmSpriteDefinitions1400Slice<object> Create(string[] names, VmSpriteTextureAsset[] textures) =>
        new(names, textures, [], (_, _) => throw new InvalidOperationException("Unexpected voxel load"),
            message => throw new InvalidOperationException(message));

    [Fact]
    public void Initialize_UsesNewestTextureAndZerosFrameGaps()
    {
        var table = Create(["TROO", "NONE"], Textures("TROOC0", "TROOC0"));
        Assert.Equal(3, table.Sprites[0].FrameCount);
        Assert.Equal(0, table.Sprites[1].FrameCount);
        Assert.All(table.Frames.Take(2), frame => Assert.All(frame.Rotations.TextureIds, id => Assert.Equal(0, id)));
        Assert.All(table.Frames[2].Rotations.TextureIds, id => Assert.Equal(2, id));
        Assert.Equal(0x4f4f5254u, VmSpriteTextureHasher.SpriteNameId("TROO"));
    }

    [Fact]
    public void Initialize_InstallsMirroredSecondaryAndRegistersDirectionalFrames()
    {
        var textures = Textures("TROOA1", "TROOA2A8", "TROOA3A7", "TROOA4A6", "TROOA5");
        var table = Create(["TROO"], textures);
        var frame = Assert.Single(table.Frames).Rotations;
        Assert.Equal(new[] { 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 4, 4, 3, 3, 2, 2 }, frame.TextureIds);
        Assert.Equal((ushort)0xfc00, frame.FlipMask);
        Assert.All(textures.Skip(1), texture => Assert.Equal(0, texture.RotationFrameIndex));
    }

    [Fact]
    public void Initialize_RejectsIncompleteDirectionalFrames()
    {
        Assert.Throws<InvalidOperationException>(() => Create(["TROO"], Textures("TROOA1")));
    }

    [Fact]
    public void Initialize_InvalidPrimarySkipsSecondaryAndReportsDiagnostic()
    {
        var diagnostics = new List<string>();
        var table = new VmSpriteDefinitions1400Slice<object>(["TROO"], Textures("TROO^0A0", "TROOAaB0"), [],
            (_, _) => null, diagnostics.Add);
        Assert.Equal(2, diagnostics.Count);
        Assert.Empty(table.Frames);
    }

    [Fact]
    public void Initialize_VoxelsPreserveSpecificOverridesAndForwardSignedSpin()
    {
        var loaded = new List<(int, int)>();
        var specific = new object();
        var wildcard = new object();
        VmSpriteVoxelLump[] lumps = [new("TROOA-12"), new("TROO 5"), new("TROOB"), new("TROOCbad"), new("TROOD", false)];
        var table = new VmSpriteDefinitions1400Slice<object>(["TROO"], [], lumps,
            (index, spin) => { loaded.Add((index, spin)); return index == 0 ? specific : index == 1 ? wildcard : null; },
            message => throw new InvalidOperationException(message));
        Assert.Equal(new[] { (2, 0), (1, 10), (0, -24) }, loaded);
        Assert.Equal(29, table.Sprites[0].FrameCount);
        Assert.Same(specific, table.Frames[0].Voxel);
        Assert.All(table.Frames.Skip(1), frame => Assert.Same(wildcard, frame.Voxel));
        Assert.All(table.Frames, frame => Assert.All(frame.Rotations.TextureIds, id => Assert.Equal(0, id)));
    }

    [Fact]
    public void Initialize_LaterWildcardDoesNotReplaceSpecificOrEarlierWildcard()
    {
        var values = new[] { new object(), new object(), new object() };
        var table = new VmSpriteDefinitions1400Slice<object>(["TROO"], [],
            [new("TROO"), new("TROO "), new("TROOB")], (index, _) => values[index], _ => { });
        Assert.Same(values[2], table.Frames[1].Voxel);
        Assert.Same(values[1], table.Frames[0].Voxel);
    }

    [Fact]
    public void Extend_RelocatesNonTailFramesAndCopiesRotationStorage()
    {
        var table = Create(["TROO", "POSS"], Textures("TROOA0A0", "POSSA0"));
        var voxel = new object();
        table.AddVoxel(0, 0, voxel);
        var original = table.Frames[0];
        table.ExtendSpriteFrames(0, 2);
        Assert.Equal(2, table.Sprites[0].FrameStart);
        Assert.Equal(5, table.Frames.Count);
        var copy = table.Frames[2];
        Assert.NotSame(original.Rotations.TextureIds, copy.Rotations.TextureIds);
        Assert.Equal(original.Rotations.TextureIds, copy.Rotations.TextureIds);
        Assert.Equal(original.Rotations.FlipMask, copy.Rotations.FlipMask);
        Assert.Same(voxel, copy.Voxel);
        Assert.All(table.Frames.Skip(3), frame =>
        {
            Assert.All(frame.Rotations.TextureIds, id => Assert.Equal(0, id));
            Assert.Equal(0, frame.Rotations.FlipMask);
            Assert.Null(frame.Voxel);
        });
        table.ExtendSpriteFrames(0, 1);
        Assert.Equal(5, table.Frames.Count);
        table.ExtendSpriteFrames(0, 3);
        Assert.Equal(2, table.Sprites[0].FrameStart);
        Assert.Equal(6, table.Frames.Count);
    }

    [Fact]
    public void AddVoxel_ExtendsEmptySpriteAndCanClearAssignment()
    {
        var table = Create(["TROO", "POSS"], Textures("POSSA0"));
        var voxel = new object();
        table.AddVoxel(0, 28, voxel);
        Assert.Equal(1, table.Sprites[0].FrameStart);
        Assert.Equal(29, table.Sprites[0].FrameCount);
        Assert.Same(voxel, table.Frames[29].Voxel);
        table.AddVoxel(0, 28, null);
        Assert.Null(table.Frames[29].Voxel);
        Assert.Throws<ArgumentOutOfRangeException>(() => table.AddVoxel(0, 29, voxel));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.ExtendSpriteFrames(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.ExtendSpriteFrames(0, -1));
    }

    [Theory]
    [InlineData(-1, '0')]
    [InlineData(29, '0')]
    [InlineData(0, 'a')]
    [InlineData(0, 'H')]
    public void Install_RejectsNativeFrameAndRotationLimits(int index, char rotation)
    {
        var max = -1;
        Assert.False(VmSpriteFrameInstall.InstallSpriteLump(new(), 1, index, rotation, false, ref max));
        Assert.Equal(-1, max);
    }

    [Fact]
    public void Finalize_PropagatesOddRotationMirrorsAndTreatsNullTextureAsMissing()
    {
        var frame = new VmSpriteTempFrame();
        Array.Fill(frame.TextureIds, 0);
        var max = -1;
        foreach (var rotation in "9ABCDEFG")
            Assert.True(VmSpriteFrameInstall.InstallSpriteLump(frame, 7, 28, rotation, true, ref max));
        max = 0;
        VmSpriteFrameInstall.FinalizeSpriteFrames(new[] { frame }, ref max);
        Assert.All(frame.TextureIds, id => Assert.Equal(7, id));
        Assert.Equal(ushort.MaxValue, frame.FlipMask);
    }
}
