using System.Text.Json;
using static HCDE.Client.VmViewBlend1411Slice;

namespace HCDE.Client.Tests;

public class VmViewBlend1411SliceTests
{
    private static Plane Flat(double z, int side = 0) => new(_ => z, _ => side);
    private static uint[] Bits(Blend b) => [BitConverter.SingleToUInt32Bits(b.R), BitConverter.SingleToUInt32Bits(b.G),
        BitConverter.SingleToUInt32Bits(b.B), BitConverter.SingleToUInt32Bits(b.A)];
    private static Blend ReadBlend(JsonElement values) => new() { R = values[0].GetSingle(), G = values[1].GetSingle(), B = values[2].GetSingle(), A = values[3].GetSingle() };
    private static InventoryItem? Inventory(params Func<uint>?[] callbacks)
    {
        InventoryItem? head = null;
        for (var i = callbacks.Length - 1; i >= 0; i--) head = new(callbacks[i]) { Next = head };
        return head;
    }

    private static (Context Context, Player Player, Func<int> ConversionCount) Read(JsonElement c)
    {
        int I(string key) => c.GetProperty(key).GetInt32();
        uint U(string key) => c.GetProperty(key).GetUInt32();
        float F(string key) => c.GetProperty(key).GetSingle();
        bool B(string key) => c.GetProperty(key).GetBoolean();
        var level = new Level(0xa0204080, 0x40306090);
        var inventory = c.GetProperty("inventory").EnumerateArray().Select(v =>
            v.ValueKind == JsonValueKind.Null ? null : (Func<uint>)(() => v.GetUInt32())).ToArray();
        var actor = new Actor(level) { PainFlash = () => U("pain"), Inventory = Inventory(inventory), IceDamage = B("ice") };
        var player = new Player(actor) { BonusCount = U("bonus"), DamageCount = U("damage"), PoisonCount = I("poison"),
            HazardCount = I("hazard"), FixedColormap = I("fixedmap"), ExtraLight = I("extra"), FixedLightLevel = I("fixedlight"),
            ForceFullbright = B("force"), GetFullbrightMode = () => (FullbrightMode)I("mode"), FadeTo = ReadBlend(c.GetProperty("fadeto")) };
        actor.Player = player;
        var console = new Player(new(level)) { FadeTo = ReadBlend(c.GetProperty("consolefade")) };
        var settings = new Settings { PowerupFade = F("powerup"), PickupFade = F("pickup"), BloodFade = F("blood"), UnderwaterFade = F("underwater"),
            SmoothPain = B("smooth"), PainStrength = F("strength"), PaletteFlash = I("palette"), RenderMode = I("renderer"),
            EnhancedNightVision = B("enhanced"), FakeRadio = B("radio"), FakeRadioStrength = F("radiostrength"), GeometryAo = B("ao"), GeometryAoStrength = F("aostrength") };
        var height = B("height") ? new Sector(Flat(0, I("floorside")), Flat(100, I("ceilside"))) {
            BottomMap = U("bottom"), TopMap = U("top"), MidMap = U("mid") } : null;
        var sector = new Sector(Flat(0), Flat(100)) { HeightSector = height, SelfMap = U("selfmap"), GlobalColormap = U("globalmap"),
            FadeColor = U("fadecolor"), Has3DFloors = B("floors3d"), Lights = c.GetProperty("lights").EnumerateArray().Select(v =>
                new Light(Flat(v[0].GetDouble()), v[1].GetUInt32(), v[2].GetBoolean(), v[3].GetBoolean())).ToArray() };
        var conversions = 0;
        var camera = I("camera") == 0 ? null : I("camera") == 1 ? actor : new Actor(level);
        return (new(sector, console, camera, new(1, 2, c.GetProperty("z").GetDouble()), settings, B("truecolor"),
            _ => { conversions++; return U("conversion"); }), player, () => conversions);
    }

