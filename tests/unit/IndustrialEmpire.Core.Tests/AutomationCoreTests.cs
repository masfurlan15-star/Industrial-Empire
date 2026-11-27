using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using Xunit;

namespace IndustrialEmpire.Core.Tests;

public sealed class AutomationCoreTests
{
    private static VirtualPlcHardwareSpec DefaultHw() =>
        new("VC-300", 24, 24, 12, 8, 5.0, 20.0, 256, 256, ["CPU-300"]);

    [Fact]
    public void SignalRegistry_EnforcesTypingNonFiniteProtectionAndCommissioningForceCleanup()
    {
        SignalRegistry reg = new();
        reg.RegisterTag(new SignalTagDefinition("ai.lvl", "Level", SignalDataType.Real, SignalCategory.AnalogInput, "%", "tk.1", "fill_pct", SignalValue.FromReal(50.0), SignalValue.FromReal(0.0)));

        Assert.Equal(50.0, reg.Read("ai.lvl").RealValue);
        Assert.Equal(SignalQuality.BadOverflow, SignalValue.FromReal(double.NaN).Quality);
        Assert.Equal(SignalQuality.BadOverflow, SignalValue.FromReal(double.PositiveInfinity).Quality);
        Assert.Equal(SignalQuality.BadDisconnected, reg.Read("missing.tag").Quality);

        Assert.True(reg.SetCommissioningForce("ai.lvl", SignalValue.FromReal(12.5)));
        Assert.Equal(12.5, reg.Read("ai.lvl").RealValue);
        Assert.Equal(SignalQuality.ForcedTest, reg.Read("ai.lvl").Quality);
        Assert.Equal(50.0, reg.ReadPhysical("ai.lvl").RealValue);

        reg.ClearAllCommissioningForces();
        Assert.Equal(50.0, reg.Read("ai.lvl").RealValue);
        Assert.Equal(SignalQuality.Good, reg.Read("ai.lvl").Quality);
    }

