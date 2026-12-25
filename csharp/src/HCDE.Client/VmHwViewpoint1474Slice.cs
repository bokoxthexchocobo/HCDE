using HCDE.Playsim;
using HCDE.Gamedata;
using Point = HCDE.Client.VmSkyPortal1461Slice.Point;
using Budget = HCDE.Client.VmHwShadowBudget1473Slice;

namespace HCDE.Client;

/// <summary>Collects shadow lights and orchestrates hardware viewpoint passes.</summary>
public sealed class VmHwViewpoint1474Slice(VmShadowMap1265 shadowMap, Budget budget, VmHwViewpoint1474Slice.Host host)
{
    private const int NoShadow = VmShadowMap1265.LightFloats / 4;

    public sealed record Light(Point Position, float Radius, int PortalGroup, bool Active = true,
        bool Shadowmapped = false, bool DontShadowmap = false, int MinQuality = 0)
    {
        public int ShadowIndex { get; internal set; } = NoShadow;
    }

    public sealed record Level(IReadOnlyList<Light> Lights, bool HasDynamicLights, bool NoShadowmap,
        bool Attenuate, object? ShadowTree, object? LevelMesh, VmMapInfoHcdeShadowOverrides? ShadowOptions);
    public sealed record Camera(Level Level, Point ViewOffset, bool Orthographic);
    public sealed record View(Point Position, double YawDegrees, int? Sector, int? PortalGroup);
    public readonly record struct Bounds(int X, int Y, int Width, int Height);

    public interface Eye
    {
        VmVsMatrix Projection(float fov, float ratio, float fovRatio, bool orthographic);
        Point Shift(double yawDegrees);
    }

    public interface Scene
    {
        View Viewpoint { get; }
        object? CameraPlayer { get; }
        void Set3DViewport();
        void SetViewArea();
        int SetFullbrightFlags(object? player);
        void SetFieldOfView(float degrees);
        void SetProjection(VmVsMatrix primary, VmVsMatrix secondary);
        void SetupView(Point shiftedPosition);
        void Process(bool toScreen);
        void EndDrawScene(int? sector);
        void DrawEndScene2D(int? sector);
        void End();
    }

    public interface Host
    {
        Budget.Device? Device { get; }
        bool ForceAllLights { get; }
        bool UseSsao { get; }
        bool GBufferPass { get; }
        int DrawBufferCount { get; }
        Point PortalOffset(int from, int to);
        View SetupFrame(View view, Camera camera);
        void SetShadowTree(object? tree);
        void UpdateShadowMap();
        void SetLevelMesh(object? mesh);
        void SetAttenuation(bool enabled);
        IReadOnlyList<Eye> GetEyes(bool mainScreenView);
        void FirstEye();
        void NextEye(int count);
        void SetViewport(Bounds? bounds);
        void SetSceneRenderTarget(bool useSsao);
        void SetGBufferPass(bool enabled);
        void EnableDrawBuffers(int count);
        Scene StartScene(View view);
        void SetSpecialColormap(int colormap, float flash);
        void BeginPostProcess();
        void PostProcessScene(int colormap, float flash, Action draw2D);
        void EndPostProcess();
    }

    public int LightsGatedByQuality { get; private set; }

    public void CollectLights(IReadOnlyList<Light> lights, Point viewPosition, int viewPortalGroup, float[] rows)
    {
        if (rows.Length != VmShadowMap1265.LightFloats)
            throw new ArgumentException("The shadow buffer must contain 1024 four-component rows.", nameof(rows));

        var limit = Math.Clamp(Math.Min(shadowMap.MaxLights, budget.RuntimeBudgetCap), 0, NoShadow);
        var candidates = new List<(Light Light, double Score)>();
        var gated = 0;
        foreach (var light in lights)
        {
            shadowMap.LightsProcessed++;
            light.ShadowIndex = NoShadow;
            var minimum = Budget.ResolveMinQuality(light.MinQuality);
            if (minimum > 0 && shadowMap.Quality < minimum)
            {
                gated++;
                continue;
            }

            if (light.Active && (light.Shadowmapped || (host.ForceAllLights && !light.DontShadowmap)))
            {
                var position = Add(light.Position, host.PortalOffset(light.PortalGroup, viewPortalGroup));
                var delta = new Point(position.X - viewPosition.X, position.Y - viewPosition.Y, position.Z - viewPosition.Z);
                var radius = (double)light.Radius;
                var score = LengthSquared(delta) / (radius > 1 ? radius * radius : 1);
                candidates.Add((light, score));
            }
        }

        shadowMap.LightsEligible = candidates.Count;
        shadowMap.LightPriorityEnabled = shadowMap.Prioritize ? 1 : 0;
        var ordered = shadowMap.Prioritize ? candidates.OrderBy(candidate => candidate.Score) : candidates.AsEnumerable();
        var index = 0;
        foreach (var (light, _) in ordered.Take(limit))
        {
            shadowMap.LightsShadowmapped++;
            light.ShadowIndex = index;
            var offset = index * 4;
            rows[offset] = (float)light.Position.X;
            rows[offset + 1] = (float)light.Position.Y;
            rows[offset + 2] = (float)light.Position.Z;
            rows[offset + 3] = light.Radius;
            index++;
        }

        shadowMap.LightsBudgetedOut = candidates.Count - index;
        LightsGatedByQuality = gated;
        shadowMap.LightRowsUpdated = Math.Max(index, 1);
        Array.Clear(rows, index * 4, rows.Length - index * 4);
    }

