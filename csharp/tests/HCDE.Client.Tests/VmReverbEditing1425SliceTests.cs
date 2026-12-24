namespace HCDE.Client.Tests;

public class VmReverbEditing1425SliceTests
{
    [Fact]
    public void SavingWithoutCheckedRowsDoesNotOpenDestination()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var editor = new VmReverbEditor1424Slice(catalog, (_, _) => { });
        editor.Initialize();
        Assert.True(editor.Create("Custom", 30, 0));
        var actions = new VmReverbEditing1425Slice(catalog, editor, () => "",
            _ => throw new InvalidOperationException("The destination would be truncated."), (_, _) => { });
        actions.FillSaveMenu(new List<string?>(), entry => entry.Label);
        actions.SaveReverbs("existing.txt");
        actions.ToggleSaveSelection(0);
        Assert.False(actions.GetSaveSelection(0));
    }

    [Fact]
    public void EditsAndSaveMenuExportOnlySelectedOverrides()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var editor = new VmReverbEditor1424Slice(catalog, (_, _) => { });
        var writer = new StringWriter();
        var actions = new VmReverbEditing1425Slice(catalog, editor, () => "docs/", path =>
        {
            Assert.Equal("docs/reverbs.txt", path);
            return writer;
        }, (_, _) => throw new InvalidOperationException("Unexpected failure"));
        editor.Initialize();
        Assert.True(actions.GrayCheck());
        Assert.True(editor.Create("Custom", 30, 1));
        Assert.False(actions.GrayCheck());
        Assert.Equal(new VmReverbEditing1425Slice.Selection(2, "Custom", 7681), actions.GetSelectedEnvironment(3));
        Assert.Equal(-10000d, actions.SetValue(3, -20000));
        Assert.Equal(-10000f, actions.GetValue(3));
        actions.SetValue(11, -0.125);
        actions.SetValue(31, 0);
        actions.SetValue(35, 1);
        Assert.Equal(0f, actions.GetValue(31));

        var items = new List<string?> { "1", "2", "3", "4", "stale" };
        actions.FillSaveMenu(items, entry => $"{entry.Index} {entry.Label} {entry.Choices}");
        Assert.Equal(new[] { "1", "2", "3", "4", "0 (30, 1) Custom OnOff" }, items);
        actions.ToggleSaveSelection(1);
        Assert.False(actions.GetSaveSelection(1));
        actions.ToggleSaveSelection(0);
        Assert.True(actions.GetSaveSelection(0));
        actions.SaveReverbs("reverbs.txt");
        Assert.False(actions.GetSaveSelection(0));
        Assert.Equal("\"Custom\" 30 1\n{\n\tEnvironment 0\n\tReflectionsPanX -0.125\n\tbDecayTimeScale false\n\tbEchoTimeScale true\n}\n\n", writer.ToString());
    }

    [Fact]
    public void MenuFactoryControlsRowsAndExportChecksPresetBeforeOpening()
    {
        var catalog = new VmReverb1423Slice(_ => { });
        var editor = new VmReverbEditor1424Slice(catalog, (_, _) => { });
        var messages = new List<string>();
        var calls = 0;
        var actions = new VmReverbEditing1425Slice(catalog, editor, () => "", _ => { calls++; return null; },
            (message, mode) => messages.Add($"{mode}: {message}"));
        Assert.Equal(new VmReverbEditing1425Slice.Selection(2, "", -1), actions.GetSelectedEnvironment(2));
        var items = new List<VmReverbEditing1425Slice.SelectEntry>();
        actions.FillSelectMenu("selectenvironment", items, entry => entry.Label.EndsWith(" Off") ? entry : null);
        Assert.Equal("selectenvironment \"Off\"", Assert.Single(items).Command);
        editor.Initialize();
        Assert.True(editor.Create("Custom", 30, 0));
        var selected = editor.Current!;
        selected.Values.SetInteger(0, 26);
        Assert.Throws<InvalidDataException>(() => actions.ExportEnvironments("file", [selected]));
        Assert.Equal(0, calls);
        actions.ExportEnvironments("file", []);
        Assert.Equal("1: Save failed", Assert.Single(messages));
    }
}
