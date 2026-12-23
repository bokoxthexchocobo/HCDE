namespace HCDE.Gamedata;

public sealed class VmSpriteTextureAsset(string name, bool isSprite = true)
{
    public string Name { get; } = name;
    public bool IsSprite { get; } = isSprite;
    public int RotationFrameIndex { get; internal set; } = -1;
}

public sealed record VmSpriteVoxelLump(string Name, bool IsVoxel = true);

public sealed class VmSpriteDefinition1400(string name)
{
    public string Name { get; } = name;
    public int FrameStart { get; internal set; }
    public int FrameCount { get; internal set; }
}

public sealed class VmSpriteDefinitionFrame1400<TVoxel> where TVoxel : class
{
    public VmSpriteTempFrame Rotations { get; } = new();
    public TVoxel? Voxel { get; internal set; }
}

/// <summary>Sprite definition assembly and voxel frame extension from sprites.cpp.</summary>
public sealed class VmSpriteDefinitions1400Slice<TVoxel> where TVoxel : class
{
    public const int MaxSpriteFrames = 29;
    private readonly List<VmSpriteDefinition1400> sprites = [];
    private readonly List<VmSpriteDefinitionFrame1400<TVoxel>> frames = [];
    public IReadOnlyList<VmSpriteDefinition1400> Sprites => sprites.AsReadOnly();
    public IReadOnlyList<VmSpriteDefinitionFrame1400<TVoxel>> Frames => frames.AsReadOnly();

    public VmSpriteDefinitions1400Slice(
        IReadOnlyList<string> names,
        IReadOnlyList<VmSpriteTextureAsset> textures,
        IReadOnlyList<VmSpriteVoxelLump> lumps,
        Func<int, int, TVoxel?> loadVoxel,
        Action<string> diagnostic)
    {
        ArgumentNullException.ThrowIfNull(loadVoxel);
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (names.Any(name => name.Length != 4))
            throw new ArgumentException("Sprite names must contain four characters.", nameof(names));
        var textureHeads = Enumerable.Repeat(-1, textures.Count).ToArray();
        var textureNext = new int[textures.Count];
        VmSpriteTextureHasher.BuildSpriteTextureChains(
            textures.Select((texture, index) => (index, texture.Name, texture.IsSprite)).ToArray(),
            textureNext, textureHeads);
        var voxelHeads = Enumerable.Repeat(-1, lumps.Count).ToArray();
        var voxelNext = Enumerable.Repeat(-1, lumps.Count).ToArray();
        var voxelNames = new VmVoxelSpinNameParseResult?[lumps.Count];
        for (var i = 0; i < lumps.Count; i++)
        {
            if (!lumps[i].IsVoxel || !VmVoxelSpinNameParser.TryParse(lumps[i].Name, MaxSpriteFrames, out var parsed)) continue;
            voxelNames[i] = parsed;
            var bucket = (int)((uint)parsed.NameId % (uint)lumps.Count);
            voxelNext[i] = voxelHeads[bucket];
            voxelHeads[bucket] = i;
        }

        foreach (var name in names)
        {
            var sprite = new VmSpriteDefinition1400(name);
            sprites.Add(sprite);
            var temporary = Enumerable.Range(0, MaxSpriteFrames)
                .Select(_ => new VmSpriteDefinitionFrame1400<TVoxel>()).ToArray();
            var nameId = VmSpriteTextureHasher.SpriteNameId(name);
            var maxFrame = -1;
            // Empty resource collections have no hash bucket to visit.
            var hash = textures.Count == 0 ? -1 : textureHeads[nameId % (uint)textures.Count];
            for (; hash != -1; hash = textureNext[hash])
            {
                var textureName = textures[hash].Name;
                if (VmSpriteTextureHasher.SpriteNameId(textureName) != nameId) continue;
                if (Install(hash, textureName[4], textureName[5], false) && textureName.Length >= 7)
                    Install(hash, textureName[6], textureName.Length >= 8 ? textureName[7] : '\0', true);
            }

            hash = lumps.Count == 0 ? -1 : voxelHeads[nameId % (uint)lumps.Count];
            for (; hash != -1; hash = voxelNext[hash])
            {
                var parsed = voxelNames[hash]!;
                if ((uint)parsed.NameId != nameId) continue;
                var voxel = loadVoxel(hash, parsed.SpinPerSecond);
                if (voxel is null) continue;
                if (parsed.Frame is ' ' or '\0')
                {
                    foreach (var frame in temporary) frame.Voxel ??= voxel;
                    maxFrame = MaxSpriteFrames - 1;
                }
                else
                {
                    var index = parsed.Frame - 'A';
                    temporary[index].Voxel = voxel;
                    maxFrame = Math.Max(maxFrame, index);
                }
            }

            VmSpriteFrameInstall.FinalizeSpriteFrames(temporary.Select(frame => frame.Rotations).ToArray(), ref maxFrame);
            if (maxFrame < 0) continue;
            EnsureCapacity(maxFrame);
            sprite.FrameStart = frames.Count;
            sprite.FrameCount = maxFrame;
            for (var i = 0; i < maxFrame; i++)
            {
                if (temporary[i].Rotations.RotateMode == 1)
                    foreach (var id in temporary[i].Rotations.TextureIds) textures[id].RotationFrameIndex = frames.Count;
                frames.Add(temporary[i]);
            }

            bool Install(int textureId, char label, char rotation, bool flipped)
            {
                var index = label - 'A';
                if ((uint)index < MaxSpriteFrames && VmSpriteFrameInstall.InstallSpriteLump(
                    temporary[index].Rotations, textureId, index, rotation, flipped, ref maxFrame)) return true;
                diagnostic($"Invalid sprite frame or rotation: {textures[textureId].Name}");
                return false;
            }
        }
    }

