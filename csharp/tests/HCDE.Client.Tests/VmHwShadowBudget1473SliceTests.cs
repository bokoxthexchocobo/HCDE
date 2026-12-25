using HCDE.Playsim;
using Budget = HCDE.Client.VmHwShadowBudget1473Slice;

namespace HCDE.Client.Tests;

public class VmHwShadowBudget1473SliceTests
{
    private static readonly Budget.Device Supported = new(true, true, 8192);

    [Fact]
    public void QualityTiersAndRowCapsFollowNativeThresholds()
    {
        Assert.Equal(128, Budget.QualityCapForTextureLimit(255));
        Assert.Equal(1024, Budget.QualityCapForTextureLimit(2047));
        Assert.Equal(8192, Budget.QualityCapForTextureLimit(16384));
        Assert.Equal(64, Budget.BudgetCapForQuality(128));
        Assert.Equal(512, Budget.BudgetCapForQuality(1024));
        Assert.Equal(768, Budget.BudgetCapForQuality(2048));
        Assert.Equal(1024, Budget.BudgetCapForQuality(8192));
        Assert.Equal(0, Budget.ResolveMinQuality(-1));
        Assert.Equal(256, Budget.ResolveMinQuality(1));
        Assert.Equal(8192, Budget.ResolveMinQuality(8));
        Assert.Equal(300, Budget.ResolveMinQuality(300));
    }

    [Fact]
    public void MapProfileRestoresOriginalAfterConsecutiveOverridesEvenWithoutHardware()
    {
        var profile = new Profile { ShadowProfile = 7 };
        var map = new VmShadowMap1265 { Quality = 4096, MaxLights = 500 };
        var controller = new Budget(map, profile);
        controller.Apply(new() { ShadowProfile = 2 }, null);
        controller.Apply(new() { ShadowProfile = 4 }, new(true, false, 512));
        controller.Apply(new() { ShadowProfile = 4 }, null);
        Assert.Equal((0, 0, 0), (map.BudgetHardCap, map.BudgetRuntimeCap, map.BudgetAdaptiveEnabled));
        Assert.Equal((4096, 500), (map.Quality, map.MaxLights));
        controller.Apply(null, null);
        Assert.Equal(new[] { 7, 2, 4, 7 }, profile.Writes);
        Assert.Equal(0, controller.RuntimeBudgetCap);
    }

    [Fact]
    public void CapWritesUseNativeCvarNormalizationAndRecomputeBudgetFromLiveQuality()
    {
        var map = new VmShadowMap1265 { Enabled = true, Quality = 8192, MaxLights = 900 };
        var controller = new Budget(map, new Profile());
        controller.Apply(null, Supported with { MaxTextureSize = 0 });
        Assert.Equal((4096, 900, 1024), (map.Quality, map.MaxLights, map.BudgetHardCap));

        controller.Apply(new() { ShadowQualityCap = 1000, ShadowMaxLightsCap = 50 }, Supported);
        Assert.Equal((128, 50, 50, 50), (map.Quality, map.MaxLights, map.BudgetHardCap, map.BudgetRuntimeCap));
        Assert.Equal(new[] { "quality 4096", "quality 128", "max 50" }, map.Log);
    }

    [Fact]
    public void AdaptiveBudgetHonorsDeadbandClampsAndResetsOnHardCapChange()
    {
        var map = new VmShadowMap1265
        {
            Enabled = true, AutoFallback = false, AutoBudget = true, MaxLights = 100,
            MinLights = 50, TargetMs = 1, Step = 30, UpdateMs = 2
        };
        var controller = new Budget(map, new Profile());
        controller.Apply(null, Supported);
        Assert.Equal((1024, 70, 1), (map.BudgetHardCap, controller.RuntimeBudgetCap, map.BudgetAdaptiveEnabled));

        map.UpdateMs = 1;
        controller.Apply(null, Supported);
        Assert.Equal(70, map.BudgetRuntimeCap);
        map.UpdateMs = 2;
        controller.Apply(null, Supported);
        Assert.Equal(50, map.BudgetRuntimeCap);

        controller.Apply(null, null);
        Assert.Equal(0, map.BudgetRuntimeCap);
        map.UpdateMs = 0;
        controller.Apply(null, Supported);
        Assert.Equal(80, map.BudgetRuntimeCap);

        map.UpdateMs = 1;
        controller.Apply(new() { ShadowMaxLightsCap = 90 }, Supported);
        Assert.Equal((90, 90), (map.BudgetHardCap, map.BudgetRuntimeCap));

        map.Enabled = false;
        controller.Apply(new() { ShadowMaxLightsCap = 90 }, Supported);
        Assert.Equal((90, 0, 0), (map.BudgetHardCap, map.BudgetRuntimeCap, map.BudgetAdaptiveEnabled));
        map.Enabled = true;
        map.AutoBudget = false;
        map.SetMaxLights(60);
        controller.Apply(new() { ShadowMaxLightsCap = 90 }, Supported);
        Assert.Equal((90, 90, 0), (map.BudgetHardCap, map.BudgetRuntimeCap, map.BudgetAdaptiveEnabled));
    }

    [Fact]
    public void ProfileCallbackRunsBeforeCapabilityCapsReadLiveSettings()
    {
        var map = new VmShadowMap1265 { Enabled = true, Quality = 512, MaxLights = 10 };
        var profile = new Profile
        {
            OnWrite = _ =>
            {
                map.SetQuality(4096);
                map.SetMaxLights(900);
            }
        };
        new Budget(map, profile).Apply(new() { ShadowProfile = 3 }, Supported with { MaxTextureSize = 1024 });
        Assert.Equal((1024, 512, 512), (map.Quality, map.MaxLights, map.BudgetRuntimeCap));
    }

    private sealed class Profile : Budget.ProfileSettings
    {
        private int _value;
        public Action<int>? OnWrite { get; init; }
        public List<int> Writes { get; } = [];
        public int ShadowProfile
        {
            get => _value;
            set
            {
                _value = value;
                Writes.Add(value);
                OnWrite?.Invoke(value);
            }
        }
    }
}
