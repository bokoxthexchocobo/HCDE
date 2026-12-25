using Sprite = HCDE.Client.VmSwSpriteStyle1481Slice;

namespace HCDE.Client.Tests;

public class VmSwSpriteStyle1481SliceTests
{
    [Fact]
    public void NormalAndTranslucentDrawsSelectTranslationAndBlendPrecision()
    {
        var host = new RecordingHost { Bgra = true };
        var sprite = new Sprite(host);
        Assert.Equal(Sprite.Drawer.Draw, sprite.ColumnDrawer);
        var style = new Sprite.Style(Sprite.Operation.Add, Sprite.Alpha.Source, Sprite.Alpha.InverseSource, Sprite.Flags.None);
        var light = new Sprite.Light(null, 0);
        Assert.True(sprite.SetStyle(style, 1f, 1, 0, light));
        Assert.Equal(Sprite.Drawer.DrawTranslated, sprite.ColumnDrawer);
        Assert.True(sprite.NeedsPalettedInput);
        Assert.Null(sprite.IndexedTranslation);
        Assert.Equal(new uint[] { 0xff123456 }, sprite.BgraTranslation!.Value.ToArray());

        host.Bgra = false;
        Assert.True(sprite.SetStyle(style, 0.5f, 1, 0, light));
        Assert.Equal(Sprite.Drawer.DrawTranslatedAdd, sprite.ColumnDrawer);
        Assert.Equal(new Sprite.BlendTable(Sprite.BlendPrecision.Full, 32), sprite.SourceBlend);
        Assert.Equal(new Sprite.BlendTable(Sprite.BlendPrecision.Full, 32), sprite.DestinationBlend);
        Assert.Equal(new byte[] { 42 }, sprite.IndexedTranslation!.Value.ToArray());

        Assert.True(sprite.SetStyle(style with { Destination = Sprite.Alpha.One }, 0.5f, 1, 0, light));
        Assert.Equal(Sprite.Drawer.DrawAddClampTranslated, sprite.ColumnDrawer);
        Assert.Equal(new Sprite.BlendTable(Sprite.BlendPrecision.Reduced, 64), sprite.DestinationBlend);
        Assert.False(sprite.SetStyle(style, 0f, 0, 0, light));
        Assert.Null(sprite.IndexedTranslation);
        Assert.False(sprite.NeedsPalettedInput);
    }

    [Fact]
    public void InvertedFixedColorAndShadowSetStencilInputs()
    {
        var host = new RecordingHost();
        var sprite = new Sprite(host);
        var style = new Sprite.Style(Sprite.Operation.Subtract, Sprite.Alpha.Source, Sprite.Alpha.One,
            Sprite.Flags.FixedColor | Sprite.Flags.InvertSource);
        Assert.True(sprite.SetStyle(style, 0.5f, 0, 0x00804020, new(null, 0)));
        Assert.Equal(Sprite.Drawer.FillSubClamp, sprite.ColumnDrawer);
        Assert.Equal(0x807fbfdfu, sprite.SourceColorBgra);
        Assert.Equal((32, 16, 8), host.FixedColorRequest);
        Assert.Equal(new Sprite.BlendTable(Sprite.BlendPrecision.Inverse, 32), sprite.SourceBlend);
        Assert.Equal(host.IdentityColormap, host.SelectedBase!.Value);
        Assert.Equal(0, host.SelectedShade);

        Assert.True(sprite.SetStyle(new(Sprite.Operation.Shadow, Sprite.Alpha.Zero, Sprite.Alpha.Zero, 0),
            1f, 0, uint.MaxValue, new(null, 0)));
        Assert.Equal(Sprite.Drawer.FillAdd, sprite.ColumnDrawer);
        Assert.Equal(Sprite.Opaque / 3, sprite.SourceAlpha);
        Assert.Equal(0u, sprite.ColorBgra);
    }

    [Fact]
    public void ShadedDrawerUsesQuantizedAlphaAndFixedCameraLightRules()
    {
        var host = new RecordingHost { FixedLightLevel = 2, FixedLightShade = 1234 };
        var sprite = new Sprite(host);
        var style = new Sprite.Style(Sprite.Operation.Add, Sprite.Alpha.Source, Sprite.Alpha.InverseSource,
            Sprite.Flags.FixedColor | Sprite.Flags.RedIsAlpha);
        var light = new Sprite.Light(new byte[] { 10, 11, 12 }, 0);
        Assert.False(sprite.SetStyle(style, 4095, 0, 0x02000000, light));
        Assert.True(sprite.SetStyle(style, 0.5f, 0, 0x02000000, light));
        Assert.Equal(Sprite.Drawer.Shaded, sprite.ColumnDrawer);
        Assert.True(sprite.NeedsPalettedInput);
        Assert.Equal(12, sprite.ColorIndex);
        Assert.Equal(8, host.SelectedShadeTable);
        Assert.Equal(1234, host.SelectedShade);

        host.FixedColormap = new byte[] { 20, 21, 22 };
        Assert.True(sprite.SetStyle(style with { Destination = Sprite.Alpha.One }, 0.5f, 0, 0x02000000, light));
        Assert.Equal(Sprite.Drawer.AddClampShaded, sprite.ColumnDrawer);
        Assert.Equal(22, sprite.ColorIndex);
        Assert.Equal(0, host.SelectedShade);
    }

    private sealed class RecordingHost : Sprite.Host
    {
        public bool DrawTranslucency => true;
        public bool Bgra { get; set; }
        public float TransSouls => 0.75f;
        public int FixedLightLevel { get; init; } = -1;
        public int FixedLightShade { get; init; }
        public ReadOnlyMemory<byte>? FixedColormap { get; set; }
        public ReadOnlyMemory<byte> IdentityColormap { get; } = new byte[] { 0 };
        public ReadOnlyMemory<byte>? SelectedBase { get; private set; }
        public (int Red, int Green, int Blue) FixedColorRequest { get; private set; }
        public int SelectedShade { get; private set; }
        public int SelectedShadeTable { get; private set; }
        public Sprite.Style CheckFuzz(Sprite.Style style) => style;
        public Sprite.Translation? FindTranslation(int translation) => new(new byte[] { 42 }, new uint[] { 0xff123456 });
        public ReadOnlyMemory<byte> GetShadeColormap(int index)
        {
            SelectedShadeTable = index;
            return new byte[] { 3 };
        }
        public byte PickFixedColor(int red6, int green6, int blue6)
        {
            FixedColorRequest = (red6, green6, blue6);
            return 51;
        }
        public void SetLight(Sprite.Light light) { }
        public void SetLight(int visibility, int shade) => SelectedShade = shade;
        public void SetBaseColormap(ReadOnlyMemory<byte> colormap) => SelectedBase = colormap;
    }
}
