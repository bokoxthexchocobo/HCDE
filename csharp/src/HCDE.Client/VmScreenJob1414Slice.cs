namespace HCDE.Client;

/// <summary>Cutscene runner lifecycle and dispatch from common/cutscenes/screenjob.cpp.</summary>
public sealed class VmScreenJob1414Slice
{
    public sealed class TypeToken(string name) { public string Name { get; } = name; }
    public abstract record Argument;
    public sealed record ObjectArgument(Runner Value) : Argument;
    public sealed record BoolArgument(bool Value) : Argument;
    public sealed record IntArgument(int Value) : Argument;
    public sealed record StringArgument(string Value) : Argument;
    public sealed record FloatArgument(double Value) : Argument;
    public sealed record EventArgument(ScriptEvent Value) : Argument;
    public enum EventKind { Other, KeyDown }
    public sealed record InputEvent(EventKind Kind, int Key, int Data2 = 0, int Data3 = 0);
    public sealed record ScriptEvent(int Type, int Key, int Data2, int Data3);
    public sealed record Function(int ReturnCount, int ImplicitArgs, IReadOnlyList<TypeToken> ArgumentTypes,
        Func<IReadOnlyList<Argument>, int?> Invoke);
    public sealed record RunnerClass(Func<Runner> CreateNew);
    public sealed class Runner(Action destroy)
    {
        public Function? OnEvent { get; set; }
        public Function? OnTick { get; set; }
        public Function? RunFrame { get; set; }
        public Function? Validate { get; set; }
        internal void Destroy() => destroy();
    }
    public sealed record Definition(string Function = "", string Video = "", string SoundName = "", int SoundId = -1, int FramesPerSecond = 0);
    public sealed class Host
    {
        public required Action<Action> AddMarker { get; init; }
        public required Action<Runner?> Mark { get; init; }
        public required Func<string, RunnerClass?> FindClass { get; init; }
        public required Func<RunnerClass, TypeToken> NewPointer { get; init; }
        public required Func<string, string, Function?> FindFunction { get; init; }
        public required Func<IDisposable> OverrideScale { get; init; }
        public required Func<int, string> GetBinding { get; init; }
        public required Action ToggleConsole { get; init; }
        public required Action<string> DoCommand { get; init; }
        public required Func<InputEvent, ScriptEvent> ConvertEvent { get; init; }
        public required Func<double> TimeFraction { get; init; }
        public required Action ClearScreen { get; init; }
        public required Action ResetFrameTime { get; init; }
        public required Action<Runner> WriteBarrier { get; init; }
        public Action<int>? StartCutscene { get; init; }
        public required Func<string, int> FindSound { get; init; }
        public required Func<int, int> FindSoundByResource { get; init; }
        public required Func<Function?> FindCanWipe { get; init; }
    }

    private readonly Host host;
    private bool markerInstalled;
    public Runner? CurrentRunner { get; set; }
    public RunnerClass? Class { get; private set; }
    public TypeToken? ClassType { get; private set; }
    public Action<bool>? Completion { get; set; }
    public int Ticks { get; private set; }
    public VmScreenJob1414Slice(Host host)
    {
        ArgumentNullException.ThrowIfNull(host);
        this.host = host;
    }

    public void JobInit()
    {
        if (!markerInstalled)
        {
            markerInstalled = true;
            host.AddMarker(() => host.Mark(CurrentRunner));
        }
        Class = host.FindClass("ScreenJobRunner");
        if (Class is null) throw new InvalidOperationException("ScreenJobRunner not defined");
        ClassType = host.NewPointer(Class);
    }

    public Function LookupFunction(string qualifiedName, bool validate = true)
    {
        ArgumentNullException.ThrowIfNull(qualifiedName);
        var separator = qualifiedName.IndexOf('.');
        if (separator <= 0 || separator == qualifiedName.Length - 1)
            throw new InvalidOperationException($"Call to undefined function {qualifiedName}");
        var function = host.FindFunction(qualifiedName[..separator], qualifiedName[(separator + 1)..]);
        if (function is null) throw new InvalidOperationException($"Call to undefined function {qualifiedName}");
        if (validate)
        {
            if (function.ReturnCount != 0) throw BadFunction(qualifiedName, "Return value not allowed");
            if (function.ImplicitArgs != 0) throw BadFunction(qualifiedName, "Must be static");
        }
        return function;
    }

    public void CallCreateFunction(string qualifiedName, Runner runner)
    {
        var function = LookupFunction(qualifiedName);
        if (function.ArgumentTypes.Count != 1) throw BadFunction(qualifiedName, "Must receive precisely one argument.");
        if (!ReferenceEquals(function.ArgumentTypes[0], ClassType)) throw BadFunction(qualifiedName, "Must receive ScreenJobRunner reference.");
        function.Invoke([new ObjectArgument(runner)]);
    }

