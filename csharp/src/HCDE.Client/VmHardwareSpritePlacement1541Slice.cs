using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Fake = HCDE.Client.VmHardwareFakeFlat1466Slice;
using Flat = HCDE.Client.VmHwFlat1471Slice;
using List = HCDE.Client.VmHardwareDrawList1529Slice;
using Render = HCDE.Client.VmHardwareSpriteRender1539Slice;
using Vertices = HCDE.Client.VmHardwareSpriteVertices1540Slice;
using Plane = HCDE.Client.VmSkyPortal1461Slice.PlaneEquation;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;

namespace HCDE.Client;

/// <summary>Places sprites in sector light bands and prepares particles for hardware drawing.</summary>
public sealed class VmHardwareSpritePlacement1541Slice(Vertices vertices, VmHardwareSpritePlacement1541Slice.Host host)
{
    private const float NativeFloatEpsilon = 1.1920928955078125e-7f;

    public sealed record Sector(Fake.Sector Geometry, int SpriteLight, IReadOnlyList<Render.LightBand> LightBands);
    public sealed record ClipVolume(Plane Top, Plane Bottom, bool ThisInside);
    public sealed record ClipActor(Point Position, Fake.Sector Sector, IReadOnlyList<ClipVolume> Volumes,
        double FloorZ, double CeilingZ, double FloorClip = 0, bool Player = false, bool Monster = false,
        bool Inventory = false, bool Corpse = false, bool IceCorpse = false,
        bool FloatBob = false, bool OnActor = false, bool NoGravity = false);
    public sealed record ClipSettings(int Mode, float Threshold, float Factor);

    [Flags]
    public enum ParticleTraits { Fullbright = 1, IgnoreTimeFreeze = 2, AllowShaders = 4, LocalAnimation = 8 }
    public sealed record Particle(Render.Particle DrawParticle, Point Position, Point Velocity, float Alpha, float Size,
        ActorRenderStyle Style, uint Color, int? Texture = null, ParticleTraits Traits = 0,
        Vertices.ParticleFlags Billboard = 0, float Roll = 0, float RollVelocity = 0, bool AnimationValid = false);
    public sealed record Visual(object Handle, bool ValidTexture, bool IsParticle, int LightLevel, float ScaleX,
        int ParticleType = -1);
    public sealed record ParticleSettings(Vertices.Options VertexOptions, int LightLevelOffset,
        bool NoColoredSpriteLighting, bool Paused, bool Frozen, int DefaultParticleStyle,
        int RoundTexture, int SmoothTexture, double LevelTime, double FocalTangent);
    public sealed record PreparedParticle(List.Sprite Item, Vertices.Submission Submission);

    public interface Host
    {
        Render.Texture? FindTexture(int id, bool allowReplacement);
        int? AnimateParticleTexture(Particle particle, double time);
        double ModifyParticleFraction(Particle particle, double fraction);
        PreparedParticle AdjustVisualThinker(Draw.DrawInfo info, Visual visual, Sector sector, PreparedParticle initial);
    }

    public int RenderedSprites { get; private set; }

    public List.Sprite SplitSprite(Draw.DrawInfo info, List.Sprite item, Vertices.Submission submission,
        Sector sector, Point actorPosition, bool translucent, int lightLevelOffset, bool noColoredSpriteLighting)
    {
        var sprite = submission.Sprite;
        for (var index = 0; index < sector.LightBands.Count; index++)
        {
            var bottomPlane = index + 1 < sector.LightBands.Count ? sector.LightBands[index + 1].Plane : sector.Geometry.Floor.Plane;
            var limit = Math.Max(bottomPlane.HeightAt(actorPosition), item.Z2);
            if (limit >= item.Z1)
                continue;

            var band = sector.LightBands[index];
            var color = CopyLight(sprite.Colormap, band.Light.Map);
            if (noColoredSpriteLighting)
                color = color with { Light = VmWallDecal1465Slice.Decolorize(color.Light) };
            if ((sprite.ThingColor & 0xffffff) != 0xffffff)
                color = color with { Light = MultiplyLight(color.Light, sprite.ThingColor) };
            var copy = sprite with { LightLevel = Flat.RescaleLightLevel(band.Light.Level, lightLevelOffset), Colormap = color };
            var boundaryV = (float)(item.VTop + (limit - item.Z1) * (item.VBottom - item.VTop) / (item.Z2 - item.Z1));
            var split = item with { Z2 = (float)limit, VBottom = boundaryV };
            item = item with { Z1 = (float)limit, VTop = boundaryV };
            vertices.PutSprite(info, split, submission with { Sprite = copy }, translucent);
        }
        return item;
    }