    public int? RenderViewpoint(View view, Camera camera, Bounds? bounds, float fov, float ratio,
        float fovRatio, bool mainView, bool toScreen)
    {
        view = host.SetupFrame(view, camera);
        var level = camera.Level;
        var mainScreenView = mainView && toScreen;
        var device = host.Device;
        if (mainScreenView)
            budget.Apply(level.ShadowOptions, device);

        var hasLights = level.HasDynamicLights || level.Lights.Count != 0;
        var supportsStorage = device is { AllowsStorageBuffers: true, SupportsStorageBuffers: true };
        if (mainScreenView && !level.NoShadowmap && hasLights && shadowMap.Enabled && supportsStorage)
        {
            host.SetShadowTree(level.ShadowTree);
            var position = view.Position;
            var portalGroup = view.PortalGroup ?? 0;
            shadowMap.Collect = rows => CollectLights(level.Lights, position, portalGroup, rows);
            host.UpdateShadowMap();
        }
        else
        {
            host.SetShadowTree(null);
            shadowMap.Collect = null;
        }

        host.SetLevelMesh(level.LevelMesh);
        host.SetAttenuation(level.Attenuate);
        var eyes = host.GetEyes(mainScreenView);
        host.FirstEye();
        for (var index = 0; index < eyes.Count; index++)
        {
            var eye = eyes[index];
            host.SetViewport(bounds);
            if (mainView)
            {
                var useSsao = host.UseSsao;
                host.SetSceneRenderTarget(useSsao);
                host.SetGBufferPass(useSsao);
                host.EnableDrawBuffers(host.DrawBufferCount);
            }

            var scene = host.StartScene(view);
            var eyeView = scene.Viewpoint;
            scene.Set3DViewport();
            scene.SetViewArea();
            var colormap = scene.SetFullbrightFlags(mainView ? scene.CameraPlayer : null);
            host.SetSpecialColormap(colormap, 1);
            scene.SetFieldOfView(fov);

            var cameraOffset = Math.Sqrt(LengthSquared(camera.ViewOffset));
            var inverseDistance = camera.Orthographic && cameraOffset > 0 ? (float)(1 / cameraOffset) : 1f;
            scene.SetProjection(eye.Projection(fov, ratio, fovRatio * inverseDistance, camera.Orthographic),
                eye.Projection(fov, ratio, fovRatio, false));
            scene.SetupView(Add(eyeView.Position, eye.Shift(eyeView.YawDegrees)));
            scene.Process(toScreen);

            if (mainView)
            {
                host.BeginPostProcess();
                if (toScreen)
                    scene.EndDrawScene(view.Sector);
                if (host.GBufferPass)
                {
                    host.SetGBufferPass(false);
                    host.EnableDrawBuffers(1);
                }
                host.PostProcessScene(colormap, 1, () => scene.DrawEndScene2D(view.Sector));
                host.EndPostProcess();
            }

            host.SetSpecialColormap(0, 1);
            scene.End();
            if (eyes.Count - index > 1)
                host.NextEye(eyes.Count);
        }

        return view.Sector;
    }

    private static Point Add(Point a, Point b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    private static double LengthSquared(Point point) => point.X * point.X + point.Y * point.Y + point.Z * point.Z;
}
