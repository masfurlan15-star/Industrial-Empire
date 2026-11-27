using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Hydraulics;
using Xunit;

namespace IndustrialEmpire.Core.Tests;

public sealed class HydraulicCoreTests
{
    [Fact]
    public void UnitConversions_PreservesExactSiAndDifferentiatesHeadGaugeAndAbsolutePressure()
    {
        double qM3s = 0.025;
        Assert.Equal(90.0, UnitConversions.FlowM3sToM3h(qM3s), 10);
        Assert.Equal(qM3s, UnitConversions.FlowM3hToM3s(90.0), 12);
        Assert.Equal(25.0, UnitConversions.FlowM3sToLitersPerSec(qM3s), 10);

        double headM = 22.0;
        double elevM = 5.0;
        double pGauge = UnitConversions.HydraulicHeadToGaugePressurePa(headM, elevM);
        double expectedGauge = PhysicalConstants.WaterDensity20C * PhysicalConstants.StandardGravity * 17.0;
        Assert.Equal(expectedGauge, pGauge, 6);

        double pAbs = UnitConversions.GaugeToAbsolutePressurePa(pGauge);
        Assert.Equal(PhysicalConstants.AtmosphericPressurePa + pGauge, pAbs, 6);
        Assert.Equal(headM, UnitConversions.GaugePressurePaToHydraulicHead(pGauge, elevM), 10);
        Assert.Equal(1.0, UnitConversions.JoulesToKilowattHours(3_600_000.0), 12);
    }

    [Fact]
    public void PhysicalValidation_RejectsNonFiniteAndInvalidSpecs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PhysicalValidation.RequireFinite(double.NaN, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PhysicalValidation.RequireFinite(double.PositiveInfinity, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PipeSpec(10.0, -0.1, 4.5e-5).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new TankSpec(2.0, 3.0, 7.0).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new PumpCurveSpec(20.0, 0.02, 25.0, 1780, 0.75, 10000).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConsumerSpec(0.01, 100_000.0, 50_000.0).Validate());
    }

    [Fact]
    public void SparseLdltSolver_SolvesSpdSystemToMachinePrecisionAndDetectsSingularMatrix()
    {
        // 4x4 SPD tridiagonal Laplacian + Dirichlet pin:
        // [ 2 -1  0  0 ] [x0]   [1]
        // [-1  2 -1  0 ] [x1] = [0]
        // [ 0 -1  2 -1 ] [x2]   [0]
        // [ 0  0 -1  2 ] [x3]   [1]
        // Exact solution: x = [1, 1, 1, 1]
        SparseLdltSolver solver = new();
        solver.AnalyzeStructure(4, [(0, 1), (1, 2), (2, 3)]);
        solver.ClearValues();
        for (int i = 0; i < 4; i++) solver.AddSymmetricEntry(i, i, 2.0);
        solver.AddSymmetricEntry(0, 1, -1.0);
        solver.AddSymmetricEntry(1, 2, -1.0);
        solver.AddSymmetricEntry(2, 3, -1.0);

        double[] rhs = [1.0, 0.0, 0.0, 1.0];
        double[] sol = new double[4];
        bool ok = solver.FactorizeAndSolve(rhs, sol);
        Assert.True(ok);
        for (int i = 0; i < 4; i++) Assert.InRange(Math.Abs(sol[i] - 1.0), 0.0, 1.0e-12);

        // Pure singular unpinned Laplacian (row sum = 0) must return false cleanly without NaN
        solver.ClearValues();
        solver.AddSymmetricEntry(0, 0, 1.0);
        solver.AddSymmetricEntry(1, 1, 2.0);
        solver.AddSymmetricEntry(2, 2, 2.0);
        solver.AddSymmetricEntry(3, 3, 1.0);
        solver.AddSymmetricEntry(0, 1, -1.0);
        solver.AddSymmetricEntry(1, 2, -1.0);
        solver.AddSymmetricEntry(2, 3, -1.0);

        bool singularOk = solver.FactorizeAndSolve(rhs, sol);
        Assert.False(singularOk);
    }

