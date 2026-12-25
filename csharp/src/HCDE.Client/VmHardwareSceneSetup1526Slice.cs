using System.Numerics;
using Draw = HCDE.Client.VmHardwareDrawInfo1525Slice;
using Projection = HCDE.Client.VmClipperProjection1464Slice;

namespace HCDE.Client;

/// <summary>Prepares the hardware viewpoint and collects the per-scene draw work.</summary>
public sealed class VmHardwareSceneSetup1526Slice(VmHardwareSceneSetup1526Slice.Host host)
{
    private const uint QuarterTurn = 0x40000000;
    private const int FirstSpecialColormap = 1;
    private const int RealInverseColormap = 5;

    [Flags]
    public enum FullbrightFlags { Fullbright = 1, Nightvision = 2, StealthVision = 4 }
    public enum FullbrightMode { None, Torch, Nightvision, Other }
    public enum Buffer { Vertices, Lights, Bones }
    public sealed record CameraPlayer(int ExtraLight, int FixedColormap, int FixedLightLevel,
        bool ForceFullbright, FullbrightMode Mode);
    public sealed record ViewWindow(int AspectMultiplier, double WidescreenRatio, double FocalTangent);
    public sealed record CameraAngles(float HardwarePitch, float HardwareRoll, double OffsetHorizontalLength,
        Projection.Point? TracerPosition = null);
    public sealed record Portal(object Source, object Payload);

    public interface Host
    {
        int UploadViewpoint(Draw.Uniforms uniforms);
        object AllocateDecal();
        void StartPortalFrame();
        void SetProcessTiming(bool start);
        void Map(Buffer buffer);
        void Unmap(Buffer buffer);
        void RenderBsp(Draw.DrawInfo info, bool drawPlayerSprites);
        void HandleMissingTextures(Draw.DrawInfo info);
        void HandleHackedSubsectors(Draw.DrawInfo info);
        void PrepareUnhandledMissingTextures(Draw.DrawInfo info);
        void DispatchRenderHacks(Draw.DrawInfo info);
    }

    public static int SetFullbrightFlags(Draw.DrawInfo info, CameraPlayer? cameraPlayer, int enhancedStealth,
        ref int viewpointExtraLight)
    {
        info.FullbrightFlags = 0;
        if (cameraPlayer is null)
            return 0;
        if (cameraPlayer.ExtraLight == int.MinValue)
        {
            viewpointExtraLight = 0;
            info.FullbrightFlags = (int)FullbrightFlags.Fullbright;
            return FirstSpecialColormap + RealInverseColormap;
        }
        if (cameraPlayer.FixedColormap != -1)
        {
            var flags = FullbrightFlags.Fullbright;
            if (enhancedStealth > 2)
                flags |= FullbrightFlags.StealthVision;
            info.FullbrightFlags = (int)flags;
            return FirstSpecialColormap + cameraPlayer.FixedColormap;
        }
        if ((cameraPlayer.FixedLightLevel != -1 || cameraPlayer.ForceFullbright) && cameraPlayer.Mode != FullbrightMode.None)
        {
            var flags = FullbrightFlags.Fullbright;
            if (cameraPlayer.Mode == FullbrightMode.Nightvision)
                flags |= FullbrightFlags.Nightvision;
            if (enhancedStealth > (cameraPlayer.Mode == FullbrightMode.Torch ? 1 : 0))
                flags |= FullbrightFlags.StealthVision;
            info.FullbrightFlags = (int)flags;
        }
        return 0;
    }

    public static uint FrustumAngle(Draw.View view, ViewWindow window, float hardwarePitch)
    {
        if (view.OutOfBounds)
            return OutOfBoundsFrustumAngle(view.Projection, window, hardwarePitch);
        var tilt = MathF.Abs(hardwarePitch);
        if (tilt > 46f)
            return uint.MaxValue;
        var angle = BinaryAngle(2 + (45 + tilt / 1.9) * view.Projection.FieldOfView * 48 /
            window.AspectMultiplier / 90);
        return angle >= 2 * QuarterTurn ? uint.MaxValue : angle;
    }