    public static List.Sprite PerformSpriteClipAdjustment(List.Sprite item, ClipActor actor, Point position,
        float spriteHeight, ClipSettings settings)
    {
        var clipActor = (actor.Player || actor.Monster || actor.Inventory) && (actor.IceCorpse || !actor.Corpse);
        if ((!clipActor && settings.Mode <= 1) || actor.FloatBob)
            return item;
        var smarterClip = !clipActor && settings.Mode == 3;
        float? bottom = null;
        float? top = null;
        if (actor.Volumes.Count != 0)
        {
            foreach (var volume in actor.Volumes)
            {
                if (volume.ThisInside)
                    continue;
                var floorHeight = (float)volume.Top.HeightAt(position);
                var ceilingHeight = (float)volume.Bottom.HeightAt(position);
                if (floorHeight == actor.FloorZ)
                    bottom = floorHeight;
                if (ceilingHeight == actor.CeilingZ)
                    top = ceilingHeight;
                if (bottom.HasValue && top.HasValue)
                    break;
            }
        }
        else if (!actor.Sector.IgnoreHeightSector && actor.Sector.HeightSector is { } control && actor.OnActor &&
            actor.FloorZ == control.Floor.Plane.HeightAt(position))
        {
            bottom = (float)actor.FloorZ;
            top = (float)actor.CeilingZ;
        }
        bottom ??= (float)(actor.Sector.Floor.Plane.HeightAt(actor.Position) - actor.FloorClip);
        top ??= (float)actor.Sector.Ceiling.Plane.HeightAt(position);

        var diffBottom = Math.Min(0, item.Z2 + 1 - bottom.Value);
        var diffTop = item.Z1 - 1 - top.Value;
        var livingGroundMonster = actor.Monster && !actor.NoGravity && !actor.Corpse;
        if (smarterClip)
        {
            if (actor.Corpse || spriteHeight > MathF.Abs(diffBottom))
                diffBottom *= ClipRatio(diffBottom, spriteHeight, settings.Factor);
            if (diffBottom == 0)
            {
                if (diffTop <= 0 || (diffTop >= settings.Threshold && (!livingGroundMonster || diffTop > settings.Threshold)))
                    diffTop = 0;
                if (spriteHeight > MathF.Abs(diffTop))
                    diffTop *= ClipRatio(diffTop, spriteHeight, settings.Factor);
                item = item with { Z2 = item.Z2 - diffTop, Z1 = item.Z1 - diffTop };
            }
        }
        if (diffBottom <= -settings.Threshold && (!livingGroundMonster || diffBottom < -1.8 * settings.Threshold))
            diffBottom = 0;
        return item with { Z2 = item.Z2 - diffBottom, Z1 = item.Z1 - diffBottom };
    }

    public List.Sprite? ProcessParticle(Draw.DrawInfo info, Particle? particle, Sector sector, Visual? visual,
        ParticleSettings settings)
    {
        if (particle is null || particle.Alpha <= 0 || visual is { ValidTexture: false })
            return null;

        var light = Flat.RescaleLightLevel(visual?.LightLevel ?? sector.SpriteLight, settings.LightLevelOffset);
        var fullbright = (particle.Traits & ParticleTraits.Fullbright) != 0;
        var fullbrightScene = (info.FullbrightFlags & 1) != 0;
        var map = sector.Geometry.Colormap;
        if (fullbrightScene)
        {
            map = new(0xffffff, 0, 0, 0, 0);
        }
        else if (!fullbright)
        {
            for (var index = 0; index < sector.LightBands.Count; index++)
            {
                var plane = index + 1 < sector.LightBands.Count ? sector.LightBands[index + 1].Plane : sector.Geometry.Floor.Plane;
                if (plane.HeightAt(particle.Position) >= particle.Position.Z)
                    continue;
                var band = sector.LightBands[index];
                light = Flat.RescaleLightLevel(band.Light.Level, settings.LightLevelOffset);
                map = CopyLight(map, band.Light.Map);
                break;
            }
            if (settings.NoColoredSpriteLighting)
                map = map with { Light = VmWallDecal1465Slice.Decolorize(map.Light) };
        }
        else
        {
            light = 255;
            map = map with { Light = 0xffffff, Desaturation = 0, BlendFactor = 0 };
        }

        var sprite = new Render.Sprite
        {
            LightLevel = light,
            FogLevel = Math.Clamp(sector.Geometry.Light, 0, 255),
            Alpha = particle.Alpha,
            OverrideShader = (particle.Traits & ParticleTraits.AllowShaders) != 0 ? -1 : 0,
            Style = particle.Style.Operation == ActorBlendOperation.None ? ActorRenderStyle.Translucent : particle.Style,
            Colormap = map,
            Fullbright = fullbright,
            ThingColor = particle.Color | 0xff000000,
            Particle = particle.DrawParticle,
            Lights = sector.LightBands.Count != 0 && !fullbrightScene && !fullbright ? sector.LightBands : null
        };
        var fraction = host.ModifyParticleFraction(particle, info.Viewpoint.TicFraction);
        if (settings.Paused || (settings.Frozen && (particle.Traits & ParticleTraits.IgnoreTimeFreeze) == 0))
            fraction = 0;
        PreparedParticle prepared;
        if (visual is { IsParticle: false })
        {
            var initial = new PreparedParticle(new(default, default, 0, 0, 0, 0, false),
                new(sprite with { NoAlphaTest = true }, new(default, default, 0, 0, 0), settings.VertexOptions));
            prepared = host.AdjustVisualThinker(info, visual, sector, initial);
        }
        else
        {
            prepared = PrepareParticleQuad(info, particle, visual, settings, fraction, sprite);
        }
        var item = vertices.PutSprite(info, prepared.Item, prepared.Submission, prepared.Submission.Sprite.NoAlphaTest);
        RenderedSprites++;
        return item;
    }

