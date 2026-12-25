using System.Numerics;
using HCDE.Playsim;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Flat = HCDE.Client.VmHwFlat1470Slice;
using List = HCDE.Client.VmHardwareDrawList1529Slice;
using Render = HCDE.Client.VmHardwareSpriteRender1539Slice;

namespace HCDE.Client;

/// <summary>Builds hardware sprite vertices and submits sprites or models to scene draw lists.</summary>
public sealed class VmHardwareSpriteVertices1540Slice(VmHardwareSpriteVertices1540Slice.Host host)
{
    [Flags]
    public enum ParticleFlags { NoXY = 1, NoFaceCamera = 2, FaceCamera = 4, Roll = 8, RollCenter = 16 }

    public sealed record Geometry(Vector3 Position, Vector2 Offset, float Yaw, float Pitch, float Roll,
        float ActorYaw = 0, float AngledRollOffset = 0, float IsometricTilt = 0,
        ParticleFlags ParticleFlags = 0, bool ValidParticleTexture = false,
        bool VoxelModel = false, bool NoPerPixelModelLighting = false);

    public sealed record Options(float PixelStretch, float HardwareYaw, float HardwarePitch,
        int BillboardMode = 0, bool BillboardParticles = true, bool FacesCamera = false,
        bool ForceCameraPreference = false);

    public sealed record Submission(Render.Sprite Sprite, Geometry Geometry, Options Options);

    public interface Host
    {
        bool LightSprites { get; }
        bool HasDynamicLights { get; }
        bool PersistentBuffers { get; }
        int UploadModelLights(Render.Actor actor);
        int AllocateVertices(ReadOnlySpan<Flat.Vertex> vertices);
    }