    private static uint OutOfBoundsFrustumAngle(Projection.View view, ViewWindow window, float hardwarePitch)
    {
        var tilt = MathF.Abs(hardwarePitch);
        var aspect = window.AspectMultiplier;
        if (tilt > 89 || (aspect > 36 && tilt > 30) || (aspect > 40 && tilt > 25) ||
            (aspect > 45 && tilt > 20) || (aspect > 47 && tilt > 10))
            return uint.MaxValue;
        var radians = 0.05 + Math.Atan(window.FocalTangent / view.PitchCos) * 48 / aspect;
        var angle = BinaryAngle(radians * (180 / Math.PI));
        return angle >= QuarterTurn ? uint.MaxValue : angle;
    }

    public static Matrix4x4 SetViewMatrix(float roll, float pitch, float yaw, Vector3 translation,
        float pixelStretch, bool mirror, bool planeMirror)
    {
        var mirrorScale = mirror ? -1f : 1f;
        var planeScale = planeMirror ? -pixelStretch : pixelStretch;
        var matrix = new VmVsMatrix();
        matrix.Rotate(roll, 0, 0, 1);
        matrix.Rotate(pitch, 1, 0, 0);
        matrix.Rotate(yaw, 0, mirrorScale, 0);
        matrix.Translate(translation.X * mirrorScale, -translation.Z * planeScale, -translation.Y);
        matrix.Scale(-mirrorScale, planeScale, 1);
        return Snapshot(matrix.Matrix);
    }

    public void SetupView(Draw.DrawInfo info, ViewWindow window, CameraAngles angles, Vector3 translation,
        float pixelStretch, bool mirror = false, bool planeMirror = false)
    {
        var projection = UpdateViewAngle(info.Viewpoint, window, angles);
        info.Viewpoint = info.Viewpoint with { Projection = projection };
        var matrix = SetViewMatrix(angles.HardwareRoll, angles.HardwarePitch, (float)(270 - projection.Yaw),
            translation, pixelStretch, mirror, planeMirror);
        var normal = new VmVsMatrix();
        Span<float> values = stackalloc float[16];
        CopyMatrix(info.ViewUniforms.NormalView, values);
        normal.LoadMatrix(values);
        CopyMatrix(matrix, values);
        normal.ComputeNormalMatrix(values);
        var position = projection.Position;
        info.ViewUniforms = info.ViewUniforms with
        {
            ViewMatrix = matrix,
            NormalView = Snapshot(normal.Matrix),
            CameraPosition = new((float)position.X, (float)position.Z, (float)position.Y, 0)
        };
        info.ViewpointIndex = host.UploadViewpoint(info.ViewUniforms);
    }

    public static Portal? FindPortal(IReadOnlyList<Portal?> portals, object source)
    {
        var index = portals.Count - 1;
        while (index >= 0 && portals[index] is { } portal && !ReferenceEquals(portal.Source, source))
            index--;
        return index >= 0 ? portals[index] : null;
    }

    public object AddDecal(Draw.DrawInfo info, bool onMirror)
    {
        var decal = host.AllocateDecal();
        (onMirror ? info.MirrorDecals : info.Decals).Add(decal);
        return decal;
    }

