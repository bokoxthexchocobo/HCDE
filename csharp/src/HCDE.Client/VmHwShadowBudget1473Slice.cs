using HCDE.Gamedata;
using HCDE.Playsim;

namespace HCDE.Client;

/// <summary>Applies map overrides, hardware limits, and adaptive shadow-map budgets.</summary>
public sealed class VmHwShadowBudget1473Slice(VmShadowMap1265 shadowMap, VmHwShadowBudget1473Slice.ProfileSettings profiles)
{
    public interface ProfileSettings
    {
        int ShadowProfile { get; set; }
    }

    public sealed record Device(bool AllowsStorageBuffers, bool SupportsStorageBuffers, int MaxTextureSize);

    private bool _mapOverrideActive;
    private int _previousProfile = -1;
    private bool _adaptiveActive;
    private int _adaptiveRuntimeCap = -1;
    private int _adaptiveLastHardCap = -1;

    public int RuntimeBudgetCap { get; private set; } = 1024;

    public static int QualityCapForTextureLimit(int limit) => limit switch
    {
        >= 8192 => 8192,
        >= 4096 => 4096,
        >= 2048 => 2048,
        >= 1024 => 1024,
        >= 512 => 512,
        >= 256 => 256,
        _ => 128
    };

    public static int BudgetCapForQuality(int quality) => quality switch
    {
        >= 4096 => 1024,
        >= 2048 => 768,
        >= 1024 => 512,
        >= 512 => 256,
        >= 256 => 128,
        _ => 64
    };

    public static int ResolveMinQuality(int value)
    {
        if (value <= 0)
            return 0;
        return value <= 8 ? Math.Min(8192, 128 << value) : value;
    }

    private void ApplyMapProfile(VmMapInfoHcdeShadowOverrides? map)
    {
        var requestedProfile = map?.ShadowProfile ?? -1;
        if (requestedProfile < 0)
        {
            if (_mapOverrideActive)
            {
                if (_previousProfile >= 0 && profiles.ShadowProfile != _previousProfile)
                    profiles.ShadowProfile = _previousProfile;
                _mapOverrideActive = false;
                _previousProfile = -1;
            }
            return;
        }

        if (!_mapOverrideActive)
            _previousProfile = profiles.ShadowProfile;
        _mapOverrideActive = true;
        if (profiles.ShadowProfile != requestedProfile)
            profiles.ShadowProfile = requestedProfile;
    }

    public void Apply(VmMapInfoHcdeShadowOverrides? map, Device? device)
    {
        ApplyMapProfile(map);
        shadowMap.BudgetHardCap = 0;
        shadowMap.BudgetRuntimeCap = 0;
        shadowMap.BudgetAdaptiveEnabled = 0;
        RuntimeBudgetCap = 0;

        if (device is not { AllowsStorageBuffers: true, SupportsStorageBuffers: true })
            return;

        var qualityCap = 8192;
        if (shadowMap.AutoFallback)
        {
            var textureLimit = device.MaxTextureSize <= 0 ? 4096 : device.MaxTextureSize;
            qualityCap = QualityCapForTextureLimit(textureLimit);
        }
        if (map is { ShadowQualityCap: > 0 })
            qualityCap = Math.Min(qualityCap, map.ShadowQualityCap);
        if (shadowMap.Quality > qualityCap)
            shadowMap.SetQuality(qualityCap);

        var hardCap = shadowMap.AutoFallback ? BudgetCapForQuality(shadowMap.Quality) : 1024;
        if (map is { ShadowMaxLightsCap: >= 0 })
            hardCap = Math.Min(hardCap, map.ShadowMaxLightsCap);
        hardCap = Math.Clamp(hardCap, 0, 1024);
        if (shadowMap.MaxLights > hardCap)
            shadowMap.SetMaxLights(hardCap);

        var adaptive = shadowMap.AutoBudget && shadowMap.Enabled;
        var runtimeCap = hardCap;
        if (adaptive)
        {
            var ceiling = Math.Min(Math.Clamp(shadowMap.MaxLights, 0, 1024), hardCap);
            var minimum = Math.Min(Math.Clamp(shadowMap.MinLights, 0, 1024), ceiling);
            if (!_adaptiveActive || _adaptiveLastHardCap != hardCap || _adaptiveRuntimeCap < 0)
                _adaptiveRuntimeCap = ceiling;
            _adaptiveActive = true;
            _adaptiveLastHardCap = hardCap;

            var step = Math.Clamp(shadowMap.Step, 1, 256);
            var measuredMs = shadowMap.UpdateMs;
            var targetMs = shadowMap.TargetMs > 0.25f ? (double)shadowMap.TargetMs : 0.25;
            var highWater = targetMs * 1.20;
            var lowWater = targetMs * 0.70;
            if (measuredMs > highWater && _adaptiveRuntimeCap > minimum)
                _adaptiveRuntimeCap = Math.Max(minimum, _adaptiveRuntimeCap - step);
            else if (measuredMs < lowWater && _adaptiveRuntimeCap < ceiling)
                _adaptiveRuntimeCap = Math.Min(ceiling, _adaptiveRuntimeCap + step);
            _adaptiveRuntimeCap = Math.Clamp(_adaptiveRuntimeCap, minimum, ceiling);
            runtimeCap = _adaptiveRuntimeCap;
        }
        else
        {
            _adaptiveActive = false;
            _adaptiveRuntimeCap = -1;
            _adaptiveLastHardCap = -1;
            if (!shadowMap.Enabled)
                runtimeCap = 0;
        }

        RuntimeBudgetCap = runtimeCap;
        shadowMap.BudgetHardCap = hardCap;
        shadowMap.BudgetRuntimeCap = runtimeCap;
        shadowMap.BudgetAdaptiveEnabled = adaptive ? 1 : 0;
    }
}