    [Fact]
    public void AllFourFunctionsMatchNativeFloatBitsAndDrawCommands()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "view-blend1411-native.json")));
        var caseIndex = 0;
        foreach (var c in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var (context, player, conversionCount) = Read(c);
            var playerBlend = new Blend { R = 0.2f, G = 0.3f, B = 0.4f, A = 0.25f };
            AddPlayerBlend(player, ref playerBlend, c.GetProperty("maxalpha").GetSingle(), c.GetProperty("maxpain").GetInt32(), context.Settings);
            var result = CalcBlend(context);
            var commands = new List<DrawCommand>();
            DrawBlend(context, 320, 200, commands.Add);
            var actual = JsonSerializer.Serialize(new { player = Bits(playerBlend), calc = Bits(result.Color), mod = result.ModulateColor,
                conversions = conversionCount(), draw = commands.Select(d => new long[] { d.Color, BitConverter.SingleToUInt32Bits(d.Alpha),
                    d.Multiply ? 1 : 0, d.X, d.Y, d.Width, d.Height }).ToArray() });
            var expected = JsonSerializer.Serialize(fixture.RootElement.GetProperty("expected")[caseIndex]);
            Assert.True(expected == actual, $"Case {caseIndex}: expected {expected}; actual {actual}");
            caseIndex++;
        }
        Assert.Equal(24, caseIndex);
    }

    [Fact]
    public void VirtualInventoryAndPainCallsRetainOrderAndInventoryRaisesAlphaCap()
    {
        var calls = new List<string>();
        var actor = new Actor(new(0, 0)) { Inventory = Inventory(
            () => { calls.Add("first"); return 0xc000ff00; }, null,
            () => { calls.Add("second"); return 0x400000ff; }),
            PainFlash = () => { calls.Add("pain"); return 0xffff0000; } };
        var player = new Player(actor) { DamageCount = 100 };
        var blend = new Blend();
        AddPlayerBlend(player, ref blend, 0.5f, 175, new());
        Assert.Equal(new[] { "first", "second", "pain" }, calls);
        Assert.Equal(192 / 255f, blend.A);
        Assert.Equal(100u, player.DamageCount);
        Assert.Equal(0u, player.BonusCount);
    }

    [Fact]
    public void InventoryTraversalFollowsLinksChangedByVirtualBlendCall()
    {
        var calls = new List<string>();
        var skipped = new InventoryItem(() => { calls.Add("skipped"); return 0; });
        var last = new InventoryItem(() => { calls.Add("last"); return 0; });
        InventoryItem? first = null;
        first = new(() => { calls.Add("first"); first!.Next = last; return 0; }) { Next = skipped };
        var player = new Player(new(new(0, 0)) { Inventory = first });
        var blend = new Blend();
        AddPlayerBlend(player, ref blend, 0.5f, 175, new());
        Assert.Equal(new[] { "first", "last" }, calls);
    }

    [Fact]
    public void NonpositiveAlphaIsAnExactNoOpAndExistingAlphaSetsColorWeight()
    {
        var blend = new Blend { R = -0f, G = 0.4f, B = 0.6f, A = 0.25f };
        var before = Bits(blend);
        AddBlend(1, 1, 1, 0, ref blend); AddBlend(1, 1, 1, -1, ref blend);
        Assert.Equal(before, Bits(blend));
        AddBlend(1, 0, 0, 1, ref blend);
        Assert.Equal(0.75f, blend.R); Assert.Equal(0.1f, blend.G);
        Assert.Equal(0.15f, blend.B); Assert.Equal(1, blend.A);
    }

    [Fact]
    public void ThreeDimensionalFloorQueriesUseNextPlaneAndSkipFadeWallsCasters()
    {
        var calls = new List<string>(); var position = new Position(2, 3, 60);
        Plane Query(string name, double height) => new(p => { Assert.Equal(position, p); calls.Add(name); return height; }, _ => throw new InvalidOperationException());
        var sector = new Sector(Query("floor", 0), Flat(100)) { Has3DFloors = true, Lights = [
            new(Query("unused", 100), 0x80ff0000, true, true), new(Query("next1", 50), 0x4000ff00, false, true),
            new(Query("next2", 40), 0x800000ff, true, false)] };
        var context = new Context(sector, new(new(new(0, 0))), null, position, new(), false, _ => throw new InvalidOperationException());
        var result = CalcBlend(context);
        Assert.Equal(new[] { "next1", "next2" }, calls);
        Assert.Equal(255, result.Color.G); Assert.Equal(64 / 255f, result.Color.A);
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(8, true)]
    [InlineData(560, false)]
    [InlineData(561, true)]
    public void HazardPaletteFlashRetainsStrictTimerAndBlinkBoundaries(int count, bool visible)
    {
        var player = new Player(new(new(0x123456, 0))) { HazardCount = count };
        var blend = new Blend();
        AddPlayerBlend(player, ref blend, 0.5f, 175, new() { PaletteFlash = 8 });
        Assert.Equal(visible ? 0.125f : 0, blend.A);
        if (visible) Assert.Equal(0x12 / 255f, blend.R);
    }

    [Fact]
    public void DrawSubmitsMultiplyBeforeAdditiveAndIncludesZeroAlphaCommand()
    {
        var context = new Context(new(Flat(0), Flat(100)) { SelfMap = 0xff112233 }, new(new(new(0, 0))), null, new(), new(), false, _ => 0);
        var commands = new List<DrawCommand>();
        DrawBlend(context, 640, 480, commands.Add);
        Assert.Equal(new[] { new DrawCommand(0xff112233, 1, true, 0, 0, 640, 480),
            new DrawCommand(0xff000000, 0, false, 0, 0, 640, 480) }, commands);
    }

    [Fact]
    public void RequiredNativeCalleesSurfaceFailures()
    {
        var actor = new Actor(new(0, 0)); var player = new Player(actor) { ForceFullbright = true }; actor.Player = player;
        var context = new Context(new(Flat(0), Flat(100)), player, actor, new(), new(), false, _ => 0);
        Assert.Throws<InvalidOperationException>(() => CalcBlend(context));
        Assert.Throws<ArgumentNullException>(() => DrawBlend(context, 1, 1, null!));
        var conversionFailure = context with { Camera = null, TrueColor = true, BlendForColormap = _ => throw new InvalidOperationException("conversion failed") };
        Assert.Throws<InvalidOperationException>(() => CalcBlend(conversionFailure));
        Assert.Throws<InvalidOperationException>(() => DrawBlend(context with { Camera = null }, 1, 1, _ => throw new InvalidOperationException("draw failed")));
    }
}