    public void CreateScene(Draw.DrawInfo info, ViewWindow window, float hardwarePitch, int planeMirrorFlags,
        bool drawPlayerSprites)
    {
        var view = info.Viewpoint;
        var projection = view.Projection;
        var angle = FrustumAngle(view, window, hardwarePitch);
        var yaw = BinaryAngle(projection.Yaw);
        info.Horizontal.Add(Projection.AngleToPseudo(unchecked(yaw + angle)), Projection.AngleToPseudo(unchecked(yaw - angle)));
        projection = projection with { FrustumAngle = angle };
        if (view.OutOfBounds)
        {
            var span = Math.Min(179, 20 + 0.5 * projection.FieldOfView);
            var direction = (planeMirrorFlags & 1) != 0 ? -1 : 1;
            info.Vertical.Add(Projection.PitchToPseudo(direction * hardwarePitch - span),
                Projection.PitchToPseudo(direction * hardwarePitch + span));
            projection = projection with { PitchSin = projection.PitchSin * direction };
        }
        info.Viewpoint = view with { Projection = projection };
        host.StartPortalFrame();
        host.SetProcessTiming(true);
        var verticesMapped = false;
        var lightsMapped = false;
        var bonesMapped = false;
        try
        {
            host.Map(Buffer.Vertices);
            verticesMapped = true;
            host.Map(Buffer.Lights);
            lightsMapped = true;
            host.Map(Buffer.Bones);
            bonesMapped = true;
            host.RenderBsp(info, drawPlayerSprites);
            host.HandleMissingTextures(info);
            host.HandleHackedSubsectors(info);
            host.PrepareUnhandledMissingTextures(info);
            host.DispatchRenderHacks(info);
        }
        finally
        {
            try
            {
                if (lightsMapped)
                    host.Unmap(Buffer.Lights);
            }
            finally
            {
                try
                {
                    if (bonesMapped)
                        host.Unmap(Buffer.Bones);
                }
                finally
                {
                    try
                    {
                        if (verticesMapped)
                            host.Unmap(Buffer.Vertices);
                    }
                    finally
                    {
                        host.SetProcessTiming(false);
                    }
                }
            }
        }
    }

    private static Projection.View UpdateViewAngle(Draw.View view, ViewWindow window, CameraAngles angles)
    {
        var projection = view.Projection;
        var yaw = projection.Yaw * (Math.PI / 180);
        var pitch = projection.Pitch * (Math.PI / 180);
        var (yawSin, yawCos) = Math.SinCos(yaw);
        var (pitchSin, pitchCos) = Math.SinCos(pitch);
        var offset = projection.OffsetPosition;
        if (projection.Orthographic || view.OutOfBounds)
        {
            var position = projection.Position;
            var distance = projection.CameraOffsetLength;
            offset = angles.TracerPosition ?? new(position.X + yawCos * pitchCos * distance,
                position.Y + yawSin * pitchCos * distance, position.Z - pitchSin * distance);
        }
        projection = projection with
        {
            YawSin = yawSin, YawCos = yawCos, PitchSin = pitchSin, PitchCos = pitchCos, OffsetPosition = offset
        };
        if (projection.Orthographic && angles.OffsetHorizontalLength > 0)
        {
            var scale = 1.34396 / projection.CameraOffsetLength * (1 / Math.Tan(projection.FieldOfView * Math.PI / 360));
            projection = projection with { ScreenProjection = scale, ScreenProjectionX = scale * .5 / window.WidescreenRatio };
        }
        return projection;
    }

    private static uint BinaryAngle(double degrees) => unchecked((uint)(long)Math.Round(degrees * (QuarterTurn / 90d)));

    // The row-vector snapshot stores each native column in the corresponding managed row.
    private static Matrix4x4 Snapshot(ReadOnlySpan<float> values) => new(
        values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7],
        values[8], values[9], values[10], values[11], values[12], values[13], values[14], values[15]);

    private static void CopyMatrix(Matrix4x4 matrix, Span<float> values)
    {
        values[0] = matrix.M11; values[1] = matrix.M12; values[2] = matrix.M13; values[3] = matrix.M14;
        values[4] = matrix.M21; values[5] = matrix.M22; values[6] = matrix.M23; values[7] = matrix.M24;
        values[8] = matrix.M31; values[9] = matrix.M32; values[10] = matrix.M33; values[11] = matrix.M34;
        values[12] = matrix.M41; values[13] = matrix.M42; values[14] = matrix.M43; values[15] = matrix.M44;
    }
}