    [Fact]
    public void DarcyWeisbachFriction_MatchesHagenPoiseuilleInLaminarAndIsMonotoneAcrossAllRegimes()
    {
        PipeSpec pipe = new(LengthM: 100.0, InnerDiameterM: 0.15, RoughnessM: 4.5e-5, MinorLossK: 0.0);
        FluidProperties water = FluidProperties.IndustrialWater20C;

        // Deep laminar flow (Re ~ 50)
        double qLam = 50.0 * Math.PI * pipe.InnerDiameterM * water.KinematicViscosityM2PerS / 4.0;
        (double hlLam, double dLam) = DarcyWeisbachFriction.EvaluatePipeHeadLoss(pipe, water, qLam);
        double expectedHp = (128.0 * water.KinematicViscosityM2PerS * pipe.LengthM * qLam)
            / (Math.PI * PhysicalConstants.StandardGravity * Math.Pow(pipe.InnerDiameterM, 4));
        Assert.InRange(Math.Abs(hlLam - expectedHp) / expectedHp, 0.0, 1.0e-10);
        Assert.True(dLam > 0.0);

        // Strictly monotone increasing across laminar -> transition -> turbulent
        double[] flows = [0.0, 1e-5, 1e-4, 3e-4, 6e-4, 1e-3, 5e-3, 0.02, 0.08];
        double prevHl = -1.0;
        foreach (double q in flows)
        {
            (double hl, double deriv) = DarcyWeisbachFriction.EvaluatePipeHeadLoss(pipe, water, q);
            Assert.True(hl >= prevHl, $"Headloss must be monotone increasing at Q={q}: {hl} < {prevHl}");
            Assert.True(deriv > 0.0, $"Derivative must be strictly positive at Q={q}");
            prevHl = hl;
        }

        // Antisymmetry under reverse flow
        (double hlPos, _) = DarcyWeisbachFriction.EvaluatePipeHeadLoss(pipe, water, 0.025);
        (double hlNeg, _) = DarcyWeisbachFriction.EvaluatePipeHeadLoss(pipe, water, -0.025);
        Assert.Equal(-hlPos, hlNeg, 12);
    }

    [Fact]
    public void PumpCurveAndAffinityLaws_SatisfyQuadraticHeadScalingAndNonZeroShutoffElectricalPower()
    {
        PumpCurveSpec pump = new(42.0, 0.025, 30.0, 1780.0, 0.78, 12_500.0, 0.35, 2.0);
        FluidProperties water = FluidProperties.IndustrialWater20C;

        // Nominal rated point
        Assert.Equal(42.0, pump.EvaluateHeadGainM(0.0, 1.0), 10);
        Assert.Equal(30.0, pump.EvaluateHeadGainM(0.025, 1.0), 10);

        // Affinity laws at 80% speed: Q2 = 0.8*Q1 => H2 = 0.64*H1
        double alpha = 0.8;
        Assert.Equal(42.0 * alpha * alpha, pump.EvaluateHeadGainM(0.0, alpha), 10);
        Assert.Equal(30.0 * alpha * alpha, pump.EvaluateHeadGainM(0.025 * alpha, alpha), 10);

        // Shutoff (dead-head): Q=0 => HydraulicPower == 0, ElectricalPower > 0!
        (double pHyd0, double pElec0, double eta0) = pump.EvaluatePowers(0.0, 42.0, 1.0, true, water);
        Assert.Equal(0.0, pHyd0, 12);
        Assert.True(pElec0 > 3000.0, "Running pump at shutoff must still draw non-zero electrical power.");
        Assert.Equal(0.0, eta0, 12);

        // Offline pump draws zero electrical power
        (double pHydOff, double pElecOff, _) = pump.EvaluatePowers(0.0, 0.0, 1.0, false, water);
        Assert.Equal(0.0, pHydOff, 12);
        Assert.Equal(0.0, pElecOff, 12);
    }