    private PreparedParticle PrepareParticleQuad(Draw.DrawInfo info, Particle particle, Visual? visual,
        ParticleSettings settings, double fraction, Render.Sprite sprite)
    {
        var custom = visual is null && particle.Texture is > 0;
        var animated = visual is null && (particle.Traits & ParticleTraits.LocalAnimation) != 0 && particle.AnimationValid;
        var style = visual is not null
            ? (visual.ParticleType == -1 ? settings.DefaultParticleStyle : visual.ParticleType)
            : (custom ? 2 : settings.DefaultParticleStyle);
        var texture = style switch
        {
            1 => settings.RoundTexture,
            2 when animated => host.AnimateParticleTexture(particle, settings.LevelTime + fraction),
            2 when custom => particle.Texture,
            2 => settings.SmoothTexture,
            _ => null
        };
        sprite = sprite with
        {
            Texture = texture is > 0 ? host.FindTexture(texture.Value, allowReplacement: !animated) : null,
            NoAlphaTest = style == 2 || particle.Alpha < 1f - NativeFloatEpsilon
        };

        var point = new Vector3(
            (float)particle.Position.X + (float)(particle.Velocity.X * fraction),
            (float)particle.Position.Y + (float)(particle.Velocity.Y * fraction),
            (float)particle.Position.Z + (float)(particle.Velocity.Z * fraction));
        var roll = (particle.Billboard & Vertices.ParticleFlags.Roll) != 0
            ? particle.Roll + (float)(particle.RollVelocity * fraction) : 0;
        var radius = (visual?.ScaleX ?? particle.Size) * (style == 1 ? 1.3f / 7 : style == 2 ? 2.5f / 7 : 1f / 7);
        var stretch = settings.VertexOptions.PixelStretch;
        radius /= MathF.Sqrt(stretch);
        var view = info.Viewpoint.Projection;
        var dx = (float)(view.YawCos * radius * stretch);
        var dy = (float)(view.YawSin * radius);
        var depth = (float)(((point.X - view.Position.X) * view.YawCos + (point.Y - view.Position.Y) * view.YawSin)
            * settings.FocalTangent);
        var hasTexture = texture is > 0;
        var item = new List.Sprite(new(point.X + dy, point.Y - dx), new(point.X - dy, point.Y + dx),
            point.Z - radius, point.Z + radius, 0, hasTexture ? 1 : 0, false)
        {
            URight = hasTexture ? 1 : 0,
            Depth = depth
        };
        sprite = sprite with { Position = new(point.X, point.Y, point.Z) };
        var geometry = new Vertices.Geometry(point, default, 0, 0, roll, ParticleFlags: particle.Billboard,
            ValidParticleTexture: particle.Texture is > 0);
        return new(item, new(sprite, geometry, settings.VertexOptions));
    }

    private static float ClipRatio(float difference, float spriteHeight, float factor) =>
        Math.Clamp(MathF.Abs(difference) * factor / (spriteHeight + 1), .5f, 1);

    private static Colormap CopyLight(Colormap map, Colormap light) =>
        map with { Light = light.Light, Desaturation = light.Desaturation, BlendFactor = light.BlendFactor };

    private static uint MultiplyLight(uint light, uint tint)
    {
        var red = (((light >> 16) & 255) * ((tint >> 16) & 255)) >> 8;
        var green = (((light >> 8) & 255) * ((tint >> 8) & 255)) >> 8;
        var blue = ((light & 255) * (tint & 255)) >> 8;
        return (light & 0xff000000) | (red << 16) | (green << 8) | blue;
    }
}
