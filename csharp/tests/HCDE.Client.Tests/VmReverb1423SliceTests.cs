using System.Globalization;
using System.Text.Json;
using static HCDE.Client.VmReverb1423Slice;
using Reverb = HCDE.Client.VmReverb1423Slice.Environment;

namespace HCDE.Client.Tests;

public class VmReverb1423SliceTests
{
    private sealed class Tokens(IReadOnlyList<string> tokens, List<string> trace) : Scanner
    {
        private int position;
        private string text = "";
        private int number;
        private double single;
        public override string Text => text;
        public override int Number => number;
        public override double Float => single;
        private void Next()
        {
            if (position == tokens.Count) throw ScriptError("Unexpected end of tokens.");
            text = tokens[position++];
        }
        public override bool GetString()
        {
            if (position == tokens.Count) { trace.Add("eof"); return false; }
            Next(); trace.Add("token:" + text); return true;
        }
        public override void MustGetString() { Next(); trace.Add("must:" + text); }
        public override void MustGetStringName(string name)
        {
            MustGetString(); if (text != name) throw ScriptError($"Expected {name}.");
        }
        public override void MustGetNumber()
        {
            Next(); trace.Add("int:" + text);
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) throw ScriptError("Invalid integer token.");
        }
        public override void MustGetFloat()
        {
            Next(); trace.Add("float:" + text);
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out single)) throw ScriptError("Invalid float token.");
        }
        public override int MustMatchString(IReadOnlyList<string> names)
        {
            for (var i = 0; i < names.Count; i++)
                if (string.Equals(names[i], text, StringComparison.OrdinalIgnoreCase)) { trace.Add($"match:{text}:{i}"); return i; }
            throw ScriptError($"Unknown token {text}.");
        }
        public override Exception ScriptError(string message) { trace.Add("error:" + message); return new InvalidDataException(message); }
    }
    private sealed class Capture
    {
        public List<string> Trace { get; } = [];
        public List<Reverb> Released { get; } = [];
        public Action<Reverb>? OnRelease { get; set; }
        public VmReverb1423Slice Scene { get; }
        public Capture()
        {
            Scene = new(environment => {
                Trace.Add("free:" + environment.Name); Trace.Add("delete:" + environment.Id); Released.Add(environment); OnRelease?.Invoke(environment);
            });
        }
        public void Read(params string[] tokens) => Scene.ReadDefinitions(new Tokens(tokens, Trace));
        public Reverb Manual(string name, int id)
        {
            var properties = new Properties { Flags = Scene.Defaults[0].Values.Flags };
            for (var i = 0; i < Fields.Count; i++)
            {
                if (Fields[i].Kind == ValueKind.Integer) properties.SetInteger(i, Scene.Defaults[0].Values.GetInteger(i));
                else if (Fields[i].Kind == ValueKind.Float) properties.SetFloat(i, Scene.Defaults[0].Values.GetFloat(i));
            }
            return new(name, id, false, properties);
        }
    }
    private static IEnumerable<Reverb> Nodes(VmReverb1423Slice scene)
    {
        for (Reverb? node = scene.Head; node is not null; node = node.Next) yield return node;
    }
    private static void AssertSnapshot(JsonElement expected, VmReverb1423Slice scene)
    {
        var actual = Nodes(scene).Take(100).ToArray(); Assert.Equal(expected.GetArrayLength(), actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            var e = expected[i]; var a = actual[i];
            Assert.Equal(e[0].GetString(), a.Name); Assert.Equal(e[1].GetInt32(), a.Id);
            Assert.Equal(e[2].GetInt32(), a.Builtin ? 1 : 0); Assert.Equal(e[3].GetInt32(), a.SoftwareWater ? 1 : 0);
            Assert.Equal(e[4].GetInt32(), a.Values.Instance); Assert.Equal(e[5].GetUInt32(), a.Values.Flags);
            if (e[6].ValueKind == JsonValueKind.Null) continue;
            var values = Fields.Select((field, index) => (field, index)).Where(v => v.field.Kind != ValueKind.Flag)
                .Select(v => v.field.Kind == ValueKind.Integer ? (long)a.Values.GetInteger(v.index) : BitConverter.SingleToUInt32Bits(a.Values.GetFloat(v.index)));
            Assert.Equal(e[6].EnumerateArray().Select(v => v.GetInt64()), values);
        }
    }

    [Fact]
    public void ParserListsLookupsAndPresetDataMatchTwentySixExtractedNativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/reverb1423-native.json")));
        var cases = fixture.RootElement.GetProperty("cases"); var expected = fixture.RootElement.GetProperty("expected");
        Assert.Equal(26, cases.GetArrayLength());
        for (var i = 0; i < cases.GetArrayLength(); i++)
        {
            var c = cases[i]; var e = expected[i]; var capture = new Capture(); var scene = capture.Scene;
            foreach (var manual in c.GetProperty("manual").EnumerateArray()) scene.Add(capture.Manual(manual[0].GetString()!, manual[1].GetInt32()));
            var error = "";
            try { capture.Read(c.GetProperty("tokens").EnumerateArray().Select(s => s.GetString()!).ToArray()); }
            catch (InvalidDataException exception) { error = exception.Message; }
            AssertSnapshot(e.GetProperty("before"), scene);
            Assert.Equal(e.GetProperty("names").EnumerateArray().Select(v => v.GetInt32()), c.GetProperty("names").EnumerateArray().Select(v => scene.Find(v.GetString())?.Id ?? -1));
            Assert.Equal(e.GetProperty("ids").EnumerateArray().Select(v => v.GetInt32()), c.GetProperty("ids").EnumerateArray().Select(v => scene.Find(v.GetInt32())?.Id ?? -1));
            Assert.Equal(e.GetProperty("defaults").EnumerateArray().Select(v => v.GetInt32()), scene.Defaults.Select(v => v.Id));
            if (c.GetProperty("unload").GetBoolean()) scene.UnloadDefinitions();
            AssertSnapshot(e.GetProperty("after"), scene); Assert.Equal(e.GetProperty("error").GetString(), error);
            Assert.Equal(e.GetProperty("trace").EnumerateArray().Select(v => v.GetString()), capture.Trace);
        }
    }

    [Fact]
    public void InheritedPropertiesAreIndependentAndExplicitFalseClearsDefaultFlag()
    {
        var c = new Capture(); var defaults = c.Scene.Defaults[3].Values;
        c.Read("Custom", "2", "3", "{", "Environment", "3", "bDecayTimeScale", "False", "}");
        var parsed = Assert.IsType<Reverb>(c.Scene.Find(515)); Assert.Equal(defaults.GetFloat(6), parsed.Values.GetFloat(6));
        Assert.Equal((defaults.Flags & 255u) & ~1u, parsed.Values.Flags); Assert.Equal(0, parsed.Values.Instance);
        parsed.Values.SetFloat(6, 99); Assert.NotEqual(99, defaults.GetFloat(6)); Assert.False(parsed.SoftwareWater);
    }

    [Fact]
    public void EnvironmentConstructionCopiesNativePropertyValueSemantics()
    {
        var properties = new Properties { Instance = 3, Flags = 7 }; properties.SetFloat(6, 2.5f); properties.SetInteger(3, -1000);
        var first = new Reverb("First", 2, false, properties); var second = new Reverb("Second", 3, false, properties);
        properties.SetFloat(6, 10); first.Values.SetInteger(3, -2000);
        Assert.Equal(2.5f, second.Values.GetFloat(6)); Assert.Equal(-1000, second.Values.GetInteger(3));
        Assert.Equal(3, second.Values.Instance); Assert.Equal(7u, second.Values.Flags);
    }

    [Fact]
    public void BuiltinsAreProtectedAndReplacementIsLinkedBeforeRelease()
    {
        var c = new Capture(); var original = c.Scene.Find(1); c.Scene.Add(c.Manual("Blocked", 1));
        Assert.Same(original, c.Scene.Find(1)); Assert.Empty(c.Released);
        var first = c.Manual("First", 2); var second = c.Manual("Second", 2); c.Scene.Add(first);
        c.OnRelease = released => { Assert.Same(first, released); Assert.Same(second, c.Scene.Find(2)); };
        c.Scene.Add(second); Assert.Same(first, Assert.Single(c.Released)); Assert.Same(original, c.Scene.Find("generic"));
    }

    [Fact]
    public void UnloadRestoresOffAndReleasesOnlyCustomEntriesOnce()
    {
        var c = new Capture(); var off = c.Scene.Head;
        c.Scene.Add(c.Manual("High", 65534)); c.Scene.Add(c.Manual("Low", 2)); c.Scene.Add(c.Manual("Middle", 515));
        c.Scene.UnloadDefinitions(); Assert.Same(off, c.Scene.Head); Assert.Equal(33, Nodes(c.Scene).Count());
        Assert.Equal(new[] { 2, 515, 65534 }, c.Released.Select(v => v.Id));
        c.Scene.UnloadDefinitions(); Assert.Equal(3, c.Released.Count); Assert.True(c.Scene.Find("DSP WATER")!.SoftwareWater);
    }

    [Fact]
    public void IdsNarrowToNativeUnsignedSixteenBits()
    {
        var c = new Capture(); var node = c.Manual("Wrapped", 65538); Assert.Equal(2, node.Id); c.Scene.Add(node);
        Assert.Same(node, c.Scene.Find(2)); Assert.Null(c.Scene.Find(65538));
        c.Read("Blocked", "0", "65537", "{", "Environment", "0", "}"); Assert.Equal("Generic", c.Scene.Find(1)!.Name);
    }

    [Fact]
    public void ParsingErrorsKeepEarlierDefinitionsAndRejectMissingEnvironment()
    {
        var c = new Capture();
        var error = Assert.Throws<InvalidDataException>(() => c.Read("Good", "2", "3", "{", "Environment", "0", "}", "Bad", "3", "4", "{", "Room", "0", "}"));
        Assert.Equal("Sound Bad is missing an Environment field.", error.Message); Assert.NotNull(c.Scene.Find(515)); Assert.Null(c.Scene.Find(772));
    }

    [Fact]
    public void NumericFieldsClampButEnvironmentRangeErrorsAreExplicit()
    {
        var c = new Capture(); c.Read("Clamp", "2", "3", "{", "Environment", "0", "EnvironmentSize", "-10", "Room", "100", "}");
        var values = c.Scene.Find(515)!.Values; Assert.Equal(1, values.GetFloat(1)); Assert.Equal(0, values.GetInteger(3));
        Assert.Equal("The Environment field is out of range.", Assert.Throws<InvalidDataException>(() => c.Read("Bad", "2", "4", "{", "Environment", "26", "}")).Message);
    }
}