    [Fact]
    public void Solver_HandlesBidirectionalReverseFlowWhenAllowedAndNonOverflowTankBoundary()
    {
        // Two tanks where TK-02 is HIGHER than TK-01 -> flow must run in reverse (negative Q on TK-01 -> TK-02 pipe)
        // AND when TK-01 has AllowOverflow = false and reaches full capacity, inlet stops cleanly with zero mass loss!
        HydraulicNetworkDefinition net = new(
            "NET-REV", "Reverse Flow & Non-Overflow Test", "FAC-TEST", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Low Tank", HydraulicNodeKind.Tank, 0.0,
                    Tank: new TankSpec(CrossSectionAreaM2: 1.0, MaxHeightM: 2.0, InitialVolumeM3: 1.85, AllowOverflow: false)),
                new HydraulicNodeDefinition("TK-02", "High Tank", HydraulicNodeKind.Tank, 5.0,
                    Tank: new TankSpec(CrossSectionAreaM2: 1.0, MaxHeightM: 2.0, InitialVolumeM3: 1.50, AllowOverflow: false))
            ],
            [
                new HydraulicLinkDefinition("PIPE-REV", "Bidirectional Pipe", HydraulicLinkKind.Pipe, "TK-01", "TK-02",
                    Pipe: new PipeSpec(15.0, 0.15, 4.5e-5, 1.5))
            ]);

        HydraulicSimulationEngine engine = new("TEST-REV", 42UL, 0.5);
        engine.RegisterNetwork(net);

        HydraulicStepResult step1 = engine.StepOneTick()["NET-REV"];
        Assert.True(step1.Converged);
        Assert.True(step1.Links[0].FlowRateM3s < -0.01, "Expected reverse flow from higher TK-02 to lower TK-01.");
        Assert.True(step1.Links[0].IsReverseFlow);

        // Advance until TK-01 fills to 2.0 m³ without overflow allowed -> inflow must halt, total volume conserved!
        HydraulicStepResult last = step1;
        for (int i = 0; i < 30; i++)
        {
            last = engine.StepOneTick()["NET-REV"];
            Assert.True(last.Converged);
            Assert.True(last.Audit.MassConservedWithinTolerance, $"Mass error={last.Audit.CumulativeMassBalanceErrorM3}");
        }

        double totalVol = last.Tanks.Sum(t => t.VolumeM3) + last.Audit.CumulativeOverflowM3;
        Assert.InRange(Math.Abs(totalVol - 3.35), 0.0, 1.0e-9);
        Assert.True(last.Tanks.First(t => t.NodeId == "TK-01").IsFull);
        Assert.InRange(Math.Abs(last.Links[0].FlowRateM3s), 0.0, 1.0e-9);
    }

    [Fact]
    public void Solver_ConvergenceFailurePolicy_RollsBackStateAndHaltsNetworkSafely()
    {
        // Force convergence failure via MaxGgaIterations = 1 on a strongly nonlinear pump+consumer PDA network
        HydraulicNetworkDefinition net = new(
            "NET-FAIL", "Forced Non-Convergence Test", "FAC-FAIL", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Tank", HydraulicNodeKind.Tank, 0.0, Tank: new TankSpec(5.0, 3.0, 10.0)),
                new HydraulicNodeDefinition("J1", "J1", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J2", "J2", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("DEM", "Demand", HydraulicNodeKind.Consumer, 5.0, Consumer: new ConsumerSpec(0.025, 0.0, 120_000.0))
            ],
            [
                new HydraulicLinkDefinition("L1", "P1", HydraulicLinkKind.Pipe, "TK-01", "J1", Pipe: new PipeSpec(10.0, 0.15, 4.5e-5)),
                new HydraulicLinkDefinition("PUMP", "Pump", HydraulicLinkKind.Pump, "J1", "J2", Pump: new PumpCurveSpec(42, 0.025, 30, 1780, 0.78, 12500)),
                new HydraulicLinkDefinition("L2", "P2", HydraulicLinkKind.Pipe, "J2", "DEM", Pipe: new PipeSpec(45.0, 0.15, 4.5e-5, 2.0))
            ]);

        HydraulicSolverOptions impossibleOpts = new(MaxGgaIterations: 1, RelativeFlowTolerance: 1.0e-15, NodalContinuityToleranceM3s: 1.0e-15);
        HydraulicSimulationEngine engine = new("TEST-FAIL", 1UL, 0.5, impossibleOpts);
        HydraulicNetworkRuntime rt = engine.RegisterNetwork(net);

        HydraulicStepResult res = engine.StepOneTick()["NET-FAIL"];
        Assert.False(res.Converged);
        Assert.Equal(NetworkOperationalStatus.HaltedConvergenceFailure, res.Status);
        Assert.Equal(NetworkOperationalStatus.HaltedConvergenceFailure, rt.Status);
        Assert.Contains(res.Alarms, a => a.Code == HydraulicAlarmCode.SolverConvergenceFailure);
        // Critical: tank volume MUST be rolled back to exact initial 10.0 m³ (zero corrupted commit!)
        Assert.Equal(10.0, rt.TankVolumesM3[0], 12);
    }

    [Fact]
    public void TimeEngine_IsCompletelyIndependentOfRenderingFpsAndCameraLod()
    {
        HydraulicNetworkDefinition BuildNet() => new(
            "NET-FPS", "FPS Independence Net", "FAC-1", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-1", "TK-1", HydraulicNodeKind.Tank, 2.0, Tank: new TankSpec(5.0, 4.0, 14.0)),
                new HydraulicNodeDefinition("TK-2", "TK-2", HydraulicNodeKind.Tank, 0.0, Tank: new TankSpec(5.0, 4.0, 4.0))
            ],
            [
                new HydraulicLinkDefinition("L1", "Pipe", HydraulicLinkKind.Pipe, "TK-1", "TK-2", Pipe: new PipeSpec(25.0, 0.15, 4.5e-5, 1.5))
            ]);

        // Engine A: simulated at smooth 60 FPS (600 frames of 1/60s = 10.0s)
        HydraulicSimulationEngine eng60 = new("FPS-TEST", 99UL, tickDurationSeconds: 0.5);
        eng60.RegisterNetwork(BuildNet());
        for (int f = 0; f < 600; f++) eng60.AdvanceFrame(1.0 / 60.0);

        // Engine B: simulated at choppy variable FPS (mix of 15 FPS, 30 FPS, 120 FPS summing to exact 10.0s)
        HydraulicSimulationEngine engVar = new("FPS-TEST", 99UL, tickDurationSeconds: 0.5);
        engVar.RegisterNetwork(BuildNet());
        double[] frameDts = [1.0 / 15.0, 1.0 / 30.0, 1.0 / 20.0, 1.0 / 25.0, 0.10, 0.05];
        double elapsed = 0.0;
        int idx = 0;
        while (elapsed < 10.0 - 1e-9)
        {
            double dt = Math.Min(frameDts[idx++ % frameDts.Length], 10.0 - elapsed);
            engVar.AdvanceFrame(dt);
            elapsed += dt;
        }

        // Also evaluate visual LOD changes across all 4 tiers — must NEVER affect hydraulic engine!
        EquipmentVisualLod lod = AdaptiveLodEvaluator.Evaluate(120.0, 2.0, 45.0, 900.0, EquipmentVisualLod.Lod0Technical, false, 1.0);
        Assert.Equal(EquipmentVisualLod.Lod3Aggregate, lod);

        Assert.Equal(20, eng60.Clock.Tick);
        Assert.Equal(20, engVar.Clock.Tick);
        Assert.Equal(eng60.ComputeCanonicalDigest(), engVar.ComputeCanonicalDigest());
    }
}
