using System.Globalization;
using static HCDE.Client.VmReverb1423Slice;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;

namespace HCDE.Client;

/// <summary>Editor fields, menu population, and REVERBS export from s_reverbedit.cpp.</summary>
public sealed class VmReverbEditing1425Slice(
    VmReverb1423Slice catalog,
    VmReverbEditor1424Slice editor,
    Func<string> documentsPath,
    Func<string, TextWriter?> openWriter,
    Action<string, int> report)
{
    public sealed record SelectEntry(string Label, string Command, bool CloseMenu, bool Enabled, string Visibility);
    public sealed record SaveEntry(string Label, int Index, string Choices);
    public sealed record Selection(int ResultCount, string? Name, int? Id);
    private readonly List<(Environment Environment, bool Selected)> saveState = [];
    private Environment Current => editor.Current ?? throw new InvalidOperationException("No reverb environment is selected.");

    public float GetValue(int index)
    {
        if ((uint)index >= (uint)Fields.Count) return 0;
        var field = Fields[index];
        var values = Current.Values;
        return field.Kind switch
        {
            ValueKind.Integer => values.GetInteger(index),
            ValueKind.Float => values.GetFloat(index),
            _ => (values.Flags & (1u << field.Flag)) == 0 ? 0 : 1
        };
    }

    public double SetValue(int index, double value)
    {
        if ((uint)index >= (uint)Fields.Count) return value;
        var field = Fields[index];
        var values = Current.Values;
        switch (field.Kind)
        {
            case ValueKind.Integer:
                if (double.IsNaN(value)) throw new ArgumentOutOfRangeException(nameof(value));
                var integer = (int)Math.Clamp(value, field.Minimum, field.Maximum);
                values.SetInteger(index, integer);
                return integer;
            case ValueKind.Float:
                var single = Math.Clamp((float)value, field.Minimum / 1000f, field.Maximum / 1000f);
                values.SetFloat(index, single);
                return single;
            default:
                var mask = 1u << field.Flag;
                values.Flags = value == 0 ? values.Flags & ~mask : values.Flags | mask;
                return value;
        }
    }

    public bool GrayCheck() => Current.Builtin;

    public Selection GetSelectedEnvironment(int requested)
    {
        var count = Math.Clamp(requested, 0, 2);
        return new(count, count > 0 ? editor.Current?.Name ?? "" : null,
            count > 1 ? editor.Current?.Id ?? -1 : null);
    }

    private static string Label(Environment environment) =>
        FormattableString.Invariant($"({environment.Id >> 8}, {environment.Id & 255}) {environment.Name}");

    public void FillSelectMenu<T>(string command, IList<T> items, Func<SelectEntry, T?> create) where T : class
    {
        items.Clear();
        for (Environment? node = catalog.Head; node is not null; node = node.Next)
        {
            var entry = create(new(Label(node), $"{command} \"{node.Name}\"", false, true, "Hide"));
            if (entry is not null) items.Add(entry);
        }
    }

    public void FillSaveMenu<T>(IList<T?> items, Func<SaveEntry, T?> create) where T : class
    {
        while (items.Count > 4) items.RemoveAt(items.Count - 1);
        while (items.Count < 4) items.Add(null);
        saveState.Clear();
        for (Environment? node = catalog.Head; node is not null; node = node.Next)
        {
            if (node.Builtin) continue;
            var index = saveState.Count;
            saveState.Add((node, false));
            var entry = create(new(Label(node), index, "OnOff"));
            if (entry is not null) items.Add(entry);
        }
    }

    public bool GetSaveSelection(int index) =>
        (uint)index < (uint)saveState.Count && saveState[index].Selected;

    public void ToggleSaveSelection(int index)
    {
        if ((uint)index >= (uint)saveState.Count) return;
        var item = saveState[index];
        saveState[index] = (item.Environment, !item.Selected);
    }

    public void SaveReverbs(string filename)
    {
        if (saveState.Count == 0) return;
        var selected = saveState.Where(item => item.Selected).Select(item => item.Environment).ToArray();
        if (selected.Length != 0) ExportEnvironments(filename, selected);
        saveState.Clear();
    }

    public void ExportEnvironments(string filename, IReadOnlyList<Environment> environments)
    {
        // Validate before opening the output so invalid presets cannot truncate it.
        foreach (var environment in environments)
        {
            if ((uint)environment.Values.GetInteger(0) >= (uint)catalog.Defaults.Count)
                throw new InvalidDataException($"Invalid reverb preset for '{environment.Name}'.");
        }
        using var writer = openWriter(documentsPath() + filename);
        if (writer is null)
        {
            report("Save failed", 1);
            return;
        }
        foreach (var environment in environments)
        {
            var values = environment.Values;
            var basis = catalog.Defaults[values.GetInteger(0)].Values;
            writer.Write(FormattableString.Invariant($"\"{environment.Name}\" {environment.Id >> 8} {environment.Id & 255}\n{{\n"));
            for (var index = 0; index < Fields.Count; index++)
            {
                var field = Fields[index];
                string? text = null;
                switch (field.Kind)
                {
                    case ValueKind.Integer:
                        var integer = values.GetInteger(index);
                        if (index == 0 || integer != basis.GetInteger(index))
                            text = integer.ToString(CultureInfo.InvariantCulture);
                        break;
                    case ValueKind.Float:
                        var single = values.GetFloat(index);
                        if (single != basis.GetFloat(index))
                        {
                            var thousandths = Math.Round(single * 1000f, MidpointRounding.AwayFromZero);
                            text = (thousandths / 1000).ToString("0.000", CultureInfo.InvariantCulture);
                        }
                        break;
                    default:
                        var mask = 1u << field.Flag;
                        if (((values.Flags ^ basis.Flags) & mask) != 0)
                            text = (values.Flags & mask) != 0 ? "true" : "false";
                        break;
                }
                if (text is not null) writer.Write($"\t{field.Name} {text}\n");
            }
            writer.Write("}\n\n");
        }
    }
}
