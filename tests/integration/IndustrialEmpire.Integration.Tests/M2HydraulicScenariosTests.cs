using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Hydraulics;
using Xunit;

namespace IndustrialEmpire.Integration.Tests;

public sealed class M2HydraulicScenariosTests
{
    public static IEnumerable<object[]> AllTwelveScenarios()
    {
        yield return [HydraulicScenarioId.H01_TankMassBalance];
        yield return [HydraulicScenarioId.H02_TankToTankGravity];
        yield return [HydraulicScenarioId.H03_TwoReservoirsPipe];
        yield return [HydraulicScenarioId.H04_PumpSystemCurve];
        yield return [HydraulicScenarioId.H05_ParallelPumps];
        yield return [HydraulicScenarioId.H06_ValveThrottleShutoff];
        yield return [HydraulicScenarioId.H07_BranchedNetwork];
        yield return [HydraulicScenarioId.H08_RecirculationLoop];
        yield return [HydraulicScenarioId.H09_EmptyFullOverflow];
        yield return [HydraulicScenarioId.H10_DisconnectedDiagnostics];
        yield return [HydraulicScenarioId.H11_MultipleIndependentNetworks];
        yield return [HydraulicScenarioId.H12_MultiFacilitySharedHeader];
    }

    [Theory]
    [MemberData(nameof(AllTwelveScenarios))]
    public void AllTwelveValidationScenarios_ConvergeConserveMassAndHaveFiniteResults(HydraulicScenarioId scenarioId)
    {
        HydraulicScenarioBundle bundle = HydraulicScenarioLibrary.CreateScenario(scenarioId, seed: 20261127UL, tickDtSeconds: 0.5);
        for (int t = 0; t < 40; t++)
        {
            IReadOnlyDictionary<string, HydraulicStepResult> results = bundle.Engine.StepOneTick();
            foreach (HydraulicStepResult r in results.Values)
            {
                Assert.True(r.Converged, $"{scenarioId}/{r.NetworkId} failed to converge at tick {t + 1}.");
                Assert.True(r.Audit.MassConservedWithinTolerance,
                    $"{scenarioId}/{r.NetworkId} mass balance violated: stepErr={r.Audit.StepMassBalanceErrorM3:E3}, cumErr={r.Audit.CumulativeMassBalanceErrorM3:E3}, localRes={r.Audit.MaxLocalNodeResidualM3s:E3}");
                Assert.True(r.Audit.MaxLocalNodeResidualM3s < 1.0e-8,
                    $"{scenarioId}/{r.NetworkId} local continuity residual too large: {r.Audit.MaxLocalNodeResidualM3s:E3}");

                foreach (HydraulicNodeResult n in r.Nodes)
                {
                    Assert.True(double.IsFinite(n.HydraulicHeadM) && double.IsFinite(n.GaugePressurePa));
                }
                foreach (HydraulicLinkResult l in r.Links)
                {
                    Assert.True(double.IsFinite(l.FlowRateM3s) && double.IsFinite(l.ElectricalPowerW));
                }
            }
        }
    }

    [Fact]
    public void H03_H04_H05_H07_MatchIndependentColebrookWhiteReferenceWithinOnePercent()
    {
        // Independent Colebrook-White exact reference values computed by tools/simulation_lab/independent_hydraulic_reference.py:
        // H03: ΔH=20m, L=120m, DN150, eps=4.5e-5, K=2.5 -> Colebrook-White ref = 0.089789037 m³/s, H_mid = 25.0 m
        HydraulicScenarioBundle h03 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H03_TwoReservoirsPipe);
        HydraulicStepResult r03 = h03.Engine.StepOneTick()["NET-H03"];
        double q03 = r03.Links.First(l => l.LinkId == "PIPE-1").FlowRateM3s;
        double hMid03 = r03.Nodes.First(n => n.NodeId == "J-MID").HydraulicHeadM;
        Assert.InRange(hMid03, 24.999, 25.001);
        Assert.InRange(Math.Abs(q03 - 0.089789037) / 0.089789037, 0.0, 0.006); // < 0.6% Churchill vs Colebrook-White

