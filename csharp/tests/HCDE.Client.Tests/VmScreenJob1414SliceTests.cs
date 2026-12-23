using System.Globalization;
using System.Text.Json;
using static HCDE.Client.VmScreenJob1414Slice;

namespace HCDE.Client.Tests;

public class VmScreenJob1414SliceTests
{
    private sealed class Scope(Capture owner) : IDisposable
    {
        public void Dispose() { owner.Depth--; owner.Trace.Add("scale:exit"); }
    }
    private sealed class Capture
    {
        public List<string> Trace { get; } = [];
        public List<Action> Markers { get; } = [];
        public Dictionary<string, Function> Functions { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<Runner, int> Ids { get; } = [];
        public TypeToken Token { get; } = new("runnerptr");
        public VmScreenJob1414Slice Scene { get; }
        public int Depth { get; set; }
        public bool MissingClass { get; set; }
        public bool HasWipe { get; set; }
        public int WipeValue { get; set; }
        public int NamedResult { get; set; }
        public int ResolvedResult { get; set; }
        public string Failure { get; set; }
        private int nextId;
        public Capture(JsonElement? options = null)
        {
            bool B(string name, bool fallback = true) => options is { } c ? c.GetProperty(name).GetBoolean() : fallback;
            int I(string name, int fallback = 0) => options is { } c ? c.GetProperty(name).GetInt32() : fallback;
            string S(string name, string fallback = "") => options is { } c ? c.GetProperty(name).GetString()! : fallback;
            MissingClass = B("missingclass", false); HasWipe = B("wipe"); WipeValue = I("wipevalue");
            NamedResult = I("named", 5); ResolvedResult = I("resolved", 9); Failure = S("failure");
            Function Add(string name, int returns, int implicitArgs, IReadOnlyList<TypeToken> types, Func<IReadOnlyList<Argument>, int?> invoke)
            {
                var function = new Function(returns, implicitArgs, types, args =>
                {
                    Trace.Add("call:" + name + string.Concat(args.Select(a => "|" + Encode(a))));
                    return invoke(args);
                });
                Functions.Add(name, function); return function;
            }
            Add("ScreenJobRunner.Init", 1, 1, [Token, Token, Token, Token], _ => null);
            Add("ScreenJobRunner.AddGenericVideo", 1, 1, [Token, Token, Token, Token], _ => null);
            Add("Build.Scene", I("badreturn"), I("badimplicit"), [B("badtype", false) ? new("other") : Token], _ => { Fail("build"); return null; });
            Add("virtual.OnEvent", 1, 1, [Token], _ => { Fail("event"); return 3; });
            Add("virtual.OnTick", 1, 1, [Token], _ => { Fail("tick"); return -2; });
            Add("virtual.RunFrame", 1, 1, [Token], _ => { Fail("frame"); return 0; });
            Add("virtual.Validate", 1, 1, [Token], _ => { Fail("validate"); return I("valid", 1); });
            Add("global.CanWipe", 1, 1, [Token], _ => WipeValue);
            var runnerClass = new RunnerClass(() =>
            {
                var id = ++nextId; Trace.Add("create:" + id);
                var runner = new Runner(() => Trace.Add("destroy:" + id)) {
                    OnEvent = B("event") ? Functions["virtual.OnEvent"] : null,
                    OnTick = B("tick") ? Functions["virtual.OnTick"] : null,
                    RunFrame = B("frame") ? Functions["virtual.RunFrame"] : null,
                    Validate = B("validate") ? Functions["virtual.Validate"] : null };
                Ids.Add(runner, id); return runner;
            });
            Scene = new(new Host {
                AddMarker = marker => { Trace.Add("marker:add"); Markers.Add(marker); },
                Mark = runner => Trace.Add("mark:" + (runner is null ? 0 : Ids[runner])),
                FindClass = name => { Trace.Add("class:" + name); return MissingClass ? null : runnerClass; },
                NewPointer = _ => { Trace.Add("pointer:new"); return Token; },
                FindFunction = (cls, name) => { var key = cls + "." + name; Trace.Add("function:" + key); return Functions.GetValueOrDefault(key); },
                OverrideScale = () => { Depth++; Trace.Add("scale:enter"); return new Scope(this); },
                GetBinding = key => { Trace.Add("binding:" + key); return S("binding"); },
                ToggleConsole = () => Trace.Add("toggle"), DoCommand = command => Trace.Add("command:" + command),
                ConvertEvent = input => { Trace.Add("event:convert"); return new((int)input.Kind, input.Key, input.Data2, input.Data3); },
                TimeFraction = () => { Trace.Add("timefrac"); return 0.375; }, ClearScreen = () => Trace.Add("clear"),
                ResetFrameTime = () => Trace.Add("resetframe"), WriteBarrier = runner => Trace.Add("barrier:" + Ids[runner]),
                StartCutscene = B("startcallback") ? flags => { Trace.Add("start:" + flags); Fail("start"); } : null,
                FindSound = name => { Trace.Add("sound:name:" + name); return NamedResult; },
                FindSoundByResource = id => { Trace.Add("sound:res:" + id); return id < 0 ? -1 : ResolvedResult; },
                FindCanWipe = () => { Trace.Add("wipe:find"); return HasWipe ? Functions["global.CanWipe"] : null; }
            });
        }
        private void Fail(string phase)
        {
            if (Failure == phase) throw new InvalidOperationException(phase + " failed");
        }
        private string Encode(Argument argument) => argument switch
        {
            ObjectArgument a => "obj:" + Ids[a.Value], BoolArgument a => "bool:" + (a.Value ? 1 : 0),
            IntArgument a => "int:" + a.Value, StringArgument a => "str:" + a.Value,
            FloatArgument a => "float:" + BitConverter.DoubleToInt64Bits(a.Value).ToString(CultureInfo.InvariantCulture),
            EventArgument a => $"event:{a.Value.Type},{a.Value.Key},{a.Value.Data2},{a.Value.Data3}",
            _ => throw new InvalidOperationException("Unexpected VM argument.")
        };
    }