    public void ExtendSpriteFrames(int spriteIndex, int frameIndex)
    {
        if ((uint)spriteIndex >= sprites.Count) throw new ArgumentOutOfRangeException(nameof(spriteIndex));
        if ((uint)frameIndex >= MaxSpriteFrames) throw new ArgumentOutOfRangeException(nameof(frameIndex));
        var sprite = sprites[spriteIndex];
        var desired = frameIndex + 1;
        if (sprite.FrameCount >= desired) return;
        var relocate = sprite.FrameCount != 0 && sprite.FrameStart + sprite.FrameCount != frames.Count;
        EnsureCapacity(relocate ? desired : desired - sprite.FrameCount);
        var newStart = frames.Count;
        if (relocate)
        {
            for (var i = 0; i < sprite.FrameCount; i++)
            {
                var source = frames[sprite.FrameStart + i];
                var copy = new VmSpriteDefinitionFrame1400<TVoxel> { Voxel = source.Voxel };
                source.Rotations.TextureIds.CopyTo(copy.Rotations.TextureIds, 0);
                copy.Rotations.FlipMask = source.Rotations.FlipMask;
                copy.Rotations.RotateMode = source.Rotations.RotateMode;
                frames.Add(copy);
            }
        }
        if (relocate || sprite.FrameCount == 0) sprite.FrameStart = newStart;
        for (var i = sprite.FrameCount; i < desired; i++)
        {
            var blank = new VmSpriteDefinitionFrame1400<TVoxel>();
            Array.Fill(blank.Rotations.TextureIds, 0);
            blank.Rotations.RotateMode = 0;
            frames.Add(blank);
        }
        sprite.FrameCount = desired;
    }

    public void AddVoxel(int spriteIndex, int frameIndex, TVoxel? voxel)
    {
        ExtendSpriteFrames(spriteIndex, frameIndex);
        frames[sprites[spriteIndex].FrameStart + frameIndex].Voxel = voxel;
    }

    private void EnsureCapacity(int additional)
    {
        // Native definitions store their frame offset in an unsigned 16-bit field.
        if (frames.Count + additional > ushort.MaxValue + 1)
            throw new InvalidOperationException("Sprite frame storage exceeds the native 16-bit address space.");
    }
}