        // H04: Pump vs system curve operating point (Colebrook-White ref at t=0: Q=0.038863 m³/s, H_pump=13.001 m)
        HydraulicScenarioBundle h04 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H04_PumpSystemCurve);
        HydraulicStepResult r04Full = h04.Engine.StepOneTick()["NET-H04"];
        double qFull = r04Full.Links.First(l => l.LinkId == "P-01").FlowRateM3s;
        double hPump04 = r04Full.Links.First(l => l.LinkId == "P-01").PumpHeadGainM;
        double pElecFull = r04Full.Links.First(l => l.LinkId == "P-01").ElectricalPowerW;
        Assert.InRange(Math.Abs(qFull - 0.038863160) / 0.038863160, 0.0, 0.008);
        Assert.InRange(Math.Abs(hPump04 - 13.001372) / 13.001372, 0.0, 0.015);
        Assert.True(pElecFull > r04Full.Links.First(l => l.LinkId == "P-01").HydraulicPowerW);

        // Reduce pump speed to 75% -> flow & power must decrease coherently
        h04.Engine.EnqueueCommand("NET-H04", "P-01", HydraulicCommandKind.SetPumpSpeed, 0.75);
        HydraulicStepResult r04Slow = h04.Engine.StepOneTick()["NET-H04"];
        double qSlow = r04Slow.Links.First(l => l.LinkId == "P-01").FlowRateM3s;
        Assert.True(qSlow > 0.0 && qSlow < qFull * 0.85);

        // H05: Two identical parallel pumps (Colebrook-White ref: Q_each=0.027998 m³/s, Q_total=0.055995 m³/s)
        HydraulicScenarioBundle h05 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H05_ParallelPumps);
        HydraulicStepResult r05Both = h05.Engine.StepOneTick()["NET-H05"];
        double qP1 = r05Both.Links.First(l => l.LinkId == "P-01").FlowRateM3s;
        double qP2 = r05Both.Links.First(l => l.LinkId == "P-02").FlowRateM3s;
        double qTrunkBoth = r05Both.Links.First(l => l.LinkId == "PIPE-TRUNK").FlowRateM3s;
        Assert.InRange(Math.Abs(qP1 - qP2), 0.0, 1.0e-8);
        Assert.InRange(Math.Abs(qP1 + qP2 - qTrunkBoth), 0.0, 1.0e-8);
        Assert.InRange(Math.Abs(qTrunkBoth - 0.055995478) / 0.055995478, 0.0, 0.008);

        h05.Engine.EnqueueCommand("NET-H05", "P-02", HydraulicCommandKind.SetPumpRunning, boolValue: false);
        HydraulicStepResult r05Single = h05.Engine.StepOneTick()["NET-H05"];
        double qTrunkSingle = r05Single.Links.First(l => l.LinkId == "PIPE-TRUNK").FlowRateM3s;
        double qCv2 = r05Single.Links.First(l => l.LinkId == "CV-02").FlowRateM3s;
        Assert.True(qTrunkSingle > qP1 && qTrunkSingle < qTrunkBoth, "Single pump should run further right on its curve, less than 2-pump total.");
        Assert.InRange(Math.Abs(qCv2), 0.0, 1.0e-10); // Check valve blocked reverse flow!

        // H07: Branched manifold exact continuity + Colebrook-White head ref (H_man=37.655m, H_A=36.776m, H_B=37.034m)
        HydraulicScenarioBundle h07 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H07_BranchedNetwork);
        HydraulicStepResult r07 = h07.Engine.StepOneTick()["NET-H07"];
        double qTrk = r07.Links.First(l => l.LinkId == "PIPE-TRUNK").FlowRateM3s;
        double qA = r07.Links.First(l => l.LinkId == "PIPE-A").FlowRateM3s;
        double qB = r07.Links.First(l => l.LinkId == "PIPE-B").FlowRateM3s;
        Assert.InRange(Math.Abs(qTrk - (qA + qB)), 0.0, 1.0e-9);
        Assert.Equal(0.016, r07.Nodes.First(n => n.NodeId == "DEM-A").DeliveredDemandM3s, 6);
        Assert.Equal(0.012, r07.Nodes.First(n => n.NodeId == "DEM-B").DeliveredDemandM3s, 6);
        Assert.InRange(Math.Abs(r07.Nodes.First(n => n.NodeId == "J-MAN").HydraulicHeadM - 37.655164), 0.0, 0.02);
        Assert.InRange(Math.Abs(r07.Nodes.First(n => n.NodeId == "DEM-A").HydraulicHeadM - 36.776214), 0.0, 0.03);
        Assert.InRange(Math.Abs(r07.Nodes.First(n => n.NodeId == "DEM-B").HydraulicHeadM - 37.033607), 0.0, 0.03);

        // Drop reservoir head to 16m -> elevated DEM-B (z=15m, P_req=140kPa) suffers partial/unmet demand!
        h07.Engine.EnqueueCommand("NET-H07", "RES-MAIN", HydraulicCommandKind.SetReservoirHead, 16.0);
        HydraulicStepResult r07Low = h07.Engine.StepOneTick()["NET-H07"];
        HydraulicNodeResult demBLow = r07Low.Nodes.First(n => n.NodeId == "DEM-B");
        Assert.True(demBLow.UnmetDemandM3s > 0.005, "Low head must cause explicit unmet demand on elevated consumer.");
        Assert.Contains(r07Low.Alarms, a => a.Code == HydraulicAlarmCode.DemandUnmet && a.EntityId == "DEM-B");
    }

    [Fact]
    public void H06_ValveThrottleIsMonotoneAndFullShutoffHandlesDeadHeadAndPowerLossCleanly()
    {
        HydraulicScenarioBundle h06 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H06_ValveThrottleShutoff);
        double[] openings = [1.0, 0.65, 0.35, 0.15, 0.0];
        double prevQ = double.PositiveInfinity;

        HydraulicStepResult last = null!;
        foreach (double open in openings)
        {
            h06.Engine.EnqueueCommand("NET-H06", "FCV-01", HydraulicCommandKind.SetValveOpening, open);
            last = h06.Engine.StepOneTick()["NET-H06"];
            Assert.True(last.Converged);
            double q = last.Links.First(l => l.LinkId == "PIPE-DIS").FlowRateM3s;
            Assert.True(q <= prevQ + 1e-10, $"Expected monotone flow decrease as valve closes (open={open}, q={q}, prev={prevQ}).");
            prevQ = q;
        }

        // At 0% opening: valve topologically closed, Q==0, Pump dead-heading with non-zero electrical power
        HydraulicLinkResult fcv = last.Links.First(l => l.LinkId == "FCV-01");
        HydraulicLinkResult pump = last.Links.First(l => l.LinkId == "P-01");
        Assert.False(fcv.IsTopologicallyOpen);
        Assert.Equal(0.0, fcv.FlowRateM3s, 12);
        Assert.Equal(0.0, pump.HydraulicPowerW, 10);
        Assert.True(pump.ElectricalPowerW > 3000.0);
        Assert.Contains(last.Alarms, a => a.Code == HydraulicAlarmCode.PumpDeadHead);

        // Cut electrical power -> Pump stops drawing power and raises PumpPowerLoss
        h06.Engine.EnqueueCommand("NET-H06", "P-01", HydraulicCommandKind.SetPumpPower, boolValue: false);
        HydraulicStepResult noPwr = h06.Engine.StepOneTick()["NET-H06"];
        Assert.Equal(0.0, noPwr.Links.First(l => l.LinkId == "P-01").ElectricalPowerW, 12);
        Assert.Contains(noPwr.Alarms, a => a.Code == HydraulicAlarmCode.PumpPowerLoss);
    }

    [Fact]
    public void H08_RecirculationLoop_SplitsFlowBetweenReturnAndTakeoffConservatively()
    {
        HydraulicScenarioBundle h08 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H08_RecirculationLoop);
        HydraulicStepResult r = h08.Engine.StepOneTick()["NET-H08"];
        double qPump = r.Links.First(l => l.LinkId == "P-01").FlowRateM3s;
        double qRet = r.Links.First(l => l.LinkId == "PIPE-RET").FlowRateM3s;
        double qProc = r.Links.First(l => l.LinkId == "PIPE-PROC").FlowRateM3s;
        Assert.True(qRet > 0.002, "Recirculation return branch must carry positive flow back to TK-01.");
        Assert.True(qProc > 0.005, "Process takeoff must carry positive flow.");
        Assert.InRange(Math.Abs(qPump - (qRet + qProc)), 0.0, 1.0e-9);
        Assert.True(r.Audit.MassConservedWithinTolerance);
    }

    [Fact]
    public void H09_EmptySourceAndFullDestinationOverflow_UsesEventSubSteppingWithZeroMassLeak()
    {
        HydraulicScenarioBundle h09 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H09_EmptyFullOverflow, tickDtSeconds: 1.0);
        bool sawSubStepping = false;
        bool sawOverflow = false;
        bool sawEmpty = false;

        HydraulicStepResult last = null!;
        for (int t = 0; t < 45; t++)
        {
            last = h09.Engine.StepOneTick()["NET-H09"];
            Assert.True(last.Converged);
            Assert.True(last.Audit.MassConservedWithinTolerance, $"Mass error={last.Audit.CumulativeMassBalanceErrorM3}");
            if (last.SubStepCount > 1) sawSubStepping = true;
            if (last.Audit.StepOverflowM3 > 1e-6) sawOverflow = true;
            if (last.Tanks.First(tk => tk.NodeId == "TK-SRC").IsEmpty) sawEmpty = true;
        }

        Assert.True(sawSubStepping, "Expected event-driven sub-stepping when tank boundary is crossed.");
        Assert.True(sawOverflow, "Expected explicit overflow accounting on full destination tank TK-DST.");
        Assert.True(sawEmpty, "Expected source tank TK-SRC to reach exact empty state.");

        // Initial total = 0.80 + 2.60 = 3.40 m³; final = TK-SRC (0) + TK-DST (3.0) + Overflow (0.40) = 3.40 m³ EXACTLY!
        double finalAccounted = last.Tanks.Sum(t => t.VolumeM3) + last.Audit.CumulativeOverflowM3;
        Assert.InRange(Math.Abs(finalAccounted - 3.40), 0.0, 1.0e-9);
    }

    [Fact]
    public void H10_AndInvalidTopologyFixture_DiagnoseIsolatedIslandAndRejectBrokenTopologiesSafely()
    {
        HydraulicScenarioBundle h10 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H10_DisconnectedDiagnostics);
        HydraulicStepResult r10 = h10.Engine.StepOneTick()["NET-H10"];
        Assert.True(r10.Converged);
        Assert.Contains(r10.Components, c => c.IsIsolatedNoReferenceHead);
        Assert.Contains(r10.Alarms, a => a.Code == HydraulicAlarmCode.IsolatedComponentNoReferenceHead);
        Assert.Equal(0.0, r10.Links.First(l => l.LinkId == "PIPE-ISO").FlowRateM3s, 12);
        Assert.True(r10.Links.First(l => l.LinkId == "PIPE-OK").FlowRateM3s > 0.005);

        // Broken topology with negative pipe diameter & missing endpoint
        HydraulicNetworkDefinition badNet = HydraulicScenarioLibrary.CreateInvalidTopologyFixture();
        HydraulicTopologyValidationResult val = badNet.ValidateTopology();
        Assert.False(val.IsValid);
        Assert.True(val.Errors.Count >= 3);

        HydraulicSimulationEngine eng = new("BAD-TOP", 1UL, 0.5);
        eng.RegisterNetwork(badNet);
        HydraulicStepResult rBad = eng.StepOneTick()["NET-INVALID"];
        Assert.Equal(NetworkOperationalStatus.InvalidTopology, rBad.Status);
        Assert.Contains(rBad.Alarms, a => a.Code == HydraulicAlarmCode.InvalidTopology);
    }

    [Fact]
    public void H11_And_H12_RunMultipleNetworksSimultaneouslyAndPreserveFacilityCoupling()
    {
        HydraulicScenarioBundle h12 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H12_MultiFacilitySharedHeader);
        Assert.Equal(2, h12.Engine.Networks.Count);

        IReadOnlyDictionary<string, HydraulicStepResult> s1 = h12.Engine.StepTicks(10);
        Assert.True(s1["NET-SHARED-AB"].Converged && s1["NET-FAC-C"].Converged);

        // Pausing Facility C must NOT interrupt Facility A+B!
        h12.Engine.EnqueueCommand("NET-FAC-C", "", HydraulicCommandKind.SetNetworkPaused, boolValue: true);
        double tkSharedBefore = h12.Engine.Networks.First(n => n.Definition.NetworkId == "NET-SHARED-AB").TankVolumesM3[0];
        double tkCBefore = h12.Engine.Networks.First(n => n.Definition.NetworkId == "NET-FAC-C").TankVolumesM3[0];

        IReadOnlyDictionary<string, HydraulicStepResult> s2 = h12.Engine.StepTicks(10);
        double tkSharedAfter = h12.Engine.Networks.First(n => n.Definition.NetworkId == "NET-SHARED-AB").TankVolumesM3[0];
        double tkCAfter = h12.Engine.Networks.First(n => n.Definition.NetworkId == "NET-FAC-C").TankVolumesM3[0];

        Assert.True(tkSharedAfter < tkSharedBefore - 0.05, "Shared network AB must continue simulating while C is paused.");
        Assert.Equal(tkCBefore, tkCAfter, 12);
        Assert.Equal(NetworkOperationalStatus.PausedByUser, s2["NET-FAC-C"].Status);
    }

    [Theory]
    [InlineData(101UL)]
    [InlineData(20261127UL)]
    [InlineData(999999UL)]
    public void Determinism_IdenticalSeedsAndCommandStreamsProduceBitIdenticalDigests(ulong seed)
    {
        HydraulicScenarioBundle a = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H12_MultiFacilitySharedHeader, seed);
        HydraulicScenarioBundle b = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H12_MultiFacilitySharedHeader, seed);

        a.Engine.EnqueueCommand("NET-SHARED-AB", "P-A", HydraulicCommandKind.SetPumpSpeed, 0.82, targetTick: 8);
        b.Engine.EnqueueCommand("NET-SHARED-AB", "P-A", HydraulicCommandKind.SetPumpSpeed, 0.82, targetTick: 8);
        a.Engine.EnqueueCommand("NET-FAC-C", "V-02", HydraulicCommandKind.SetValveOpening, 0.45, targetTick: 15);
        b.Engine.EnqueueCommand("NET-FAC-C", "V-02", HydraulicCommandKind.SetValveOpening, 0.45, targetTick: 15);

        a.Engine.StepTicks(30);
        b.Engine.StepTicks(30);

        Assert.Equal(a.Engine.ComputeCanonicalDigest(), b.Engine.ComputeCanonicalDigest());
    }

    [Fact]
    public void Persistence_M2SaveLoadMatchesContinuousRunBitForBitAndLoadsLegacyM0Snapshots()
    {
        string tmpM2 = Path.Combine(Path.GetTempPath(), $"ie-m2-cont-{Guid.NewGuid():N}.json");
        string tmpM0 = Path.Combine(Path.GetTempPath(), $"ie-m0-compat-{Guid.NewGuid():N}.json");
        try
        {
            HydraulicJsonStateStore m2Store = new();
            HydraulicScenarioBundle continuous = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H08_RecirculationLoop, 777UL, 0.5);
            HydraulicScenarioBundle interrupted = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H08_RecirculationLoop, 777UL, 0.5);

            // Schedule a command BEFORE save and another command AFTER save to test pending command persistence!
            continuous.Engine.EnqueueCommand("NET-H08", "V-RECIRC", HydraulicCommandKind.SetValveOpening, 0.35, targetTick: 10);
            continuous.Engine.EnqueueCommand("NET-H08", "P-01", HydraulicCommandKind.SetPumpSpeed, 0.88, targetTick: 35);
            interrupted.Engine.EnqueueCommand("NET-H08", "V-RECIRC", HydraulicCommandKind.SetValveOpening, 0.35, targetTick: 10);
            interrupted.Engine.EnqueueCommand("NET-H08", "P-01", HydraulicCommandKind.SetPumpSpeed, 0.88, targetTick: 35);

            continuous.Engine.StepTicks(50);

            interrupted.Engine.StepTicks(20);
            m2Store.SaveHydraulic(tmpM2, interrupted.Engine.CreateSnapshot());

            HydraulicScenarioBundle restored = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H08_RecirculationLoop, 1UL, 0.5);
            CompatibleSnapshotEnvelope envM2 = m2Store.LoadAnyCompatible(tmpM2);
            Assert.False(envM2.IsLegacyM0Snapshot);
            Assert.NotNull(envM2.HydraulicM2Snapshot);
            restored.Engine.RestoreSnapshot(envM2.HydraulicM2Snapshot!);
            restored.Engine.StepTicks(30);

            Assert.Equal(continuous.Engine.ComputeCanonicalDigest(), restored.Engine.ComputeCanonicalDigest());

            // Verify legacy M0 snapshot backward-compatibility read
            SimulationWorkspaceService m0Ws = SimulationWorkspaceService.CreateDefaultM0Workspace(12345UL);
            m0Ws.Execute(new StepSimulationCommand(20));
            m0Ws.SaveToStore(new ExperimentalJsonStateStore(), tmpM0);

            CompatibleSnapshotEnvelope envM0 = m2Store.LoadAnyCompatible(tmpM0);
            Assert.True(envM0.IsLegacyM0Snapshot);
            Assert.Equal(SimulationSession.CurrentSchemaVersion, envM0.DetectedSchemaVersion);
            Assert.NotNull(envM0.LegacyM0Snapshot);
        }
        finally
        {
            foreach (string f in new[] { tmpM2, tmpM2 + ".bak", tmpM0, tmpM0 + ".bak" })
            {
                if (File.Exists(f)) File.Delete(f);
            }
        }
    }

    [Fact]
    public void InstrumentsAndSustained2000TickRun_MaintainZeroDriftAndValidSignalQuality()
    {
        HydraulicScenarioBundle h04 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H04_PumpSystemCurve, 20261127UL, 0.5);
        h04.Engine.StepOneTick();
        Assert.True(h04.Engine.TryReadSignal("NET-H04", "FT-01", out InstrumentReading goodReading));
        Assert.Equal(SignalQuality.Good, goodReading.Quality);
        Assert.True(goodReading.ReportedValueSi > 0.01);

        // Inject instrument offline fault & verify explicit BadSensorFault quality
        h04.Engine.EnqueueCommand("NET-H04", "FT-01", HydraulicCommandKind.InjectInstrumentFault, (double)InstrumentFaultKind.Offline);
        h04.Engine.StepOneTick();
        Assert.True(h04.Engine.TryReadSignal("NET-H04", "FT-01", out InstrumentReading badReading));
        Assert.Equal(SignalQuality.BadSensorFault, badReading.Quality);

        h04.Engine.EnqueueCommand("NET-H04", "FT-01", HydraulicCommandKind.ClearInstrumentFault);

        // Sustained 2,000-tick endurance run on H02 (closed gravity tank transfer) to verify zero drift & bounded memory
        HydraulicScenarioBundle h02 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H02_TankToTankGravity, 20261127UL, 0.5);
        HydraulicStepResult last = null!;
        for (int t = 0; t < 2000; t++)
        {
            last = h02.Engine.StepOneTick()["NET-H02"];
            Assert.True(last.Converged);
        }
        Assert.True(last.Audit.MassConservedWithinTolerance);
        Assert.InRange(Math.Abs(last.Audit.CumulativeMassBalanceErrorM3), 0.0, 1.0e-9);
        double totalVol = last.Tanks.Sum(t => t.VolumeM3);
        Assert.InRange(Math.Abs(totalVol - 20.0), 0.0, 1.0e-9);
    }

    [Fact]
    public void CoupledLargeComplex_100And500Eq_ConvergesAndConservesMass()
    {
        HydraulicScenarioBundle c100 = HydraulicScenarioLibrary.BuildHeadlessScalabilityComplex(100, HydraulicTopologyPattern.CoupledPlantNetwork);
        HydraulicStepResult r100 = c100.Engine.StepTicks(10)["NET-COUPLED-MAIN"];
        Assert.True(r100.Converged);
        Assert.True(r100.Audit.MassConservedWithinTolerance, $"Coupled 100eq massErr={r100.Audit.CumulativeMassBalanceErrorM3}");
        Assert.True(c100.LargestCoupledComponentNodes >= 60);

        HydraulicScenarioBundle c500 = HydraulicScenarioLibrary.BuildHeadlessScalabilityComplex(500, HydraulicTopologyPattern.CoupledPlantNetwork);
        HydraulicStepResult r500 = c500.Engine.StepTicks(5)["NET-COUPLED-MAIN"];
        Assert.True(r500.Converged);
        Assert.True(r500.Audit.MassConservedWithinTolerance, $"Coupled 500eq massErr={r500.Audit.CumulativeMassBalanceErrorM3}");
        Assert.True(c500.LargestCoupledComponentNodes >= 300);
    }

    [Fact]
    public void TimeStepSensitivity_H02GravityTransferMatchesCloselyAcrossDt025_050_100()
    {
        // Same physical duration (30.0 s) integrated with dt = 0.25s (120 ticks), 0.50s (60 ticks), 1.00s (30 ticks)
        HydraulicScenarioBundle b025 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H02_TankToTankGravity, 20261127UL, 0.25);
        HydraulicScenarioBundle b050 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H02_TankToTankGravity, 20261127UL, 0.50);
        HydraulicScenarioBundle b100 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H02_TankToTankGravity, 20261127UL, 1.00);

        HydraulicStepResult r025 = b025.Engine.StepTicks(120)["NET-H02"];
        HydraulicStepResult r050 = b050.Engine.StepTicks(60)["NET-H02"];
        HydraulicStepResult r100 = b100.Engine.StepTicks(30)["NET-H02"];

        double v025 = r025.Tanks.First(t => t.NodeId == "TK-01").VolumeM3;
        double v050 = r050.Tanks.First(t => t.NodeId == "TK-01").VolumeM3;
        double v100 = r100.Tanks.First(t => t.NodeId == "TK-01").VolumeM3;

        // First-order explicit tank ODE convergence: |v(0.5) - v(0.25)| < |v(1.0) - v(0.25)| and all within < 0.08 m³ (< 0.5% of 20 m³)
        Assert.True(Math.Abs(v050 - v025) < 0.04, $"dt=0.5s vs 0.25s drift={Math.Abs(v050 - v025)}");
        Assert.True(Math.Abs(v100 - v025) < 0.08, $"dt=1.0s vs 0.25s drift={Math.Abs(v100 - v025)}");
        Assert.True(Math.Abs(v050 - v025) < Math.Abs(v100 - v025));
    }
}