    public static void HandleSpriteOffsets(ref Matrix4x4 matrix, Options view, Vector2 offset, bool xyBillboard)
    {
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Radians(270 - view.HardwareYaw));
        var pitch = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Radians(xyBillboard ? view.HardwarePitch : 0));
        var rotation = yaw * pitch;
        var position = Vector3.Transform(Vector3.UnitY, rotation) * offset.X +
            Vector3.Transform(Vector3.UnitZ, rotation) * offset.Y;
        Translate(ref matrix, Swizzle(position));
    }

    public static bool CalculateVertices(Draw.DrawInfo info, List.Sprite item, Submission submission, Span<Vector3> vertices)
    {
        var sprite = submission.Sprite;
        var geometry = submission.Geometry;
        var view = submission.Options;
        var flags = item.Actor.GetValueOrDefault();
        var actor = sprite.Actor;
        var particle = sprite.Particle is not null;
        var position = geometry.Position;
        var center = new Vector3((item.First.X + item.Second.X) * .5f, (item.First.Y + item.Second.Y) * .5f,
            (item.Z1 + item.Z2) * .5f);
        var matrix = Matrix4x4.Identity;
        if (actor?.SpriteType == Render.SpriteType.Flat)
        {
            Translate(ref matrix, Swizzle(position));
            Rotate(ref matrix, Vector3.UnitY, 270 - geometry.Yaw);
            Rotate(ref matrix, Vector3.UnitX, -geometry.Pitch);
            if ((flags & List.SpriteActor.RollCenter) != 0)
            {
                Translate(ref matrix, new(center.X - position.X, 0, center.Y - position.Y));
                Rotate(ref matrix, Vector3.UnitY, -geometry.Roll);
                Translate(ref matrix, new(-center.X, -position.Z, -center.Y));
            }
            else
            {
                Rotate(ref matrix, Vector3.UnitY, -geometry.Roll);
                Translate(ref matrix, -Swizzle(position));
            }
            vertices[0] = Vector3.Transform(new(item.Second.X, position.Z, item.Second.Y), matrix);
            vertices[1] = Vector3.Transform(new(item.First.X, position.Z, item.Second.Y), matrix);
            vertices[2] = Vector3.Transform(new(item.Second.X, position.Z, item.First.Y), matrix);
            vertices[3] = Vector3.Transform(new(item.First.X, position.Z, item.First.Y), matrix);
            return true;
        }

        var particleFlags = geometry.ParticleFlags;
        var angledRoll = actor is not null && (flags & List.SpriteActor.AngledRoll) != 0;
        var xyBillboard = !angledRoll &&
            ((particle && view.BillboardParticles && (particleFlags & ParticleFlags.NoXY) == 0) ||
             ((flags & List.SpriteActor.ForceY) == 0 && (view.BillboardMode == 1 || (flags & List.SpriteActor.ForceXY) != 0)));
        var facesCamera = view.FacesCamera;
        if (!view.ForceCameraPreference)
        {
            if (actor is not null)
                facesCamera = FacingCamera(facesCamera, (flags & List.SpriteActor.NoFaceCamera) != 0,
                    (flags & List.SpriteActor.FaceCamera) != 0);
            else if (particle && geometry.ValidParticleTexture)
                facesCamera = FacingCamera(facesCamera, (particleFlags & ParticleFlags.NoFaceCamera) != 0,
                    (particleFlags & ParticleFlags.FaceCamera) != 0);
        }
        var rollActor = actor is not null && (flags & List.SpriteActor.Roll) != 0;
        var roll = rollActor || (particle && (particleFlags & ParticleFlags.Roll) != 0);
        var wall = actor?.SpriteType == Render.SpriteType.Wall;
        var useOffsets = (actor is not null && (flags & List.SpriteActor.RollCenter) == 0) ||
            (particle && (particleFlags & ParticleFlags.RollCenter) == 0);
        var isometric = actor is not null && (flags & List.SpriteActor.Isometric) != 0;
        var pivotOffset = position - center;
        var pivot = Swizzle(center);
        var rollOffset = Swizzle(pivotOffset);
        var angle = Radians(270 - view.HardwareYaw);
        if (xyBillboard || facesCamera || wall)
        {
            Translate(ref matrix, pivot);
            Scale(ref matrix, 1, 1 / view.PixelStretch, 1);
            if (geometry.Offset != Vector2.Zero)
                HandleSpriteOffsets(ref matrix, view, geometry.Offset, xyBillboard: true);
            if (facesCamera && !wall)
            {
                var camera = info.Viewpoint.Projection.Position;
                var relativeAngle = 270 - view.HardwareYaw +
                    (float)(Math.Atan2(-(float)(center.Y - camera.Y), (float)(center.X - camera.X)) * 180 / Math.PI);
                Rotate(ref matrix, Vector3.UnitY, relativeAngle);
            }
            if (wall)
            {
                if (rollActor)
                {
                    if (useOffsets)
                        Translate(ref matrix, rollOffset);
                    var (sin, cos) = MathF.SinCos(Radians(geometry.Yaw));
                    Rotate(ref matrix, new(cos, 0, sin), geometry.Roll);
                    if (useOffsets)
                        Translate(ref matrix, -rollOffset);
                }
            }
            else
            {
                var (sin, cos) = MathF.SinCos(angle);
                if (roll && useOffsets)
                    Translate(ref matrix, rollOffset);
                if (xyBillboard)
                    Rotate(ref matrix, new(-sin, 0, cos), -view.HardwarePitch);
                if (roll)
                    Rotate(ref matrix, new(cos, 0, sin), geometry.Roll);
                if (roll && useOffsets)
                    Translate(ref matrix, -rollOffset);
            }
            Scale(ref matrix, 1, view.PixelStretch, 1);
            Translate(ref matrix, -pivot);
        }
        else
        {
            if (geometry.Offset != Vector2.Zero)
                HandleSpriteOffsets(ref matrix, view, geometry.Offset, xyBillboard: false);
            if (roll)
            {
                var rollDegrees = geometry.Roll;
                var pitchDegrees = 0f;
                var rollAngle = angle;
                if (angledRoll)
                {
                    rollDegrees %= 360;
                    var camera = info.Viewpoint.Projection;
                    var actorAngle = geometry.ActorYaw + geometry.AngledRollOffset;
                    rollAngle = Radians((float)(camera.Yaw + actorAngle - 90));
                    var relative = center - new Vector3((float)camera.Position.X, (float)camera.Position.Y, (float)camera.Position.Z);
                    if (useOffsets)
                        relative += pivotOffset;
                    var tilt = Matrix4x4.Identity;
                    var (sinAxis, cosAxis) = MathF.SinCos(Radians(actorAngle));
                    Rotate(ref tilt, new(cosAxis, sinAxis, 0), -rollDegrees);
                    var tilted = Vector3.Transform(relative, tilt);
                    pitchDegrees = 270 - (float)(Math.Atan2(tilted.Y, tilted.X) * 180 / Math.PI);
                }

                Translate(ref matrix, pivot);
                if (useOffsets)
                    Translate(ref matrix, rollOffset);
                Scale(ref matrix, 1, 1 / view.PixelStretch, 1);
                if (angledRoll)
                    Rotate(ref matrix, Vector3.UnitY, -view.HardwareYaw);
                var (sin, cos) = MathF.SinCos(rollAngle);
                Rotate(ref matrix, new(cos, 0, sin), rollDegrees);
                if (angledRoll)
                    Rotate(ref matrix, Vector3.UnitY, pitchDegrees);
                Scale(ref matrix, 1, view.PixelStretch, 1);
                if (useOffsets)
                    Translate(ref matrix, -rollOffset);
                Translate(ref matrix, -pivot);
            }
            if (isometric && info.Viewpoint.Projection.Orthographic)
            {
                var bottomPivot = new Vector3(center.X, item.Z2, center.Y);
                var (sin, cos) = MathF.SinCos(angle);
                Translate(ref matrix, bottomPivot);
                Rotate(ref matrix, new(-sin, 0, cos), -geometry.IsometricTilt);
                Translate(ref matrix, -bottomPivot);
            }
        }
        vertices[0] = Vector3.Transform(new(item.First.X, item.Z1, item.First.Y), matrix);
        vertices[1] = Vector3.Transform(new(item.Second.X, item.Z1, item.Second.Y), matrix);
        vertices[2] = Vector3.Transform(new(item.First.X, item.Z2, item.First.Y), matrix);
        vertices[3] = Vector3.Transform(new(item.Second.X, item.Z2, item.Second.Y), matrix);
        return false;
    }

    public List.Sprite PutSprite(Draw.DrawInfo info, List.Sprite item, Submission submission, bool translucent)
    {
        var sprite = submission.Sprite;
        var geometry = submission.Geometry;
        var flags = item.Actor.GetValueOrDefault();
        sprite.DynamicLightIndex = sprite.ModelFrame is not null && !geometry.VoxelModel && !geometry.NoPerPixelModelLighting &&
            sprite.Style.Operation != ActorBlendOperation.Shadow && host.LightSprites && host.HasDynamicLights &&
            (info.FullbrightFlags & 1) == 0 && !sprite.Fullbright && sprite.Actor is { } actor &&
            (flags & List.SpriteActor.NoDynamicLighting) == 0 ? host.UploadModelLights(actor) : -1;
        if (sprite.Actor is { } spriteActor)
        {
            flags &= ~(List.SpriteActor.Wall | List.SpriteActor.Flat);
            flags |= spriteActor.SpriteType switch
            {
                Render.SpriteType.Wall => List.SpriteActor.Wall,
                Render.SpriteType.Flat => List.SpriteActor.Flat,
                _ => 0
            };
        }
        item = item with
        {
            VertexIndex = -1,
            Center = new(geometry.Position.X, geometry.Position.Y),
            Model = sprite.ModelFrame is not null,
            Particle = sprite.Particle is not null,
            Actor = sprite.Actor is null ? null : flags,
            RenderData = submission
        };
        if (!host.PersistentBuffers)
            item = CreateVertices(info, item);
        sprite.VertexIndex = item.VertexIndex;
        item = item with { RenderData = submission with { Sprite = sprite with { } } };
        var sorted = translucent || sprite.Actor is null ||
            (sprite.ModelFrame is null && sprite.Actor.SpriteType != Render.SpriteType.Wall);
        var kind = sorted ? Draw.DrawListKind.Translucent : Draw.DrawListKind.Models;
        info.DrawLists[(int)kind].Add(item);
        return item;
    }

    public List.Sprite CreateVertices(Draw.DrawInfo info, List.Sprite item)
    {
        var submission = item.RenderData as Submission
            ?? throw new InvalidOperationException("The draw-list sprite has no hardware vertex submission.");
        if (submission.Sprite.ModelFrame is not null)
            return item;
        Span<Vector3> positions = stackalloc Vector3[4];
        submission.Sprite.PolygonOffset = CalculateVertices(info, item, submission, positions);
        Span<Flat.Vertex> vertices =
        [
            new(positions[0], new(item.ULeft, item.VTop)), new(positions[1], new(item.URight, item.VTop)),
            new(positions[2], new(item.ULeft, item.VBottom)), new(positions[3], new(item.URight, item.VBottom))
        ];
        return item with { VertexIndex = host.AllocateVertices(vertices) };
    }

    private static bool FacingCamera(bool preference, bool noFace, bool face) => !noFace && (face || preference);
    private static float Radians(float degrees) => degrees * (MathF.PI / 180);
    private static Vector3 Swizzle(Vector3 point) => new(point.X, point.Z, point.Y);

    // The managed row-vector transform pre-multiplies the native column-vector operations.
    private static void Translate(ref Matrix4x4 matrix, Vector3 value) => matrix = Matrix4x4.CreateTranslation(value) * matrix;
    private static void Scale(ref Matrix4x4 matrix, float x, float y, float z) => matrix = Matrix4x4.CreateScale(x, y, z) * matrix;
    private static void Rotate(ref Matrix4x4 matrix, Vector3 axis, float degrees) =>
        matrix = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), Radians(degrees)) * matrix;
}