    [Fact]
    public void LifecycleDispatchErrorsAndReentrancyMatchTwentyTwoNativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "screen-job1414-native.json")));
        var index = 0;
        foreach (var c in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            var capture = new Capture(c); var scene = capture.Scene;
            var started = false; var inputResult = false; var tick = false; var wipe = false; var completions = 0; var error = "";
            try
            {
                scene.JobInit(); if (c.GetProperty("twice").GetBoolean()) scene.JobInit();
                void Complete(bool value)
                {
                    completions++; capture.Trace.Add("complete:" + (value ? 1 : 0));
                    if (c.GetProperty("nested").GetBoolean()) scene.EndScreenJob();
                }
                var definition = new Definition(c.GetProperty("function").GetString()!, c.GetProperty("video").GetString()!,
                    c.GetProperty("sound").GetString()!, c.GetProperty("resid").GetInt32(), c.GetProperty("fps").GetInt32());
                started = c.GetProperty("useString").GetBoolean() ? scene.StartCutscene(definition.Function, c.GetProperty("flags").GetInt32(), Complete) :
                    scene.StartCutscene(definition, c.GetProperty("flags").GetInt32(), Complete);
                foreach (var marker in capture.Markers) marker();
                inputResult = scene.ScreenJobResponder(new(c.GetProperty("keydown").GetBoolean() ? EventKind.KeyDown : EventKind.Other, 7, 8, 9));
                tick = scene.ScreenJobTick(); scene.ScreenJobDraw(); wipe = scene.CanWipe();
                scene.EndScreenJob(); scene.EndScreenJob(); foreach (var marker in capture.Markers) marker();
            }
            catch (InvalidOperationException failure) { error = failure.Message; }
            var actual = JsonSerializer.Serialize(new { trace = capture.Trace,
                state = new[] { started ? 1 : 0, inputResult ? 1 : 0, tick ? 1 : 0, wipe ? 1 : 0, completions, scene.Ticks, capture.Depth,
                    scene.CurrentRunner is null ? 0 : 1, scene.Completion is null ? 0 : 1, capture.Markers.Count }, error });
            var expected = JsonSerializer.Serialize(fixture.RootElement.GetProperty("expected")[index]);
            Assert.True(expected == actual, $"Native screen-job case {index}: expected {expected}; actual {actual}");
            index++;
        }
        Assert.Equal(22, index);
    }

    [Fact]
    public void CompletionIsDetachedBeforeDestroyAndNestedCompletionRunsExactlyOnce()
    {
        var capture = new Capture(); var scene = capture.Scene; scene.JobInit(); var count = 0;
        Assert.True(scene.StartCutscene("Build.Scene", 3, value =>
        {
            Assert.False(value); Assert.Null(scene.CurrentRunner); Assert.Null(scene.Completion);
            count++; scene.EndScreenJob();
        }));
        scene.EndScreenJob(); scene.EndScreenJob();
        Assert.Equal(1, count); Assert.Equal(1, capture.Trace.Count(t => t.StartsWith("destroy:", StringComparison.Ordinal)));
    }

    [Fact]
    public void ScaleRestoresOnThrowAndMissingMethodsStillEnterAndLeaveScope()
    {
        var capture = new Capture(); var scene = capture.Scene; scene.JobInit(); scene.CurrentRunner = scene.CreateRunner();
        scene.CurrentRunner.OnTick = new(1, 1, [], _ => throw new InvalidOperationException("tick failed"));
        Assert.Throws<InvalidOperationException>(() => scene.ScreenJobTick());
        Assert.Equal(0, capture.Depth); Assert.Equal("scale:exit", capture.Trace[^1]); Assert.Equal(1, scene.Ticks);
        scene.CurrentRunner.OnTick = null;
        Assert.False(scene.ScreenJobTick()); Assert.Equal(2, scene.Ticks); Assert.Equal(0, capture.Depth);
        scene.CurrentRunner.Validate = null; var resets = capture.Trace.Count(t => t == "resetframe");
        Assert.False(scene.ScreenJobValidate()); Assert.Equal(resets, capture.Trace.Count(t => t == "resetframe"));
        scene.CurrentRunner.OnTick = new(1, 1, [], _ => null);
        Assert.Throws<InvalidOperationException>(() => scene.ScreenJobTick()); Assert.Equal(0, capture.Depth);
    }

    [Fact]
    public void LookupChecksStaticVoidSignatureArgumentCountAndTypeIdentity()
    {
        var capture = new Capture(); var scene = capture.Scene; scene.JobInit(); var runner = scene.CreateRunner();
        capture.Functions["Build.Bad"] = new(1, 1, [capture.Token], _ => null);
        Assert.Same(capture.Functions["Build.Bad"], scene.LookupFunction("Build.Bad", false));
        Assert.Contains("Return value not allowed", Assert.Throws<InvalidOperationException>(() => scene.LookupFunction("Build.Bad")).Message);
        capture.Functions["Build.Bad"] = new(0, 1, [capture.Token], _ => null);
        Assert.Contains("Must be static", Assert.Throws<InvalidOperationException>(() => scene.LookupFunction("Build.Bad")).Message);
        capture.Functions["Build.Bad"] = new(0, 0, [], _ => null);
        Assert.Contains("precisely one argument", Assert.Throws<InvalidOperationException>(() => scene.CallCreateFunction("Build.Bad", runner)).Message);
        capture.Functions["Build.Bad"] = new(0, 0, [new TypeToken(capture.Token.Name)], _ => null);
        Assert.Contains("ScreenJobRunner reference", Assert.Throws<InvalidOperationException>(() => scene.CallCreateFunction("Build.Bad", runner)).Message);
        foreach (var name in new[] { "", ".Method", "MissingDot", "Class.", "Build.Missing" })
            Assert.Throws<InvalidOperationException>(() => scene.LookupFunction(name));
    }

    [Fact]
    public void MarkerRegistersOnceEvenAcrossInitFailureAndReadsCurrentRunner()
    {
        var capture = new Capture { MissingClass = true }; var scene = capture.Scene;
        Assert.Throws<InvalidOperationException>(() => scene.JobInit()); Assert.Single(capture.Markers);
        capture.MissingClass = false; scene.JobInit(); scene.JobInit(); Assert.Single(capture.Markers);
        capture.Markers[0](); Assert.Equal("mark:0", capture.Trace[^1]);
        var runner = scene.CreateRunner(); Assert.Null(scene.CurrentRunner);
        scene.CurrentRunner = runner; capture.Markers[0](); Assert.Equal("mark:1", capture.Trace[^1]);
    }

    [Fact]
    public void SoundZeroIsValidAndFunctionDefinitionsTakePriorityOverVideo()
    {
        var capture = new Capture { NamedResult = 0 }; var scene = capture.Scene; scene.JobInit(); var runner = scene.CreateRunner();
        Assert.Equal(0, scene.GetSound(new(SoundName: "zero", SoundId: 42)));
        Assert.DoesNotContain("sound:res:42", capture.Trace);
        capture.NamedResult = -1;
        Assert.Equal(9, scene.GetSound(new(SoundName: "missing", SoundId: 42)));
        Assert.Equal(-1, scene.GetSound(new()));
        var before = capture.Trace.Count;
        scene.Create(new(Function: "Build.Scene", Video: "ignored", SoundName: "ignored"), runner);
        Assert.DoesNotContain(capture.Trace.Skip(before), row => row.StartsWith("sound:", StringComparison.Ordinal) || row.Contains("AddGenericVideo", StringComparison.Ordinal));
        before = capture.Trace.Count; scene.Create(new(), runner); Assert.Equal(before, capture.Trace.Count);
    }

    [Fact]
    public void FailedStartDestroysRunnerKeepsPendingCompletionAndPropagatesError()
    {
        var capture = new Capture { Failure = "build" }; var scene = capture.Scene; scene.JobInit(); var completed = 0;
        var error = Assert.Throws<InvalidOperationException>(() => scene.StartCutscene("Build.Scene", 3, _ => completed++));
        Assert.Equal("build failed", error.Message); Assert.Null(scene.CurrentRunner); Assert.NotNull(scene.Completion);
        Assert.Equal(0, completed); Assert.Equal(1, capture.Trace.Count(t => t.StartsWith("destroy:", StringComparison.Ordinal)));
        scene.EndScreenJob(); Assert.Equal(1, completed); Assert.Null(scene.Completion);
        capture.Failure = "start";
        Assert.Throws<InvalidOperationException>(() => scene.StartCutscene("Build.Scene", 2, _ => completed++));
        Assert.Null(scene.CurrentRunner); Assert.Equal(0, capture.Depth); Assert.Contains("start:0", capture.Trace);
    }

    [Fact]
    public void CanWipeFastPathsAvoidScaleAndInterpretAnyNonzeroVmResultAsTrue()
    {
        var capture = new Capture(); var scene = capture.Scene; scene.JobInit();
        Assert.True(scene.CanWipe()); Assert.DoesNotContain("wipe:find", capture.Trace);
        scene.CurrentRunner = scene.CreateRunner(); capture.HasWipe = false; Assert.True(scene.CanWipe());
        capture.HasWipe = true; capture.WipeValue = -7; Assert.True(scene.CanWipe());
        capture.WipeValue = 0; Assert.False(scene.CanWipe()); Assert.DoesNotContain("scale:enter", capture.Trace);
    }

    [Fact]
    public void RunnerInitAndVideoCallsPreserveArgumentKindsAndOrder()
    {
        var capture = new Capture(); var scene = capture.Scene; scene.JobInit();
        var runner = scene.CreateRunner(false, 2);
        Assert.Equal("call:ScreenJobRunner.Init|obj:1|bool:0|bool:0|int:2", capture.Trace[^1]);
        scene.AddGenericVideo(runner, "clip", -1, 24);
        Assert.Equal("call:ScreenJobRunner.AddGenericVideo|obj:1|str:clip|int:-1|int:24", capture.Trace[^1]);
    }
}