    public Runner CreateRunner(bool clearBefore = true, int skipType = 0)
    {
        var runner = (Class ?? throw new InvalidOperationException("ScreenJobRunner class is required.")).CreateNew();
        var function = LookupFunction("ScreenJobRunner.Init", false);
        function.Invoke([new ObjectArgument(runner), new BoolArgument(clearBefore), new BoolArgument(false), new IntArgument(skipType)]);
        return runner;
    }

    public void AddGenericVideo(Runner runner, string filename, int soundId, int framesPerSecond)
    {
        var function = LookupFunction("ScreenJobRunner.AddGenericVideo", false);
        function.Invoke([new ObjectArgument(runner), new StringArgument(filename), new IntArgument(soundId), new IntArgument(framesPerSecond)]);
    }

    public int GetSound(Definition definition)
    {
        var id = -1;
        if (definition.SoundName.Length != 0) id = host.FindSound(definition.SoundName);
        if (id == -1) id = host.FindSoundByResource(definition.SoundId);
        return id;
    }

    public void Create(Definition definition, Runner runner)
    {
        if (definition.Function.Length != 0) CallCreateFunction(definition.Function, runner);
        else if (definition.Video.Length != 0) AddGenericVideo(runner, definition.Video, GetSound(definition), definition.FramesPerSecond);
    }

    public void DeleteScreenJob()
    {
        CurrentRunner?.Destroy();
        CurrentRunner = null;
    }

    public void EndScreenJob()
    {
        var completion = Completion;
        Completion = null;
        DeleteScreenJob();
        completion?.Invoke(false);
    }

    public bool ScreenJobResponder(InputEvent input)
    {
        if (input.Kind == EventKind.KeyDown)
        {
            var binding = host.GetBinding(input.Key);
            if (string.Equals(binding, "toggleconsole", StringComparison.OrdinalIgnoreCase))
            {
                host.ToggleConsole();
                return true;
            }
            if (string.Equals(binding, "screenshot", StringComparison.OrdinalIgnoreCase))
            {
                host.DoCommand("screenshot");
                return true;
            }
        }
        var forwarded = host.ConvertEvent(input);
        if (CurrentRunner is { } runner)
        {
            using var scale = OverrideScale();
            if (runner.OnEvent is { } function) return ReturnValue(function.Invoke([new ObjectArgument(runner), new EventArgument(forwarded)])) != 0;
        }
        return false;
    }

    public bool ScreenJobTick()
    {
        Ticks = unchecked(Ticks + 1);
        if (CurrentRunner is { } runner)
        {
            using var scale = OverrideScale();
            if (runner.OnTick is { } function) return ReturnValue(function.Invoke([new ObjectArgument(runner)])) != 0;
        }
        return false;
    }

    public void ScreenJobDraw()
    {
        var fraction = host.TimeFraction();
        if (CurrentRunner is { } runner)
        {
            host.ClearScreen();
            using var scale = OverrideScale();
            if (runner.RunFrame is { } function) function.Invoke([new ObjectArgument(runner), new FloatArgument(fraction)]);
        }
    }

    public bool ScreenJobValidate()
    {
        if (CurrentRunner is { } runner)
        {
            using var scale = OverrideScale();
            if (runner.Validate is { } function)
            {
                var result = ReturnValue(function.Invoke([new ObjectArgument(runner)]));
                host.ResetFrameTime();
                return result != 0;
            }
        }
        return false;
    }

    public bool StartCutscene(Definition definition, int flags, Action<bool>? completion)
    {
        if (definition.Function.Length == 0 && definition.Video.Length == 0 ||
            string.Equals(definition.Function, "none", StringComparison.OrdinalIgnoreCase)) return false;
        Completion = completion;
        CurrentRunner = CreateRunner();
        host.WriteBarrier(CurrentRunner);
        var handled = false;
        try
        {
            Create(definition, CurrentRunner);
            if (!ScreenJobValidate())
            {
                DeleteScreenJob();
                handled = true;
                return false;
            }
            host.StartCutscene?.Invoke(flags & 1);
            handled = true;
            return true;
        }
        finally
        {
            if (!handled) DeleteScreenJob();
        }
    }

    public bool StartCutscene(string functionName, int flags, Action<bool>? completion) =>
        StartCutscene(new Definition(Function: functionName), flags, completion);

    public bool CanWipe()
    {
        if (CurrentRunner is null) return true;
        var function = host.FindCanWipe();
        return function is null || ReturnValue(function.Invoke([new ObjectArgument(CurrentRunner)])) != 0;
    }

    private IDisposable OverrideScale() => host.OverrideScale() ?? throw new InvalidOperationException("Scale override scope is required.");
    private static int ReturnValue(int? value) => value ?? throw new InvalidOperationException("Cutscene method returned no value.");
    private static InvalidOperationException BadFunction(string name, string message) => new($"Bad cutscene function {name}. {message}");
}
