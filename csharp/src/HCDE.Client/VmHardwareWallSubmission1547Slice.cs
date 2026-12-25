using System.Numerics;
using HCDE.Gamedata;
using HCDE.Playsim;
using Colormap = HCDE.Client.VmWallDecal1465Slice.Colormap;
using Render = HCDE.Client.VmHardwareWallRender1546Slice;

namespace HCDE.Client;

/// <summary>Culls dynamic lights against a wall and prepares walls for draw-list submission.</summary>
public sealed class VmHardwareWallSubmission1547Slice(VmHardwareWallSubmission1547Slice.Host host)
{
    private static readonly ActorRenderStyle Additive = ActorRenderStyle.FromDehacked(DehackedRenderStyle.Add);

    public readonly record struct LightNode(VmDynLight1252.Light Light, bool Active, bool DontLightMap);
    public readonly record struct Segment(int SideIndex, bool Polyobject, int? SectionIndex, int PortalGroup,
        Vector2 LineStart, Vector2 LineEnd);
    public readonly record struct Submission(Render.Wall Wall, float ViewDistance, bool Solid);

    public interface Host
    {
        bool LightAdditiveSurfaces { get; }
        bool HasDrawInfo { get; }
        bool FullbrightScene { get; }
        bool HasDynamicLights { get; }
        bool PersistentBuffers { get; }
        Vector2 ViewPosition { get; }
        IReadOnlyList<LightNode?> GetSectionLights(int index);
        IReadOnlyList<LightNode?> GetSideLights(int index);
        int UploadLights(VmDynLight1252 data);
        bool IsMasked(Render.Texture texture);
        Render.Geometry MakeVertices(Render.Wall wall, bool translucent);
        void ProcessDecals(Render.Wall wall);
        void AddWall(Submission submission);
    }

    public int IteratedLights { get; private set; }
    public int DrawnLights { get; private set; }

    public void SetupLights(Render.Wall wall, Segment segment, VmDynLight1252 data)
    {
        foreach (List<float> array in data.Arrays)
            array.Clear();
        data.Log.Clear();
        if ((wall.Style == Additive && !host.LightAdditiveSurfaces) ||
            wall.Type is Render.Kind.FogBoundary or Render.Kind.Mirror or Render.Kind.Color)
            return;

        float startX = (float)wall.Start.X;
        float startY = (float)wall.Start.Y;
        float endX = (float)wall.End.X;
        float endY = (float)wall.End.Y;
        Span<Vector3> corners = stackalloc Vector3[4]
        {
            new(startX, wall.Bottom.X, startY), new(startX, wall.Top.X, startY),
            new(endX, wall.Top.Y, endY), new(endX, wall.Bottom.Y, endY)
        };
        Vector3 normal = wall.Normal;
        var plane = new VmDynLight1252.Plane
        {
            Nx = normal.X, Ny = normal.Y, Nz = normal.Z, D = -normal.X * startX - normal.Z * startY
        };
        var nodes = segment.Polyobject && segment.SectionIndex is int section
            ? host.GetSectionLights(section)
            : host.GetSideLights(segment.SideIndex);
        // The wall normal is horizontal. Either orientation of its in-plane axes gives the same bounds.
        Vector3 right = Vector3.Normalize(new Vector3(normal.Z, 0, -normal.X));
        Vector3 up = Vector3.UnitY;
        foreach (LightNode? node in nodes)
        {
            if (node is not { Active: true, DontLightMap: false } candidate)
                continue;
            IteratedLights++;
            var (x, y, z) = candidate.Light.Relative(segment.PortalGroup);
            Vector3 position = new((float)x, (float)z, (float)y);
            float distance = MathF.Abs(plane.Dist(position.X, position.Y, position.Z));
            float radius = candidate.Light.Radius;
            if (!(radius > 0 && distance < radius))
                continue;
            float scale = 1 / (2 * radius - distance);
            Vector3 near = position + normal * distance;
            if (TouchesPolygon(corners, near, right, up, scale) &&
                data.GetLight(plane, candidate.Light, segment.PortalGroup, checkSide: true))
                DrawnLights++;
        }
        wall.LightIndex = host.UploadLights(data);
    }

    public void PutWall(Render.Wall wall, Segment segment, VmDynLight1252 data, bool translucent)
    {
        int pass = PassFlag(wall.Type);
        translucent |= wall.Texture?.Translucent == true && pass == 2;
        if (translucent)
            wall.TranslucentGeometry = true;

        float distance = 0;
        bool solid = false;
        if (host.HasDrawInfo)
        {
            if (translucent)
            {
                Vector2 midpoint = segment.LineStart + (segment.LineEnd - segment.LineStart) / 2;
                distance = Vector2.DistanceSquared(host.ViewPosition, midpoint);
            }
            bool fullbright = host.FullbrightScene;
            if (fullbright)
            {
                if (wall.Texture is null)
                    return;
                wall.Map = new Colormap(0xffffff, 0, 0, 0, 0);
            }
            if (fullbright || ((wall.Map.Light & 0xffffff) == 0xffffff && wall.LightLevel == 255))
                wall.Glow = false;

            bool lightEligible = host.HasDynamicLights && !fullbright && wall.Texture is not null;
            if (!host.PersistentBuffers)
            {
                if (lightEligible)
                    SetupLights(wall, segment, data);
                wall.Vertices = host.MakeVertices(wall, translucent);
            }
            solid = pass == 1 || (wall.Type == Render.Kind.FloorBlock && wall.Texture is { } texture && !host.IsMasked(texture));
            if (solid && wall.Side is not null && wall.HasAttachedDecals)
            {
                if (host.PersistentBuffers && lightEligible)
                    SetupLights(wall, segment, data);
                host.ProcessDecals(wall);
            }
        }

        host.AddWall(new Submission(wall with { }, distance, solid));
        wall.Lights = null;
        wall.Vertices = new Render.Geometry(wall.Vertices.Index, 0);
        wall.LightIndex = -1;
        wall.TranslucentGeometry = false;
    }

    private static bool TouchesPolygon(ReadOnlySpan<Vector3> corners, Vector3 near, Vector3 right, Vector3 up, float scale)
    {
        int outside = 15;
        foreach (Vector3 corner in corners)
        {
            Vector3 delta = corner - near;
            float u = Vector3.Dot(delta, right) * scale + 0.5f;
            float v = Vector3.Dot(delta, up) * scale + 0.5f;
            int flags = u < 0 ? 1 : u > 1 ? 2 : 0;
            flags |= v < 0 ? 4 : v > 1 ? 8 : 0;
            outside &= flags;
        }
        return outside == 0;
    }

    public static int PassFlag(Render.Kind kind) => kind switch
    {
        Render.Kind.Default => 0,
        Render.Kind.Top or Render.Kind.SingleSided or Render.Kind.Bottom or Render.Kind.Mirror => 1,
        Render.Kind.Middle or Render.Kind.MiddleNoFog or Render.Kind.FloorBlock => 2,
        _ => 3
    };
}
