namespace HCDE.Client;

/// <summary>Reverb environment lookup, definitions and lifecycle from s_environment.cpp.</summary>
public sealed class VmReverb1423Slice
{
    public enum ValueKind { Integer, Float, Flag }
    public sealed record Field(string Name, int Minimum, int Maximum, ValueKind Kind, int Flag);
    public sealed class Properties
    {
        private readonly int[] integers = new int[37];
        private readonly float[] floats = new float[37];
        public int Instance { get; set; }
        public uint Flags { get; set; }
        public int GetInteger(int index) => integers[index];
        public float GetFloat(int index) => floats[index];
        public void SetInteger(int index, int value) => integers[index] = value;
        public void SetFloat(int index, float value) => floats[index] = value;
        internal void Restore(Properties source)
        {
            source.integers.CopyTo(integers, 0);
            source.floats.CopyTo(floats, 0);
            Instance = source.Instance;
            Flags = source.Flags;
        }
        public Properties Copy()
        {
            var copy = new Properties { Instance = Instance, Flags = Flags };
            integers.CopyTo(copy.integers, 0); floats.CopyTo(copy.floats, 0);
            return copy;
        }
    }
    public sealed class Environment(string name, int id, bool builtin, Properties properties, bool softwareWater = false)
    {
        public string Name { get; } = name;
        public int Id { get; } = unchecked((ushort)id);
        public bool Builtin { get; } = builtin;
        public Properties Values { get; } = properties.Copy();
        public bool SoftwareWater { get; } = softwareWater;
        public Environment? Next { get; internal set; }
    }
    public abstract class Scanner
    {
        public abstract string Text { get; }
        public abstract int Number { get; }
        public abstract double Float { get; }
        public abstract bool GetString();
        public abstract void MustGetString();
        public abstract void MustGetStringName(string name);
        public abstract void MustGetNumber();
        public abstract void MustGetFloat();
        public abstract int MustMatchString(IReadOnlyList<string> names);
        public abstract Exception ScriptError(string message);
    }
    public static IReadOnlyList<Field> Fields => VmReverbCatalog1423Data.Fields;
    private static readonly string[] Names = Fields.Select(f => f.Name).Append("}").ToArray();
    private static readonly string[] Bools = ["False", "True"];
    private readonly Action<Environment> release;
    private readonly Environment off;
    public Environment Head { get; private set; }
    public IReadOnlyList<Environment> Defaults { get; }
    public VmReverb1423Slice(Action<Environment> release)
    {
        ArgumentNullException.ThrowIfNull(release);
        this.release = release;
        var catalog = VmReverbCatalog1423Data.Create();
        off = catalog.Off; Head = off; Defaults = Array.AsReadOnly(catalog.Defaults);
    }
    public Environment? Find(string? name)
    {
        if (name is null) return null;
        for (Environment? probe = Head; probe is not null; probe = probe.Next)
            if (string.Equals(probe.Name, name, StringComparison.OrdinalIgnoreCase)) return probe;
        return null;
    }
    public Environment? Find(int id)
    {
        Environment? probe = Head;
        while (probe is not null && probe.Id < id) probe = probe.Next;
        return probe?.Id == id ? probe : null;
    }
    public void Add(Environment settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Environment? previous = null; Environment? probe = Head;
        while (probe is not null && probe.Id < settings.Id) { previous = probe; probe = probe.Next; }
        if (probe is not null && probe.Id == settings.Id)
        {
            if (probe.Builtin) return;
            settings.Next = probe.Next;
            if (previous is null) Head = settings; else previous.Next = settings;
            release(probe);
        }
        else
        {
            settings.Next = probe;
            if (previous is null) Head = settings; else previous.Next = settings;
        }
    }
    public void ReadDefinitions(Scanner scanner)
    {
        while (scanner.GetString())
        {
            var name = scanner.Text;
            scanner.MustGetNumber(); var id1 = scanner.Number;
            scanner.MustGetNumber(); var id2 = scanner.Number;
            scanner.MustGetStringName("{");
            var initialized = new bool[Fields.Count]; var bools = new bool[Fields.Count]; var properties = new Properties();
            while (true)
            {
                scanner.MustGetString(); var index = scanner.MustMatchString(Names);
                if (index >= Fields.Count) break;
                var field = Fields[index];
                if (field.Kind == ValueKind.Float)
                {
                    scanner.MustGetFloat(); properties.SetFloat(index, (float)Math.Clamp(scanner.Float, field.Minimum / 1000.0, field.Maximum / 1000.0));
                }
                else if (field.Kind == ValueKind.Integer)
                {
                    scanner.MustGetNumber(); var value = Math.Clamp(scanner.Number, field.Minimum, field.Maximum); properties.SetInteger(index, value);
                    if (index == 0 && value != scanner.Number) throw scanner.ScriptError("The Environment field is out of range.");
                }
                else
                {
                    scanner.MustGetString(); bools[index] = scanner.MustMatchString(Bools) != 0;
                }
                initialized[index] = true;
            }
            if (!initialized[0]) throw scanner.ScriptError($"Sound {name} is missing an Environment field.");
            var defaults = Defaults[properties.GetInteger(0)].Values;
            for (var i = 0; i < Fields.Count; i++)
            {
                var field = Fields[i];
                if (field.Kind == ValueKind.Float)
                {
                    if (!initialized[i]) properties.SetFloat(i, defaults.GetFloat(i));
                }
                else if (field.Kind == ValueKind.Integer)
                {
                    if (!initialized[i]) properties.SetInteger(i, defaults.GetInteger(i));
                }
                else
                {
                    var mask = 1u << field.Flag;
                    if (initialized[i] ? bools[i] : (defaults.Flags & mask) != 0) properties.Flags |= mask;
                }
            }
            Add(new(name, unchecked((id1 << 8) | id2), false, properties));
        }
    }
    public void UnloadDefinitions()
    {
        Environment? probe = Head; Environment? previousBuiltin = null;
        while (probe is not null)
        {
            var next = probe.Next;
            if (!probe.Builtin)
            {
                if (previousBuiltin is not null) previousBuiltin.Next = probe.Next;
                release(probe);
            }
            else previousBuiltin = probe;
            probe = next;
        }
        Head = off;
    }
}
