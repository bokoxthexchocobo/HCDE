namespace HCDE.Client.Tests;

public class VmReverbEditor1424SliceTests
{
    [Fact]
    public void LargeNumericSuffixDoesNotInterruptCreation()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var editor = new VmReverbEditor1424Slice(catalog, (_, _) => { });
        editor.Initialize();
        Assert.True(editor.Create("Room 100000", 30, 0));
        Assert.Same(catalog.Find("Room 100000"), editor.Current);
        Assert.Equal("Room 1", editor.SuggestedName);
    }

    [Fact]
    public void SelectionAndCreationPreserveCasePreviewAndPropertySnapshots()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var messages = new List<string>();
        var editor = new VmReverbEditor1424Slice(catalog, (message, mode) => messages.Add(message));
        editor.SelectCommand(["selectenvironment"]);
        Assert.Equal("Off", editor.Current!.Name);
        Assert.Equal(30, editor.SuggestedPrimary);
        Assert.Equal(0, editor.SuggestedSecondary);
        Assert.Equal("Off 1", editor.SuggestedName);
        editor.SelectCommand(["selectenvironment", "generic"]);
        Assert.Equal("Off", editor.Current.Name);
        editor.SetPreview(true);
        Assert.True(editor.Create("Off 1", 30, 0));
        Assert.Same(editor.Current, editor.ForcedEnvironment);
        Assert.Equal("Off 2", editor.SuggestedName);
        var original = editor.Current.Values.GetFloat(1);
        editor.Current.Values.SetFloat(1, 99);
        Assert.Equal(original, catalog.Head.Values.GetFloat(1));
        editor.Revert();
        Assert.Equal(original, editor.Current.Values.GetFloat(1));
        Assert.False(editor.Create("off 1", 30, 1));
        Assert.False(editor.Create("Other", 30, 0));
        Assert.Equal(["An environment with the name 'off 1' already exists",
            "An environment with the ID (30, 0) already exists"], messages);
    }

    [Fact]
    public void IdSearchFindsNativeGapAndTerminatesWhenGroupIsFull()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var editor = new VmReverbEditor1424Slice(catalog, (_, _) => { });
        var properties = catalog.Head.Values;
        catalog.Add(new("First", 30 << 8, false, properties));
        catalog.Add(new("Third", (30 << 8) + 2, false, properties));
        Assert.Equal((ushort)((30 << 8) + 1), editor.FirstFreeId(30 << 8, false));
        for (var secondary = 1; secondary < 256; secondary++)
            catalog.Add(new($"Custom {secondary}", (30 << 8) + secondary, false, properties));
        Assert.Equal((ushort)(130 << 8), editor.FirstFreeId(30 << 8, false));
    }
}