    [Fact]
    public void Compiler_RejectsCombinationalCyclesTypeMismatchesConcurrentWritersAndCapacityOverflow()
    {
        SignalRegistry reg = new();
        reg.RegisterTag(new SignalTagDefinition("do.p1", "P1", SignalDataType.Bool, SignalCategory.DigitalOutput, "", "p1", "cmd", SignalValue.FromBool(false), SignalValue.FromBool(false)));
        reg.RegisterTag(new SignalTagDefinition("ai.p1", "AI", SignalDataType.Real, SignalCategory.AnalogInput, "bar", "p1", "p", SignalValue.FromReal(2.0), SignalValue.FromReal(0.0)));

        // 1. Combinational cycle: NOT -> NOT -> back to first NOT
        {
            FbdProgramDefinition p = new("p.cyc", "Cycle");
            TransactionalFbdEditor ed = new(p);
            string n1 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(10, 10))).AffectedId!;
            string n2 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(100, 10))).AffectedId!;
            ed.Execute(new AddFbdWireCommand(n1, "OUT", n2, "IN"));
            ed.Execute(new AddFbdWireCommand(n2, "OUT", n1, "IN"));

            FbdCompileResult res = FbdProgramCompiler.Compile(p, reg, DefaultHw());
            Assert.False(res.Succeeded);
            Assert.Contains(res.Diagnostics, d => d.Code == "COMBINATIONAL_CYCLE");
        }

        // 2. Concurrent output writers on same tag rejected
        {
            FbdProgramDefinition p = new("p.dup", "DupWrite");
            TransactionalFbdEditor ed = new(p);
            string c1 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstBool, new Vec2D(10, 10), parameters: new FbdBlockParameters(BoolConst: true))).AffectedId!;
            string w1 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagWrite, new Vec2D(100, 10), parameters: new FbdBlockParameters(TagId: "do.p1"))).AffectedId!;
            string w2 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagWrite, new Vec2D(100, 80), parameters: new FbdBlockParameters(TagId: "do.p1"))).AffectedId!;
            ed.Execute(new AddFbdWireCommand(c1, "OUT", w1, "IN"));
            ed.Execute(new AddFbdWireCommand(c1, "OUT", w2, "IN"));

            FbdCompileResult res = FbdProgramCompiler.Compile(p, reg, DefaultHw());
            Assert.False(res.Succeeded);
            Assert.Contains(res.Diagnostics, d => d.Code == "CONCURRENT_TAG_WRITE");
        }

        // 3. Type mismatch: Real TagRead -> Bool NOT input
        {
            FbdProgramDefinition p = new("p.type", "TypeMismatch");
            TransactionalFbdEditor ed = new(p);
            string r = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 10), parameters: new FbdBlockParameters(TagId: "ai.p1"))).AffectedId!;
            string n = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(120, 10))).AffectedId!;
            ed.Execute(new AddFbdWireCommand(r, "VAL", n, "IN"));

            FbdCompileResult res = FbdProgramCompiler.Compile(p, reg, DefaultHw());
            Assert.False(res.Succeeded);
            Assert.Contains(res.Diagnostics, d => d.Code == "TYPE_MISMATCH");
        }

        // 4. Legitimate stateful feedback via Z_DELAY compiles cleanly!
        {
            FbdProgramDefinition p = new("p.fb", "ValidFeedback");
            TransactionalFbdEditor ed = new(p);
            string dly = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.DelayMemory, new Vec2D(10, 10), parameters: new FbdBlockParameters(SafeOutputBool: false))).AffectedId!;
            string inv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(120, 10))).AffectedId!;
            ed.Execute(new AddFbdWireCommand(dly, "OUT", inv, "IN"));
            ed.Execute(new AddFbdWireCommand(inv, "OUT", dly, "IN"));

            FbdCompileResult res = FbdProgramCompiler.Compile(p, reg, DefaultHw());
            Assert.True(res.Succeeded);
            Assert.Contains(res.Diagnostics, d => d.Code == "STATEFUL_FEEDBACK_LOOP");
        }
    }

    [Fact]
    public void LogicComparisonMathAndDivByZeroGuard_ExecuteDeterministically()
    {
        AutomationExecutionEngine eng = new();
        eng.Registry.RegisterTag(new SignalTagDefinition("var.a", "A", SignalDataType.Real, SignalCategory.InternalVariable, "", null, null, SignalValue.FromReal(10.0), SignalValue.FromReal(0.0)));
        eng.Registry.RegisterTag(new SignalTagDefinition("var.b", "B", SignalDataType.Real, SignalCategory.InternalVariable, "", null, null, SignalValue.FromReal(0.0), SignalValue.FromReal(0.0)));

        FbdProgramDefinition p = new("p.math", "MathTest");
        TransactionalFbdEditor ed = new(p);
        string ra = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 10), parameters: new FbdBlockParameters(TagId: "var.a"))).AffectedId!;
        string rb = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 80), parameters: new FbdBlockParameters(TagId: "var.b"))).AffectedId!;
        string add = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Add, new Vec2D(120, 10))).AffectedId!;
        string div = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Div, new Vec2D(120, 80), parameters: new FbdBlockParameters(SafeOutputReal: -1.0))).AffectedId!;
        string gt = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Gt, new Vec2D(120, 150))).AffectedId!;
        string cTrue = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstBool, new Vec2D(10, 220), parameters: new FbdBlockParameters(BoolConst: true))).AffectedId!;
        string xor = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Xor, new Vec2D(250, 180))).AffectedId!;

        ed.Execute(new AddFbdWireCommand(ra, "VAL", add, "IN1"));
        ed.Execute(new AddFbdWireCommand(rb, "VAL", add, "IN2"));
        ed.Execute(new AddFbdWireCommand(ra, "VAL", div, "IN1"));
        ed.Execute(new AddFbdWireCommand(rb, "VAL", div, "IN2"));
        ed.Execute(new AddFbdWireCommand(ra, "VAL", gt, "IN1"));
        ed.Execute(new AddFbdWireCommand(rb, "VAL", gt, "IN2"));
        ed.Execute(new AddFbdWireCommand(gt, "OUT", xor, "IN1"));
        ed.Execute(new AddFbdWireCommand(cTrue, "OUT", xor, "IN2"));

        VirtualControllerRuntime ctrl = new("plc.1", "PLC-1", DefaultHw(), p) { ScanHz = 2.0 };
        Assert.True(ctrl.TryCompileAndPromote(p, eng.Registry).Succeeded);
        eng.AddController(ctrl);

        eng.StepLogicalOnly(0.5);
        Assert.True(ctrl.TryGetBlockOutput(add, 0, out SignalValue addOut));
        Assert.Equal(10.0, addOut.RealValue, 6);
        Assert.True(ctrl.TryGetBlockOutput(div, 0, out SignalValue divOut));
        Assert.True(ctrl.TryGetBlockOutput(div, 1, out SignalValue divErr));
        Assert.Equal(-1.0, divOut.RealValue);
        Assert.Equal(SignalQuality.BadOverflow, divOut.Quality);
        Assert.True(divErr.BoolValue);
        Assert.True(ctrl.TryGetBlockOutput(xor, 0, out SignalValue xorOut));
        Assert.False(xorOut.BoolValue); // true XOR true == false
    }

    [Fact]
    public void TimersCountersMemoryAndEdges_WorkIndependentlyOfFps()
    {
        AutomationExecutionEngine eng = new();
        eng.Registry.RegisterTag(new SignalTagDefinition("di.cmd", "Cmd", SignalDataType.Bool, SignalCategory.DigitalInput, "", null, null, SignalValue.FromBool(false), SignalValue.FromBool(false)));
        eng.Registry.RegisterTag(new SignalTagDefinition("di.rst", "Rst", SignalDataType.Bool, SignalCategory.DigitalInput, "", null, null, SignalValue.FromBool(false), SignalValue.FromBool(false)));

        FbdProgramDefinition p = new("p.tmr", "TimersAndCounters");
        TransactionalFbdEditor ed = new(p);
        string rCmd = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 10), parameters: new FbdBlockParameters(TagId: "di.cmd"))).AffectedId!;
        string rRst = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 80), parameters: new FbdBlockParameters(TagId: "di.rst"))).AffectedId!;
        string ton = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ton, new Vec2D(140, 10), parameters: new FbdBlockParameters(PresetTimeSec: 1.5))).AffectedId!;
        string tof = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Tof, new Vec2D(140, 90), parameters: new FbdBlockParameters(PresetTimeSec: 1.0))).AffectedId!;
        string rtrig = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.RTrig, new Vec2D(140, 170))).AffectedId!;
        string ctu = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ctu, new Vec2D(280, 170), parameters: new FbdBlockParameters(PresetCount: 2))).AffectedId!;
        string sr = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Sr, new Vec2D(280, 10))).AffectedId!;

        ed.Execute(new AddFbdWireCommand(rCmd, "VAL", ton, "IN"));
        ed.Execute(new AddFbdWireCommand(rCmd, "VAL", tof, "IN"));
        ed.Execute(new AddFbdWireCommand(rCmd, "VAL", rtrig, "CLK"));
        ed.Execute(new AddFbdWireCommand(rtrig, "Q", ctu, "CU"));
        ed.Execute(new AddFbdWireCommand(rRst, "VAL", ctu, "R"));
        ed.Execute(new AddFbdWireCommand(ton, "Q", sr, "S1"));
        ed.Execute(new AddFbdWireCommand(rRst, "VAL", sr, "R"));

        VirtualControllerRuntime ctrl = new("plc.1", "PLC-1", DefaultHw(), p) { ScanHz = 2.0 };
        Assert.True(ctrl.TryCompileAndPromote(p, eng.Registry).Succeeded);
        eng.AddController(ctrl);

        eng.Registry.WritePhysical("di.cmd", SignalValue.FromBool(true));
        eng.StepLogicalOnly(0.5); // ET=0.5s, R_TRIG pulse -> CTU=1
        Assert.True(ctrl.TryGetBlockOutput(ton, 0, out var tonQ1) && !tonQ1.BoolValue);
        Assert.True(ctrl.TryGetBlockOutput(ctu, 1, out var cv1) && cv1.IntValue == 1);

        eng.StepLogicalOnly(0.5); // ET=1.0s
        eng.StepLogicalOnly(0.5); // ET=1.5s -> TON.Q=true -> SR=true!
        Assert.True(ctrl.TryGetBlockOutput(ton, 0, out var tonQ3) && tonQ3.BoolValue);
        Assert.True(ctrl.TryGetBlockOutput(sr, 0, out var srQ3) && srQ3.BoolValue);

        // Drop input -> TON resets, SR stays latched, TOF stays true for 1.0 s!
        eng.Registry.WritePhysical("di.cmd", SignalValue.FromBool(false));
        eng.StepLogicalOnly(0.5);
        Assert.True(ctrl.TryGetBlockOutput(tof, 0, out var tofHold) && tofHold.BoolValue);
        Assert.True(ctrl.TryGetBlockOutput(sr, 0, out var srHold) && srHold.BoolValue);

        eng.StepLogicalOnly(0.5); // TOF elapsed 1.0 s -> turns OFF!
        Assert.True(ctrl.TryGetBlockOutput(tof, 0, out var tofDone) && !tofDone.BoolValue);

        // Pulse again -> CTU reaches 2 -> CTU.Q = true!
        eng.Registry.WritePhysical("di.cmd", SignalValue.FromBool(true));
        eng.StepLogicalOnly(0.5);
        Assert.True(ctrl.TryGetBlockOutput(ctu, 0, out var ctuQ) && ctuQ.BoolValue);
    }

    [Fact]
    public void DiscretePid_ImplementsClampingAntiWindupDerivativeOnPvAndBumplessTransfer()
    {
        AutomationExecutionEngine eng = new();
        eng.Registry.RegisterTag(new SignalTagDefinition("sp.v", "SP", SignalDataType.Real, SignalCategory.Setpoint, "%", null, null, SignalValue.FromReal(80.0), SignalValue.FromReal(50.0)));
        eng.Registry.RegisterTag(new SignalTagDefinition("ai.pv", "PV", SignalDataType.Real, SignalCategory.AnalogInput, "%", null, null, SignalValue.FromReal(20.0), SignalValue.FromReal(0.0)));
        eng.Registry.RegisterTag(new SignalTagDefinition("di.man", "Man", SignalDataType.Bool, SignalCategory.InternalVariable, "", null, null, SignalValue.FromBool(true), SignalValue.FromBool(false)));
        eng.Registry.RegisterTag(new SignalTagDefinition("ai.mval", "ManVal", SignalDataType.Real, SignalCategory.InternalVariable, "pu", null, null, SignalValue.FromReal(0.42), SignalValue.FromReal(0.0)));

        FbdProgramDefinition p = new("p.pid", "PIDTest");
        TransactionalFbdEditor ed = new(p);
        string rSp = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 10), parameters: new FbdBlockParameters(TagId: "sp.v"))).AffectedId!;
        string rPv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 60), parameters: new FbdBlockParameters(TagId: "ai.pv"))).AffectedId!;
        string rMan = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 110), parameters: new FbdBlockParameters(TagId: "di.man"))).AffectedId!;
        string rMval = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(10, 160), parameters: new FbdBlockParameters(TagId: "ai.mval"))).AffectedId!;
        string pid = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PidDiscrete, new Vec2D(180, 60),
            parameters: new FbdBlockParameters(Kp: 0.05, Ki: 0.04, Kd: 0.01, OutMin: 0.0, OutMax: 1.0))).AffectedId!;

        ed.Execute(new AddFbdWireCommand(rSp, "VAL", pid, "SP"));
        ed.Execute(new AddFbdWireCommand(rPv, "VAL", pid, "PV"));
        ed.Execute(new AddFbdWireCommand(rMan, "VAL", pid, "MAN"));
        ed.Execute(new AddFbdWireCommand(rMval, "VAL", pid, "MAN_VAL"));

        VirtualControllerRuntime ctrl = new("plc.pid", "PLC-PID", DefaultHw(), p) { ScanHz = 2.0 };
        Assert.True(ctrl.TryCompileAndPromote(p, eng.Registry).Succeeded);
        eng.AddController(ctrl);

        // 1. In Manual mode, MV tracks 0.42 exactly
        eng.StepLogicalOnly(0.5);
        Assert.True(ctrl.TryGetBlockOutput(pid, 0, out var mvMan));
        Assert.Equal(0.42, mvMan.RealValue, 6);

        // 2. Bumpless switch Manual -> Auto (with zero error SP==PV -> MV stays 0.42 with zero jump!)
        eng.Registry.WritePhysical("sp.v", SignalValue.FromReal(20.0));
        eng.StepLogicalOnly(0.5);
        eng.Registry.WriteLogical("di.man", SignalValue.FromBool(false));
        eng.StepLogicalOnly(0.5);
        Assert.True(ctrl.TryGetBlockOutput(pid, 0, out var mvAutoFirst));
        Assert.Equal(0.42, mvAutoFirst.RealValue, 6);

        // 3. Large error saturates MV at 1.0 and anti-windup clamps IntegralTerm (does NOT run away!)
        eng.Registry.WritePhysical("sp.v", SignalValue.FromReal(95.0));
        for (int i = 0; i < 40; i++) eng.StepLogicalOnly(0.5);
        Assert.True(ctrl.TryGetBlockOutput(pid, 0, out var mvSat));
        Assert.True(ctrl.TryGetBlockOutput(pid, 2, out var satFlag));
        Assert.True(ctrl.TryGetBlockState(pid, out var stSat));
        Assert.Equal(1.0, mvSat.RealValue, 6);
        Assert.True(satFlag.BoolValue);
        Assert.True(stSat.IntegralTerm < 2.0, $"Anti-windup failed: integral ran away to {stSat.IntegralTerm}");
    }

    [Fact]
    public void OnlineEditPromotion_PreservesPreviousWorkingProgramWhenDraftCompilationFails()
    {
        SignalRegistry reg = new();
        reg.RegisterTag(new SignalTagDefinition("do.x", "X", SignalDataType.Bool, SignalCategory.DigitalOutput, "", "e", "x", SignalValue.FromBool(false), SignalValue.FromBool(false)));

        FbdProgramDefinition good = new("p.good", "Good");
        TransactionalFbdEditor ed = new(good);
        string c = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstBool, new Vec2D(10, 10), parameters: new FbdBlockParameters(BoolConst: true))).AffectedId!;
        string w = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagWrite, new Vec2D(120, 10), parameters: new FbdBlockParameters(TagId: "do.x"))).AffectedId!;
        ed.Execute(new AddFbdWireCommand(c, "OUT", w, "IN"));

        VirtualControllerRuntime ctrl = new("plc.1", "PLC", DefaultHw(), good);
        Assert.True(ctrl.TryCompileAndPromote(good, reg).Succeeded);
        int goodVersion = ctrl.CompiledPlan!.ProgramVersion;

        // Corrupt draft by deleting ConstBool -> missing required input -> compilation fails, old plan preserved!
        FbdProgramDefinition badDraft = good.DeepClone();
        TransactionalFbdEditor edBad = new(badDraft);
        Assert.True(edBad.Execute(new RemoveFbdBlockCommand(c)).Succeeded);
        Assert.False(ctrl.TryCompileAndPromote(badDraft, reg).Succeeded);
        Assert.NotNull(ctrl.CompiledPlan);
        Assert.Equal(goodVersion, ctrl.CompiledPlan!.ProgramVersion);

        // Undo in draft restores wire & block cleanly -> compiles again!
        Assert.True(edBad.Undo().Succeeded);
        Assert.True(ctrl.TryCompileAndPromote(badDraft, reg).Succeeded);
    }
}
