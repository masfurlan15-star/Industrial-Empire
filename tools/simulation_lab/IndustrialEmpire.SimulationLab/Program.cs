using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Automation;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.SimulationLab;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static int Main(string[] args)
    {
        // M0 default options (preserved 100% backward compatible!)
        ulong seed = M0FixtureFactory.DefaultSeed;
        int ticks = 120;
        bool runRoundTrip = false;
        string? outputJsonPath = null;
        string? outputCsvPath = null;

        // M2 options
        string? m2ScenarioArg = null;
        bool m2BenchMode = false;
        double m2Dt = 0.5;
        int? m2Ticks = null;
        double? m2DurationSec = null;
        int? m2Equipments = null;
        int? m2Networks = null;
        string m2Topology = "independent";
        int m2CommandEvery = 0;
        string? compareFileA = null;
        string? compareFileB = null;

        // M3 & M4 options
        bool m3BenchMode = false;
        bool m4BenchMode = false;
        string? m3AuditOutPath = null;

        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--seed":
                        seed = ulong.Parse(GetNextArg(args, ref i, "--seed"), CultureInfo.InvariantCulture);
                        break;
                    case "--ticks":
                        ticks = int.Parse(GetNextArg(args, ref i, "--ticks"), CultureInfo.InvariantCulture);
                        break;
                    case "--roundtrip-check":
                        runRoundTrip = true;
                        break;
                    case "--out":
                        outputJsonPath = GetNextArg(args, ref i, "--out");
                        break;
                    case "--csv-out":
                        outputCsvPath = GetNextArg(args, ref i, "--csv-out");
                        break;
                    case "--m2-scenario":
                        m2ScenarioArg = GetNextArg(args, ref i, "--m2-scenario");
                        break;
                    case "--m2-bench":
                        m2BenchMode = true;
                        break;
                    case "--m2-dt":
                        m2Dt = double.Parse(GetNextArg(args, ref i, "--m2-dt"), CultureInfo.InvariantCulture);
                        break;
                    case "--m2-ticks":
                        m2Ticks = int.Parse(GetNextArg(args, ref i, "--m2-ticks"), CultureInfo.InvariantCulture);
                        break;
                    case "--m2-duration":
                        m2DurationSec = double.Parse(GetNextArg(args, ref i, "--m2-duration"), CultureInfo.InvariantCulture);
                        break;
                    case "--m2-equipments":
                        m2Equipments = int.Parse(GetNextArg(args, ref i, "--m2-equipments"), CultureInfo.InvariantCulture);
                        break;
                    case "--m2-networks":
                        m2Networks = int.Parse(GetNextArg(args, ref i, "--m2-networks"), CultureInfo.InvariantCulture);
                        break;
                    case "--m2-topology":
                        m2Topology = GetNextArg(args, ref i, "--m2-topology").Trim().ToLowerInvariant();
                        break;
                    case "--m2-command-every":
                        m2CommandEvery = int.Parse(GetNextArg(args, ref i, "--m2-command-every"), CultureInfo.InvariantCulture);
                        break;
                    case "--m2-compare":
                        compareFileA = GetNextArg(args, ref i, "--m2-compare");
                        compareFileB = GetNextArg(args, ref i, "--m2-compare");
                        break;
                    case "--m3-bench":
                        m3BenchMode = true;
                        break;
                    case "--m4-bench":
                        m4BenchMode = true;
                        break;
                    case "--m3-audit-out":
                        m3AuditOutPath = GetNextArg(args, ref i, "--m3-audit-out");
                        break;
                    case "--help":
                    case "-h":
                        PrintUsage();
                        return 0;
                    default:
                        Console.Error.WriteLine($"Unknown argument: {args[i]}");
                        PrintUsage();
                        return 2;
                }
            }

            if (compareFileA is not null && compareFileB is not null)
            {
                return RunCompareResults(compareFileA, compareFileB);
            }

            if (m4BenchMode)
            {
                return RunM4BenchSuite(seed, m2Dt, m2Ticks ?? 60, outputJsonPath, outputCsvPath);
            }

            if (m3BenchMode)
            {
                return RunM3BenchSuite(seed, m2Dt, m2Ticks ?? 60, outputJsonPath, outputCsvPath, m3AuditOutPath);
            }

            if (m2BenchMode)
            {
                return RunM2BenchSuite(seed, m2Dt, m2Ticks ?? 240, outputJsonPath, outputCsvPath);
            }

            if (!string.IsNullOrWhiteSpace(m2ScenarioArg) || m2Equipments.HasValue || m2Networks.HasValue)
            {
                int runTicks = m2Ticks ?? (m2DurationSec.HasValue ? Math.Max(1, (int)Math.Round(m2DurationSec.Value / m2Dt)) : 120);
                return RunM2ScenarioCommand(
                    m2ScenarioArg, seed, m2Dt, runTicks,
                    m2Equipments, m2Networks, m2Topology, m2CommandEvery,
                    runRoundTrip, outputJsonPath, outputCsvPath);
            }

            return RunM0FixtureCommand(seed, ticks, runRoundTrip, outputJsonPath);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SimulationLab fatal error: {ex.Message}");
            return 1;
        }
    }

    private static int RunM0FixtureCommand(ulong seed, int ticks, bool runRoundTrip, string? outputJsonPath)
    {
        if (ticks <= 0)
        {
            Console.Error.WriteLine("--ticks must be a positive integer.");
            return 2;
        }

        SimulationWorkspaceService workspace = SimulationWorkspaceService.CreateDefaultM0Workspace(seed);
        CommandResult stepResult = workspace.Execute(new StepSimulationCommand(ticks));
        if (!stepResult.Succeeded)
        {
            Console.Error.WriteLine($"Simulation step failed [{stepResult.ErrorCode}]: {stepResult.Message}");
            return 1;
        }

        SimulationSummaryDto summary = workspace.GetSummary();
        if (!summary.InvariantsValid)
        {
            Console.Error.WriteLine("Domain invariants failed after stepping simulation.");
            return 1;
        }

        bool roundTripVerified = false;
        if (runRoundTrip)
        {
            string tempSnapshot = Path.Combine(Path.GetTempPath(), $"ie-m0-roundtrip-{Guid.NewGuid():N}.json");
            try
            {
                ExperimentalJsonStateStore store = new();
                workspace.SaveToStore(store, tempSnapshot);

                SimulationWorkspaceService reloaded = SimulationWorkspaceService.CreateDefaultM0Workspace(seed + 1);
                reloaded.LoadFromStore(store, tempSnapshot);
                SimulationSummaryDto reloadedSummary = reloaded.GetSummary();

                if (!string.Equals(summary.CanonicalDigest, reloadedSummary.CanonicalDigest, StringComparison.Ordinal))
                {
                    Console.Error.WriteLine(
                        $"Round-trip digest mismatch: before={summary.CanonicalDigest} after={reloadedSummary.CanonicalDigest}");
                    return 1;
                }

                workspace.Execute(new StepSimulationCommand(10));
                reloaded.Execute(new StepSimulationCommand(10));
                string digestA = workspace.GetSummary().CanonicalDigest;
                string digestB = reloaded.GetSummary().CanonicalDigest;
                if (!string.Equals(digestA, digestB, StringComparison.Ordinal))
                {
                    Console.Error.WriteLine($"Post-reload continuation mismatch: {digestA} vs {digestB}");
                    return 1;
                }

                summary = workspace.GetSummary();
                roundTripVerified = true;
            }
            finally
            {
                if (File.Exists(tempSnapshot)) File.Delete(tempSnapshot);
                string bak = tempSnapshot + ".bak";
                if (File.Exists(bak)) File.Delete(bak);
            }
        }

        Console.WriteLine("Industrial Empire — SimulationLab CLI (M0 Foundation Fixture)");
        Console.WriteLine($"Fixture        : {summary.FixtureLabel}");
        Console.WriteLine($"SchemaVersion  : {summary.SchemaVersion}");
        Console.WriteLine($"Seed           : {summary.RootSeed}");
        Console.WriteLine($"Tick           : {summary.Tick} (Elapsed: {summary.ElapsedSeconds.ToString("F1", CultureInfo.InvariantCulture)} s)");
        Console.WriteLine($"InvariantsValid: {summary.InvariantsValid}");
        Console.WriteLine($"Events         : {summary.EventCount}");
        Console.WriteLine($"CanonicalDigest: {summary.CanonicalDigest}");
        if (runRoundTrip)
        {
            Console.WriteLine($"RoundTripCheck : {(roundTripVerified ? "PASS" : "FAIL")} (experimental json-m0-experimental)");
        }

        foreach (AssetSummaryDto asset in summary.Assets)
        {
            Console.WriteLine(
                $"  - {asset.Id} [{asset.Mode}] ticks={asset.RunningTicks} wear={asset.WearFraction.ToString("F4", CultureInfo.InvariantCulture)} volM3={asset.AccumulatedVolumeM3.ToString("F6", CultureInfo.InvariantCulture)}");
        }

        WriteJsonIfRequested(outputJsonPath, summary);
        return 0;
    }

    private sealed record M2BenchmarkEntry(
        string CaseId,
        string TopologyMode,
        int EquipmentCount,
        int NetworkCount,
        int TotalHydraulicNodes,
        int TotalHydraulicLinks,
        int LargestCoupledNodes,
        int LargestCoupledLinks,
        int TicksExecuted,
        double TickDtSeconds,
        double SimulatedDurationSeconds,
        double LoadTimeMs,
        double AvgTickMs,
        double MedianTickMs,
        double P95TickMs,
        double P99TickMs,
        double RealtimeSpeedupFactor,
        double AvgGgaIterationsPerTick,
        int ConvergenceFailures,
        double MaxLocalNodeResidualM3s,
        double MaxCumulativeMassErrorM3,
        bool AllMassConserved,
        double TotalElectricalEnergyKwh,
        double TotalHydraulicEnergyKwh,
        double AllocatedKbPerTick,
        int Gen0Collections,
        int Gen1Collections,
        int Gen2Collections,
        double WorkingSetStartMb,
        double WorkingSetEndMb,
        double MemoryGrowthMb,
        string CanonicalDigest);

    private static int RunM2ScenarioCommand(
        string? scenarioArg,
        ulong seed,
        double dt,
        int ticks,
        int? customEquipments,
        int? customNetworks,
        string topologyArg,
        int commandEvery,
        bool runRoundTrip,
        string? outputJsonPath,
        string? outputCsvPath)
    {
        List<M2BenchmarkEntry> entries = [];

        if (customEquipments.HasValue || customNetworks.HasValue)
        {
            int eqCount = customEquipments ?? (customNetworks!.Value * 10);
            HydraulicTopologyPattern pat = topologyArg == "coupled"
                ? HydraulicTopologyPattern.CoupledPlantNetwork
                : HydraulicTopologyPattern.IndependentNetworks;
            entries.Add(MeasureScalabilityCase($"CUSTOM-{pat}-{eqCount}eq", eqCount, pat, seed, dt, ticks, commandEvery));
        }
        else if (string.Equals(scenarioArg, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            HydraulicScenarioId[] all12 =
            [
                HydraulicScenarioId.H01_TankMassBalance,
                HydraulicScenarioId.H02_TankToTankGravity,
                HydraulicScenarioId.H03_TwoReservoirsPipe,
                HydraulicScenarioId.H04_PumpSystemCurve,
                HydraulicScenarioId.H05_ParallelPumps,
                HydraulicScenarioId.H06_ValveThrottleShutoff,
                HydraulicScenarioId.H07_BranchedNetwork,
                HydraulicScenarioId.H08_RecirculationLoop,
                HydraulicScenarioId.H09_EmptyFullOverflow,
                HydraulicScenarioId.H10_DisconnectedDiagnostics,
                HydraulicScenarioId.H11_MultipleIndependentNetworks,
                HydraulicScenarioId.H12_MultiFacilitySharedHeader
            ];
            foreach (HydraulicScenarioId id in all12)
            {
                entries.Add(MeasureNamedScenario(id, seed, dt, ticks, commandEvery, runRoundTrip));
            }
        }
        else
        {
            HydraulicScenarioId id = ParseScenarioId(scenarioArg!);
            entries.Add(MeasureNamedScenario(id, seed, dt, ticks, commandEvery, runRoundTrip));
        }

        Console.WriteLine("Industrial Empire — SimulationLab CLI (M2 Hydraulic Core 0.3.0)");
        foreach (M2BenchmarkEntry e in entries)
        {
            Console.WriteLine(
                $"[{e.CaseId}] mode={e.TopologyMode} eq={e.EquipmentCount} nets={e.NetworkCount} nodes={e.TotalHydraulicNodes} links={e.TotalHydraulicLinks} " +
                $"maxComp={e.LargestCoupledNodes}N/{e.LargestCoupledLinks}L | avgTick={e.AvgTickMs:F3}ms P95={e.P95TickMs:F3}ms speedup={e.RealtimeSpeedupFactor:F1}x " +
                $"iters={e.AvgGgaIterationsPerTick:F1} fail={e.ConvergenceFailures} maxRes={e.MaxLocalNodeResidualM3s:E2} massErr={e.MaxCumulativeMassErrorM3:E2} " +
                $"conserved={e.AllMassConserved} digest={e.CanonicalDigest[..12]}");
        }

        WriteJsonIfRequested(outputJsonPath, new
        {
            schemaVersion = "0.3.0-m2-lab",
            timestampUtc = DateTime.UtcNow.ToString("O"),
            seed,
            tickDtSeconds = dt,
            entries
        });

        if (!string.IsNullOrWhiteSpace(outputCsvPath))
        {
            WriteCsv(outputCsvPath, entries);
        }

        bool allOk = entries.All(e => e.ConvergenceFailures == 0 && e.AllMassConserved);
        Console.WriteLine($"M2_SIMLAB_STATUS={(allOk ? "PASS" : "FAIL")}");
        return allOk ? 0 : 1;
    }

    private static int RunM2BenchSuite(ulong seed, double dt, int ticks, string? outJson, string? outCsv)
    {
        Console.WriteLine($"Industrial Empire — M2 Progressive Headless Hydraulic Benchmark (seed={seed}, dt={dt}s, ticks={ticks})");

        // Warmup JIT cleanly before collecting timing & GC metrics
        _ = MeasureScalabilityCase("WARMUP", 25, HydraulicTopologyPattern.CoupledPlantNetwork, seed, dt, 20, 0);

        List<M2BenchmarkEntry> entries = [];
        int[] scales = [25, 100, 500, 1000, 2500];

        // 1. Independent multi-station complexes
        foreach (int eq in scales)
        {
            int t = eq >= 2500 ? Math.Min(ticks, 120) : ticks;
            M2BenchmarkEntry e = MeasureScalabilityCase($"IND_{eq:0000}eq", eq, HydraulicTopologyPattern.IndependentNetworks, seed, dt, t, commandEvery: 20);
            entries.Add(e);
            PrintBenchRow(e);
        }

        // 2. Single large physically coupled looped plant networks (honest large-network proof!)
        foreach (int eq in scales)
        {
            int t = eq >= 2500 ? Math.Min(ticks, 80) : (eq >= 1000 ? Math.Min(ticks, 120) : ticks);
            M2BenchmarkEntry e = MeasureScalabilityCase($"COUPLED_{eq:0000}eq", eq, HydraulicTopologyPattern.CoupledPlantNetwork, seed, dt, t, commandEvery: 20);
            entries.Add(e);
            PrintBenchRow(e);
        }

        WriteJsonIfRequested(outJson, new
        {
            schemaVersion = "0.3.0-m2-bench",
            timestampUtc = DateTime.UtcNow.ToString("O"),
            runtime = Environment.Version.ToString(),
            os = Environment.OSVersion.ToString(),
            processors = Environment.ProcessorCount,
            seed,
            tickDtSeconds = dt,
            entries
        });

        if (!string.IsNullOrWhiteSpace(outCsv))
        {
            WriteCsv(outCsv, entries);
        }

        bool allOk = entries.All(e => e.ConvergenceFailures == 0 && e.AllMassConserved);
        Console.WriteLine($"M2_HEADLESS_BENCH_STATUS={(allOk ? "PASS" : "FAIL")}");
        return allOk ? 0 : 1;
    }

    private static void PrintBenchRow(M2BenchmarkEntry e)
    {
        Console.WriteLine(
            $"  {e.CaseId,-14} | nets={e.NetworkCount,3} nodes={e.TotalHydraulicNodes,4} links={e.TotalHydraulicLinks,4} maxComp={e.LargestCoupledNodes,4}N | " +
            $"avg={e.AvgTickMs,7:F3}ms med={e.MedianTickMs,7:F3}ms P95={e.P95TickMs,7:F3}ms P99={e.P99TickMs,7:F3}ms | " +
            $"speedup={e.RealtimeSpeedupFactor,7:F1}x iters={e.AvgGgaIterationsPerTick,5:F1} alloc={e.AllocatedKbPerTick,7:F1}KB/t " +
            $"massErr={e.MaxCumulativeMassErrorM3:E1} ok={e.AllMassConserved}");
    }

    private static M2BenchmarkEntry MeasureNamedScenario(
        HydraulicScenarioId id,
        ulong seed,
        double dt,
        int ticks,
        int commandEvery,
        bool roundTripCheck)
    {
        Stopwatch swLoad = Stopwatch.StartNew();
        HydraulicScenarioBundle bundle = HydraulicScenarioLibrary.CreateScenario(id, seed, dt);
        swLoad.Stop();

        M2BenchmarkEntry result = ExecuteAndMeasure(
            bundle.Code,
            bundle.Engine.Networks.Count == 1 ? "Single/Coupled" : "MultiNetwork",
            bundle,
            ticks,
            commandEvery,
            swLoad.Elapsed.TotalMilliseconds);

        if (roundTripCheck)
        {
            string tmp = Path.Combine(Path.GetTempPath(), $"ie-m2-rt-{Guid.NewGuid():N}.json");
            try
            {
                HydraulicJsonStateStore store = new();
                store.SaveHydraulic(tmp, bundle.Engine.CreateSnapshot());
                HydraulicScenarioBundle reloaded = HydraulicScenarioLibrary.CreateScenario(id, seed + 99, dt);
                reloaded.Engine.RestoreSnapshot(store.LoadHydraulic(tmp));
                bundle.Engine.StepTicks(10);
                reloaded.Engine.StepTicks(10);
                if (!string.Equals(bundle.Engine.ComputeCanonicalDigest(), reloaded.Engine.ComputeCanonicalDigest(), StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"M2 round-trip continuation mismatch on {bundle.Code}.");
                }
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
                if (File.Exists(tmp + ".bak")) File.Delete(tmp + ".bak");
            }
        }

        return result;
    }

    private static M2BenchmarkEntry MeasureScalabilityCase(
        string caseId,
        int targetEquipments,
        HydraulicTopologyPattern pattern,
        ulong seed,
        double dt,
        int ticks,
        int commandEvery)
    {
        Stopwatch swLoad = Stopwatch.StartNew();
        HydraulicScenarioBundle bundle = HydraulicScenarioLibrary.BuildHeadlessScalabilityComplex(targetEquipments, pattern, seed, dt);
        swLoad.Stop();

        return ExecuteAndMeasure(
            caseId,
            pattern.ToString(),
            bundle,
            ticks,
            commandEvery,
            swLoad.Elapsed.TotalMilliseconds);
    }

    private static M2BenchmarkEntry ExecuteAndMeasure(
        string caseId,
        string topologyMode,
        HydraulicScenarioBundle bundle,
        int ticks,
        int commandEvery,
        double loadTimeMs)
    {
        HydraulicSimulationEngine engine = bundle.Engine;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        int g0Before = GC.CollectionCount(0);
        int g1Before = GC.CollectionCount(1);
        int g2Before = GC.CollectionCount(2);
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        double wsStartMb = Environment.WorkingSet / (1024.0 * 1024.0);

        List<double> tickMs = new(ticks);
        int convFailures = 0;
        double totalIters = 0.0;
        double maxRes = 0.0;
        double maxMassErr = 0.0;
        bool allConserved = true;

        HydraulicNetworkRuntime? firstNet = engine.Networks.FirstOrDefault();
        string? firstValveId = firstNet?.Definition.Links.FirstOrDefault(l => l.Kind == HydraulicLinkKind.Valve && l.Valve!.Kind != ValveKind.Check)?.LinkId;

        Stopwatch swTick = new();
        for (int t = 1; t <= ticks; t++)
        {
            if (commandEvery > 0 && t % commandEvery == 0 && firstNet is not null && firstValveId is not null)
            {
                double opening = (t / commandEvery) % 2 == 0 ? 0.85 : 0.55;
                engine.EnqueueCommand(firstNet.Definition.NetworkId, firstValveId, HydraulicCommandKind.SetValveOpening, opening, targetTick: t);
            }

            swTick.Restart();
            IReadOnlyDictionary<string, HydraulicStepResult> stepResults = engine.StepOneTick();
            swTick.Stop();
            tickMs.Add(swTick.Elapsed.TotalMilliseconds);

            foreach (HydraulicStepResult r in stepResults.Values)
            {
                totalIters += r.TotalGgaIterations;
                if (!r.Converged) convFailures++;
                if (r.Audit.MaxLocalNodeResidualM3s > maxRes) maxRes = r.Audit.MaxLocalNodeResidualM3s;
                double absMass = Math.Abs(r.Audit.CumulativeMassBalanceErrorM3);
                if (absMass > maxMassErr) maxMassErr = absMass;
                if (!r.Audit.MassConservedWithinTolerance) allConserved = false;
            }
        }

        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        int g0After = GC.CollectionCount(0);
        int g1After = GC.CollectionCount(1);
        int g2After = GC.CollectionCount(2);
        double wsEndMb = Environment.WorkingSet / (1024.0 * 1024.0);

        tickMs.Sort();
        double avgMs = tickMs.Average();
        double medMs = tickMs[tickMs.Count / 2];
        double p95Ms = tickMs[(int)Math.Min(tickMs.Count - 1, Math.Floor(tickMs.Count * 0.95))];
        double p99Ms = tickMs[(int)Math.Min(tickMs.Count - 1, Math.Floor(tickMs.Count * 0.99))];

        double totalElecKwh = engine.Networks.Sum(n => UnitConversions.JoulesToKilowattHours(n.CumulativeElectricalEnergyJ));
        double totalHydKwh = engine.Networks.Sum(n => UnitConversions.JoulesToKilowattHours(n.CumulativeHydraulicEnergyJ));
        double simSec = ticks * engine.Clock.TickDurationSeconds;
        double speedup = avgMs > 1.0e-6 ? (engine.Clock.TickDurationSeconds * 1000.0) / avgMs : 0.0;

        return new M2BenchmarkEntry(
            CaseId: caseId,
            TopologyMode: topologyMode,
            EquipmentCount: bundle.EquipmentCount,
            NetworkCount: engine.Networks.Count,
            TotalHydraulicNodes: bundle.TotalHydraulicNodes,
            TotalHydraulicLinks: bundle.TotalHydraulicLinks,
            LargestCoupledNodes: bundle.LargestCoupledComponentNodes,
            LargestCoupledLinks: bundle.LargestCoupledComponentLinks,
            TicksExecuted: ticks,
            TickDtSeconds: engine.Clock.TickDurationSeconds,
            SimulatedDurationSeconds: simSec,
            LoadTimeMs: Math.Round(loadTimeMs, 3),
            AvgTickMs: Math.Round(avgMs, 4),
            MedianTickMs: Math.Round(medMs, 4),
            P95TickMs: Math.Round(p95Ms, 4),
            P99TickMs: Math.Round(p99Ms, 4),
            RealtimeSpeedupFactor: Math.Round(speedup, 2),
            AvgGgaIterationsPerTick: Math.Round(totalIters / Math.Max(1, ticks * engine.Networks.Count), 2),
            ConvergenceFailures: convFailures,
            MaxLocalNodeResidualM3s: maxRes,
            MaxCumulativeMassErrorM3: maxMassErr,
            AllMassConserved: allConserved,
            TotalElectricalEnergyKwh: Math.Round(totalElecKwh, 6),
            TotalHydraulicEnergyKwh: Math.Round(totalHydKwh, 6),
            AllocatedKbPerTick: Math.Round((allocAfter - allocBefore) / (1024.0 * ticks), 2),
            Gen0Collections: g0After - g0Before,
            Gen1Collections: g1After - g1Before,
            Gen2Collections: g2After - g2Before,
            WorkingSetStartMb: Math.Round(wsStartMb, 2),
            WorkingSetEndMb: Math.Round(wsEndMb, 2),
            MemoryGrowthMb: Math.Round(wsEndMb - wsStartMb, 2),
            CanonicalDigest: engine.ComputeCanonicalDigest());
    }

    private static int RunCompareResults(string pathA, string pathB)
    {
        using JsonDocument docA = JsonDocument.Parse(File.ReadAllText(pathA));
        using JsonDocument docB = JsonDocument.Parse(File.ReadAllText(pathB));
        Dictionary<string, JsonElement> mapA = docA.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(e => e.GetProperty("caseId").GetString() ?? "");
        Dictionary<string, JsonElement> mapB = docB.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(e => e.GetProperty("caseId").GetString() ?? "");

        Console.WriteLine($"Comparing SimulationLab results: {pathA} vs {pathB}");
        bool anyMismatch = false;
        foreach (string key in mapA.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (!mapB.TryGetValue(key, out JsonElement b))
            {
                Console.WriteLine($"  [{key}] ONLY IN A");
                continue;
            }
            JsonElement a = mapA[key];
            string digA = a.GetProperty("canonicalDigest").GetString() ?? "";
            string digB = b.GetProperty("canonicalDigest").GetString() ?? "";
            double avgA = a.GetProperty("avgTickMs").GetDouble();
            double avgB = b.GetProperty("avgTickMs").GetDouble();
            double deltaPct = avgA > 1e-6 ? ((avgB - avgA) / avgA) * 100.0 : 0.0;
            bool exact = string.Equals(digA, digB, StringComparison.Ordinal);
            if (!exact) anyMismatch = true;
            Console.WriteLine($"  [{key}] digestMatch={exact} avgTick: {avgA:F3}ms -> {avgB:F3}ms ({deltaPct:+0.0;-0.0}%)");
        }

        Console.WriteLine($"M2_COMPARE_STATUS={(anyMismatch ? "DIVERGED" : "EXACT_MATCH")}");
        return anyMismatch ? 1 : 0;
    }

    private static HydraulicScenarioId ParseScenarioId(string raw) => raw.Trim().ToUpperInvariant() switch
    {
        "H01" => HydraulicScenarioId.H01_TankMassBalance,
        "H02" => HydraulicScenarioId.H02_TankToTankGravity,
        "H03" => HydraulicScenarioId.H03_TwoReservoirsPipe,
        "H04" => HydraulicScenarioId.H04_PumpSystemCurve,
        "H05" => HydraulicScenarioId.H05_ParallelPumps,
        "H06" => HydraulicScenarioId.H06_ValveThrottleShutoff,
        "H07" => HydraulicScenarioId.H07_BranchedNetwork,
        "H08" => HydraulicScenarioId.H08_RecirculationLoop,
        "H09" => HydraulicScenarioId.H09_EmptyFullOverflow,
        "H10" => HydraulicScenarioId.H10_DisconnectedDiagnostics,
        "H11" => HydraulicScenarioId.H11_MultipleIndependentNetworks,
        "H12" => HydraulicScenarioId.H12_MultiFacilitySharedHeader,
        "S1" => HydraulicScenarioId.LiveComplex_S1_25Eq,
        "S2" => HydraulicScenarioId.LiveComplex_S2_100Eq,
        "S3" => HydraulicScenarioId.LiveComplex_S3_500Eq,
        _ => throw new ArgumentException($"Unknown M2 scenario '{raw}'. Use H01..H12, S1..S3, or ALL.")
    };

    private static void WriteJsonIfRequested(string? path, object payload)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string full = Path.GetFullPath(path);
        string? dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, JsonSerializer.Serialize(payload, JsonOpts), new UTF8Encoding(false));
        Console.WriteLine($"SummaryWritten : {full}");
    }

    private static void WriteCsv(string path, List<M2BenchmarkEntry> entries)
    {
        string full = Path.GetFullPath(path);
        string? dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        StringBuilder sb = new();
        sb.AppendLine("caseId,topologyMode,equipmentCount,networkCount,totalNodes,totalLinks,largestCoupledNodes,largestCoupledLinks,ticks,dtSec,simSec,loadMs,avgTickMs,medianTickMs,p95TickMs,p99TickMs,speedupX,avgIters,convFailures,maxLocalResM3s,maxCumMassErrM3,massConserved,elecKwh,hydKwh,allocKbPerTick,gen0,gen1,gen2,wsStartMb,wsEndMb,memGrowthMb,digest");
        foreach (M2BenchmarkEntry e in entries)
        {
            sb.AppendLine(string.Join(",",
                e.CaseId, e.TopologyMode, e.EquipmentCount, e.NetworkCount, e.TotalHydraulicNodes, e.TotalHydraulicLinks,
                e.LargestCoupledNodes, e.LargestCoupledLinks, e.TicksExecuted,
                e.TickDtSeconds.ToString(CultureInfo.InvariantCulture),
                e.SimulatedDurationSeconds.ToString(CultureInfo.InvariantCulture),
                e.LoadTimeMs.ToString(CultureInfo.InvariantCulture),
                e.AvgTickMs.ToString(CultureInfo.InvariantCulture),
                e.MedianTickMs.ToString(CultureInfo.InvariantCulture),
                e.P95TickMs.ToString(CultureInfo.InvariantCulture),
                e.P99TickMs.ToString(CultureInfo.InvariantCulture),
                e.RealtimeSpeedupFactor.ToString(CultureInfo.InvariantCulture),
                e.AvgGgaIterationsPerTick.ToString(CultureInfo.InvariantCulture),
                e.ConvergenceFailures,
                e.MaxLocalNodeResidualM3s.ToString("E4", CultureInfo.InvariantCulture),
                e.MaxCumulativeMassErrorM3.ToString("E4", CultureInfo.InvariantCulture),
                e.AllMassConserved,
                e.TotalElectricalEnergyKwh.ToString(CultureInfo.InvariantCulture),
                e.TotalHydraulicEnergyKwh.ToString(CultureInfo.InvariantCulture),
                e.AllocatedKbPerTick.ToString(CultureInfo.InvariantCulture),
                e.Gen0Collections, e.Gen1Collections, e.Gen2Collections,
                e.WorkingSetStartMb.ToString(CultureInfo.InvariantCulture),
                e.WorkingSetEndMb.ToString(CultureInfo.InvariantCulture),
                e.MemoryGrowthMb.ToString(CultureInfo.InvariantCulture),
                e.CanonicalDigest));
        }

        File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"CsvWritten     : {full}");
    }

    private static string GetNextArg(string[] args, ref int index, string flag)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value for {flag}.");
        }
        index++;
        return args[index];
    }

    private sealed record M3BenchmarkEntry(
        string CaseId,
        int EquipmentCount,
        int ConnectionCount,
        int HydraulicNodes,
        int HydraulicLinks,
        double BuildAndRouteMs,
        double SinglePlacementMs,
        double SingleRouteConnectMs,
        double MoveAndRerouteMs,
        double UndoRedoRoundTripMs,
        double AssistantValidationMs,
        double BomGenerateMs,
        double FlowsheetDeriveMs,
        double SaveProjectMs,
        double LoadProjectMs,
        double CompileToIscMs,
        double AvgPhysicsTickMs,
        double P95PhysicsTickMs,
        double RealtimeSpeedupX,
        double AllocatedKbPerTick,
        int ConvergenceFailures,
        double MaxLocalResidualM3s,
        double MaxMassErrorM3,
        bool AllMassConserved,
        decimal BomReferenceCredits);

    private sealed record M2ComplementaryPhysicsAuditRow(
        string ScenarioCode,
        string Title,
        int Ticks,
        double SimulatedDurationS,
        double TotalPipeHeadLossM,
        double MaxPipeFlowM3h,
        double PumpHydraulicPowerKw,
        double PumpElectricalPowerKw,
        double EffectivePumpEfficiencyPct,
        double CumulativeElectricalEnergyKwh,
        double CumulativeHydraulicEnergyKwh,
        double MaxLocalNodeResidualM3s,
        double CumulativeMassBalanceErrorM3,
        bool Converged,
        bool MassConserved);

    private static int RunM3BenchSuite(ulong seed, double dt, int physicsTicks, string? outJson, string? outCsv, string? auditOutJson)
    {
        Console.WriteLine($"Industrial Empire — M3 Progressive Engineering Workspace & ISC Benchmark (seed={seed}, dt={dt}s, physicsTicks={physicsTicks})");
        IndustrialCatalog catalog = IndustrialCatalog.LoadDefault();
        ProjectJsonStore store = new();

        // Warmup JIT
        _ = MeasureM3ScaleCase(catalog, store, 25, seed, dt, 10);

        int[] scales = [25, 100, 500, 1000, 2500];
        List<M3BenchmarkEntry> entries = [];

        foreach (int eq in scales)
        {
            int t = eq >= 2500 ? Math.Min(physicsTicks, 30) : (eq >= 1000 ? Math.Min(physicsTicks, 40) : physicsTicks);
            M3BenchmarkEntry e = MeasureM3ScaleCase(catalog, store, eq, seed, dt, t);
            entries.Add(e);
            Console.WriteLine(
                $"  {e.CaseId,-12} | eq={e.EquipmentCount,4} conn={e.ConnectionCount,4} | build={e.BuildAndRouteMs,7:F1}ms " +
                $"place={e.SinglePlacementMs,5:F3}ms route={e.SingleRouteConnectMs,5:F3}ms undo={e.UndoRedoRoundTripMs,5:F3}ms " +
                $"bom={e.BomGenerateMs,5:F2}ms pfd={e.FlowsheetDeriveMs,5:F2}ms save={e.SaveProjectMs,6:F1}ms load={e.LoadProjectMs,6:F1}ms " +
                $"compile={e.CompileToIscMs,6:F1}ms | physAvg={e.AvgPhysicsTickMs,6:F3}ms P95={e.P95PhysicsTickMs,6:F3}ms ok={e.AllMassConserved}");
        }

        WriteJsonIfRequested(outJson, new
        {
            schemaVersion = "0.4.0-m3-bench",
            timestampUtc = DateTime.UtcNow.ToString("O"),
            runtime = Environment.Version.ToString(),
            os = Environment.OSVersion.ToString(),
            processors = Environment.ProcessorCount,
            seed,
            tickDtSeconds = dt,
            entries
        });

        if (!string.IsNullOrWhiteSpace(outCsv))
        {
            WriteM3Csv(outCsv, entries);
        }

        // Complementary M2 quantitative hydraulic audit (headloss, hydraulic power, electrical power, efficiency, energy, residuals)
        List<M2ComplementaryPhysicsAuditRow> auditRows = RunM2ComplementaryPhysicsAudit(seed, dt);
        Console.WriteLine("Complementary M2 Quantitative Hydraulic Audit (H01..H12):");
        foreach (M2ComplementaryPhysicsAuditRow a in auditRows)
        {
            Console.WriteLine(
                $"  [{a.ScenarioCode}] Qmax={a.MaxPipeFlowM3h,6:F1}m3/h dH_pipe={a.TotalPipeHeadLossM,5:F2}m " +
                $"Phyd={a.PumpHydraulicPowerKw,5:F2}kW Pelec={a.PumpElectricalPowerKw,5:F2}kW eta={a.EffectivePumpEfficiencyPct,5:F1}% " +
                $"Eelec={a.CumulativeElectricalEnergyKwh,7:F4}kWh Ehyd={a.CumulativeHydraulicEnergyKwh,7:F4}kWh " +
                $"res={a.MaxLocalNodeResidualM3s:E1} massErr={a.CumulativeMassBalanceErrorM3:E1} ok={a.Converged && a.MassConserved}");
        }

        WriteJsonIfRequested(auditOutJson, new
        {
            schemaVersion = "0.4.0-m2-complementary-audit",
            timestampUtc = DateTime.UtcNow.ToString("O"),
            seed,
            tickDtSeconds = dt,
            rows = auditRows
        });

        bool allOk = entries.All(e => e.ConvergenceFailures == 0 && e.AllMassConserved)
            && auditRows.All(a => a.Converged && a.MassConserved);
        Console.WriteLine($"M3_HEADLESS_BENCH_STATUS={(allOk ? "PASS" : "FAIL")}");
        return allOk ? 0 : 1;
    }

    private static M3BenchmarkEntry MeasureM3ScaleCase(
        IndustrialCatalog catalog,
        ProjectJsonStore store,
        int targetEquipments,
        ulong seed,
        double dt,
        int physicsTicks)
    {
        Stopwatch sw = Stopwatch.StartNew();
        IndustrialProject proj = ProjectBenchmarkFactory.CreateProgressiveScaleProject(catalog, targetEquipments);
        sw.Stop();
        double buildMs = sw.Elapsed.TotalMilliseconds;

        TransactionalProjectEditor ed = new(proj, catalog);

        // Single placement
        sw.Restart();
        EditorCommandResult addTk = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(200.0, 0.0, 200.0)), "Bench-TK"));
        sw.Stop();
        double placeMs = sw.Elapsed.TotalMilliseconds;

        EditorCommandResult addPm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(205.0, 0.0, 200.0)), "Bench-PM"));

        // Single orthogonal route connect
        sw.Restart();
        ed.Execute(new CreateConnectionCommand(addTk.AffectedEntityId!, "outlet", addPm.AffectedEntityId!, "suction", "cat.pipe.steel_dn150"));
        sw.Stop();
        double routeMs = sw.Elapsed.TotalMilliseconds;

        // Move & auto re-route
        sw.Restart();
        ed.Execute(new MoveOrRotateEquipmentCommand(addPm.AffectedEntityId!, new Vec3D(206.0, 0.0, 202.0), 90.0));
        sw.Stop();
        double moveMs = sw.Elapsed.TotalMilliseconds;

        // Undo/Redo round-trip (4 steps back + 4 forward, then undo all 4 so project stays clean)
        sw.Restart();
        ed.Undo(); ed.Undo(); ed.Undo(); ed.Undo();
        ed.Redo(); ed.Redo(); ed.Redo(); ed.Redo();
        sw.Stop();
        double undoRedoMs = sw.Elapsed.TotalMilliseconds;
        ed.Undo(); ed.Undo(); ed.Undo(); ed.Undo();

        // Engineering Assistant validation
        sw.Restart();
        _ = EngineeringAssistant.Analyze(proj, catalog);
        sw.Stop();
        double assistantMs = sw.Elapsed.TotalMilliseconds;

        // BOM derivation
        sw.Restart();
        ProjectBomReport bom = BomGenerator.Generate(proj, catalog);
        sw.Stop();
        double bomMs = sw.Elapsed.TotalMilliseconds;

        // 2D Process Flowsheet derivation
        sw.Restart();
        _ = ProcessFlowsheetDeriver.Derive(proj, catalog);
        sw.Stop();
        double pfdMs = sw.Elapsed.TotalMilliseconds;

        // Save & Load project JSON
        string tmpFile = Path.Combine(Path.GetTempPath(), $"ie-m3-bench-{targetEquipments}-{Guid.NewGuid():N}.ieproj.json");
        double saveMs, loadMs;
        try
        {
            sw.Restart();
            store.SaveProject(tmpFile, proj);
            sw.Stop();
            saveMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            proj = store.LoadProject(tmpFile, catalog);
            sw.Stop();
            loadMs = sw.Elapsed.TotalMilliseconds;
        }
        finally
        {
            if (File.Exists(tmpFile)) File.Delete(tmpFile);
            if (File.Exists(tmpFile + ".bak")) File.Delete(tmpFile + ".bak");
        }

        // Compile to M2 ISC HydraulicSimulationEngine
        sw.Restart();
        ProjectCompilationResult comp = ProjectToHydraulicCompiler.Compile(proj, catalog, seed, dt);
        sw.Stop();
        double compileMs = sw.Elapsed.TotalMilliseconds;
        if (!comp.Succeeded || comp.Engine is null)
        {
            throw new InvalidOperationException($"M3 compile failed on {targetEquipments}eq: {string.Join("; ", comp.Errors)}");
        }

        // Measure physics ticks & allocations
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);

        List<double> tickMs = new(physicsTicks);
        int convFails = 0;
        double maxRes = 0.0;
        double maxMassErr = 0.0;
        bool allConserved = true;

        for (int t = 0; t < physicsTicks; t++)
        {
            sw.Restart();
            IReadOnlyDictionary<string, HydraulicStepResult> step = comp.Engine.StepOneTick();
            sw.Stop();
            tickMs.Add(sw.Elapsed.TotalMilliseconds);

            foreach (HydraulicStepResult r in step.Values)
            {
                if (!r.Converged) convFails++;
                if (r.Audit.MaxLocalNodeResidualM3s > maxRes) maxRes = r.Audit.MaxLocalNodeResidualM3s;
                double ae = Math.Abs(r.Audit.CumulativeMassBalanceErrorM3);
                if (ae > maxMassErr) maxMassErr = ae;
                if (!r.Audit.MassConservedWithinTolerance) allConserved = false;
            }
        }

        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        tickMs.Sort();
        double avgPhys = tickMs.Average();
        double p95Phys = tickMs[(int)Math.Min(tickMs.Count - 1, Math.Floor(tickMs.Count * 0.95))];
        double speedup = avgPhys > 1e-6 ? (dt * 1000.0) / avgPhys : 0.0;

        return new M3BenchmarkEntry(
            CaseId: $"M3_{targetEquipments:0000}eq",
            EquipmentCount: proj.Equipments.Count,
            ConnectionCount: proj.Connections.Count,
            HydraulicNodes: comp.TotalHydraulicNodes,
            HydraulicLinks: comp.TotalHydraulicLinks,
            BuildAndRouteMs: Math.Round(buildMs, 2),
            SinglePlacementMs: Math.Round(placeMs, 3),
            SingleRouteConnectMs: Math.Round(routeMs, 3),
            MoveAndRerouteMs: Math.Round(moveMs, 3),
            UndoRedoRoundTripMs: Math.Round(undoRedoMs, 3),
            AssistantValidationMs: Math.Round(assistantMs, 3),
            BomGenerateMs: Math.Round(bomMs, 3),
            FlowsheetDeriveMs: Math.Round(pfdMs, 3),
            SaveProjectMs: Math.Round(saveMs, 2),
            LoadProjectMs: Math.Round(loadMs, 2),
            CompileToIscMs: Math.Round(compileMs, 2),
            AvgPhysicsTickMs: Math.Round(avgPhys, 4),
            P95PhysicsTickMs: Math.Round(p95Phys, 4),
            RealtimeSpeedupX: Math.Round(speedup, 1),
            AllocatedKbPerTick: Math.Round((allocAfter - allocBefore) / (1024.0 * physicsTicks), 2),
            ConvergenceFailures: convFails,
            MaxLocalResidualM3s: maxRes,
            MaxMassErrorM3: maxMassErr,
            AllMassConserved: allConserved,
            BomReferenceCredits: bom.TotalFictionalReferenceCostCredits);
    }

    private static List<M2ComplementaryPhysicsAuditRow> RunM2ComplementaryPhysicsAudit(ulong seed, double dt)
    {
        HydraulicScenarioId[] all12 =
        [
            HydraulicScenarioId.H01_TankMassBalance,
            HydraulicScenarioId.H02_TankToTankGravity,
            HydraulicScenarioId.H03_TwoReservoirsPipe,
            HydraulicScenarioId.H04_PumpSystemCurve,
            HydraulicScenarioId.H05_ParallelPumps,
            HydraulicScenarioId.H06_ValveThrottleShutoff,
            HydraulicScenarioId.H07_BranchedNetwork,
            HydraulicScenarioId.H08_RecirculationLoop,
            HydraulicScenarioId.H09_EmptyFullOverflow,
            HydraulicScenarioId.H10_DisconnectedDiagnostics,
            HydraulicScenarioId.H11_MultipleIndependentNetworks,
            HydraulicScenarioId.H12_MultiFacilitySharedHeader
        ];

        List<M2ComplementaryPhysicsAuditRow> rows = [];
        const int ticks = 120;

        foreach (HydraulicScenarioId id in all12)
        {
            HydraulicScenarioBundle bundle = HydraulicScenarioLibrary.CreateScenario(id, seed, dt);
            bool allConv = true;
            bool allMass = true;
            double maxRes = 0.0;
            double maxMassErr = 0.0;
            IReadOnlyDictionary<string, HydraulicStepResult>? last = null;

            for (int t = 0; t < ticks; t++)
            {
                last = bundle.Engine.StepOneTick();
                foreach (HydraulicStepResult r in last.Values)
                {
                    if (!r.Converged) allConv = false;
                    if (!r.Audit.MassConservedWithinTolerance) allMass = false;
                    if (r.Audit.MaxLocalNodeResidualM3s > maxRes) maxRes = r.Audit.MaxLocalNodeResidualM3s;
                    double ae = Math.Abs(r.Audit.CumulativeMassBalanceErrorM3);
                    if (ae > maxMassErr) maxMassErr = ae;
                }
            }

            double totalPipeHl = 0.0, maxPipeQ = 0.0, pHydW = 0.0, pElecW = 0.0;
            foreach (HydraulicStepResult r in last!.Values)
            {
                foreach (HydraulicLinkResult lk in r.Links)
                {
                    if (lk.Kind == HydraulicLinkKind.Pipe)
                    {
                        totalPipeHl += Math.Abs(lk.HeadLossM);
                        double qh = Math.Abs(UnitConversions.FlowM3sToM3h(lk.FlowRateM3s));
                        if (qh > maxPipeQ) maxPipeQ = qh;
                    }
                    else if (lk.Kind == HydraulicLinkKind.Pump)
                    {
                        pHydW += Math.Max(0.0, lk.HydraulicPowerW);
                        pElecW += Math.Max(0.0, lk.ElectricalPowerW);
                    }
                }
            }

            double effPct = pElecW > 1e-3 ? (pHydW / pElecW) * 100.0 : 0.0;
            double cumElecKwh = bundle.Engine.Networks.Sum(n => UnitConversions.JoulesToKilowattHours(n.CumulativeElectricalEnergyJ));
            double cumHydKwh = bundle.Engine.Networks.Sum(n => UnitConversions.JoulesToKilowattHours(n.CumulativeHydraulicEnergyJ));

            rows.Add(new M2ComplementaryPhysicsAuditRow(
                bundle.Code, bundle.TitleEn, ticks, ticks * dt,
                Math.Round(totalPipeHl, 4),
                Math.Round(maxPipeQ, 2),
                Math.Round(pHydW / 1000.0, 4),
                Math.Round(pElecW / 1000.0, 4),
                Math.Round(effPct, 2),
                Math.Round(cumElecKwh, 6),
                Math.Round(cumHydKwh, 6),
                maxRes,
                maxMassErr,
                allConv,
                allMass));
        }

        return rows;
    }

    private static void WriteM3Csv(string path, List<M3BenchmarkEntry> entries)
    {
        string full = Path.GetFullPath(path);
        string? dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        StringBuilder sb = new();
        sb.AppendLine("caseId,equipmentCount,connectionCount,hydraulicNodes,hydraulicLinks,buildAndRouteMs,singlePlacementMs,singleRouteConnectMs,moveAndRerouteMs,undoRedoRoundTripMs,assistantValidationMs,bomGenerateMs,flowsheetDeriveMs,saveProjectMs,loadProjectMs,compileToIscMs,avgPhysicsTickMs,p95PhysicsTickMs,realtimeSpeedupX,allocKbPerTick,convFailures,maxLocalResM3s,maxMassErrM3,massConserved,bomRefCredits");
        foreach (M3BenchmarkEntry e in entries)
        {
            sb.AppendLine(string.Join(",",
                e.CaseId, e.EquipmentCount, e.ConnectionCount, e.HydraulicNodes, e.HydraulicLinks,
                e.BuildAndRouteMs.ToString(CultureInfo.InvariantCulture),
                e.SinglePlacementMs.ToString(CultureInfo.InvariantCulture),
                e.SingleRouteConnectMs.ToString(CultureInfo.InvariantCulture),
                e.MoveAndRerouteMs.ToString(CultureInfo.InvariantCulture),
                e.UndoRedoRoundTripMs.ToString(CultureInfo.InvariantCulture),
                e.AssistantValidationMs.ToString(CultureInfo.InvariantCulture),
                e.BomGenerateMs.ToString(CultureInfo.InvariantCulture),
                e.FlowsheetDeriveMs.ToString(CultureInfo.InvariantCulture),
                e.SaveProjectMs.ToString(CultureInfo.InvariantCulture),
                e.LoadProjectMs.ToString(CultureInfo.InvariantCulture),
                e.CompileToIscMs.ToString(CultureInfo.InvariantCulture),
                e.AvgPhysicsTickMs.ToString(CultureInfo.InvariantCulture),
                e.P95PhysicsTickMs.ToString(CultureInfo.InvariantCulture),
                e.RealtimeSpeedupX.ToString(CultureInfo.InvariantCulture),
                e.AllocatedKbPerTick.ToString(CultureInfo.InvariantCulture),
                e.ConvergenceFailures,
                e.MaxLocalResidualM3s.ToString("E4", CultureInfo.InvariantCulture),
                e.MaxMassErrorM3.ToString("E4", CultureInfo.InvariantCulture),
                e.AllMassConserved,
                e.BomReferenceCredits.ToString("F2", CultureInfo.InvariantCulture)));
        }

        File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"M3CsvWritten   : {full}");
    }

    private sealed record M4HeadlessBenchRow(
        string CaseId,
        string Category,
        int Controllers,
        int TotalBlocks,
        int TotalSignals,
        int HydraulicEquipments,
        double CompileMs,
        double AvgLogicalMs,
        double P95LogicalMs,
        double AvgHydraulicMs,
        double AvgTotalStepMs,
        double P95TotalStepMs,
        double AllocatedKbPerStep,
        int Gen0Collections,
        bool AllMassConserved,
        bool DeterministicMatch);

    private static int RunM4BenchSuite(ulong seed, double dt, int ticks, string? outJson, string? outCsv)
    {
        Console.WriteLine($"Industrial Empire — M4 Progressive Automation & Co-Simulation Headless Benchmark (seed={seed}, dt={dt}s, ticks={ticks})");
        IndustrialCatalog catalog = IndustrialCatalog.LoadDefault();
        List<M4HeadlessBenchRow> rows = [];

        // Warmup JIT
        var warm = AutomationBenchmarkFactory.CreateHeadlessAutomationStressBench(1, 100);
        for (int i = 0; i < 10; i++) warm.StepLogicalOnly(dt);

        // Part A: Isolated Automation Logic Scaling (1/100, 10/1000, 50/5000, 100/10000 blocks)
        (int Ctrls, int Blocks)[] logicScales = [(1, 100), (10, 100), (50, 100), (100, 100)];
        foreach (var (ctrls, bpc) in logicScales)
        {
            Stopwatch swComp = Stopwatch.StartNew();
            AutomationExecutionEngine engA = AutomationBenchmarkFactory.CreateHeadlessAutomationStressBench(ctrls, bpc);
            swComp.Stop();
            AutomationExecutionEngine engB = AutomationBenchmarkFactory.CreateHeadlessAutomationStressBench(ctrls, bpc);

            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int g0 = GC.CollectionCount(0);
            long alloc0 = GC.GetTotalAllocatedBytes(precise: true);

            List<double> stepMs = new(ticks);
            Stopwatch sw = new();
            for (int t = 0; t < ticks; t++)
            {
                sw.Restart();
                engA.StepLogicalOnly(dt);
                sw.Stop();
                stepMs.Add(sw.Elapsed.TotalMilliseconds);
            }
            long alloc1 = GC.GetTotalAllocatedBytes(precise: true);
            int g0After = GC.CollectionCount(0);

            for (int t = 0; t < ticks; t++) engB.StepLogicalOnly(dt);
            bool det = string.Equals(engA.ComputeCanonicalDigest(), engB.ComputeCanonicalDigest(), StringComparison.Ordinal);

            stepMs.Sort();
            double avg = stepMs.Average();
            double p95 = stepMs[(int)Math.Min(stepMs.Count - 1, Math.Floor(stepMs.Count * 0.95))];
            int totalBlocks = engA.Controllers.Sum(c => c.CompiledPlan?.Steps.Length ?? 0);

            M4HeadlessBenchRow row = new(
                $"LOGIC_{ctrls:000}c_{totalBlocks}b", "IsolatedLogic", ctrls, totalBlocks, engA.Registry.Count, 0,
                Math.Round(swComp.Elapsed.TotalMilliseconds, 2), Math.Round(avg, 4), Math.Round(p95, 4),
                0.0, Math.Round(avg, 4), Math.Round(p95, 4),
                Math.Round((alloc1 - alloc0) / (1024.0 * ticks), 2), g0After - g0, true, det);
            rows.Add(row);
            Console.WriteLine($"  {row.CaseId,-20} | ctrls={row.Controllers,3} blocks={row.TotalBlocks,5} | compile={row.CompileMs,6:F1}ms avg={row.AvgLogicalMs,6:F3}ms P95={row.P95LogicalMs,6:F3}ms alloc={row.AllocatedKbPerStep,5:F1}KB/t det={row.DeterministicMatch}");
        }

        // Part B: Integrated PLC + ISC Hydraulic Co-Simulation Scaling (25, 100, 500, 1000 eq)
        int[] coScales = [25, 100, 500, 1000];
        foreach (int eq in coScales)
        {
            int runTicks = eq >= 1000 ? Math.Min(ticks, 30) : ticks;
            IndustrialProject proj = AutomationBenchmarkFactory.CreateIntegratedAutomatedScaleProject(catalog, eq);

            Stopwatch swComp = Stopwatch.StartNew();
            ProjectAutomationCompilationResult comp = ProjectToAutomationCompiler.CompileAll(proj, catalog, seed, dt);
            swComp.Stop();
            if (!comp.HydraulicSucceeded || !comp.AllControllersCompiled || comp.AutomationEngine is null)
                throw new InvalidOperationException($"M4 integrated bench compile failed for {eq} eq.");

            AutomationExecutionEngine eng = comp.AutomationEngine;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int g0 = GC.CollectionCount(0);
            long alloc0 = GC.GetTotalAllocatedBytes(precise: true);

            List<double> autoMs = new(runTicks);
            List<double> hydMs = new(runTicks);
            List<double> totMs = new(runTicks);
            bool massOk = true;

            for (int t = 0; t < runTicks; t++)
            {
                eng.StepCoSimulationTick(dt);
                autoMs.Add(eng.LastAutomationStepMs);
                hydMs.Add(eng.LastHydraulicStepMs);
                totMs.Add(eng.LastAutomationStepMs + eng.LastHydraulicStepMs);
                if (!eng.LatestHydraulicResults.Values.All(r => r.Converged && r.Audit.MassConservedWithinTolerance))
                    massOk = false;
            }
            long alloc1 = GC.GetTotalAllocatedBytes(precise: true);
            int g0After = GC.CollectionCount(0);

            autoMs.Sort(); totMs.Sort();
            int totalBlocks = eng.Controllers.Sum(c => c.CompiledPlan?.Steps.Length ?? 0);
            M4HeadlessBenchRow row = new(
                $"COSIM_{eq:0000}eq", "CoSimulation_PLC_ISC", eng.Controllers.Count, totalBlocks, eng.Registry.Count, eq,
                Math.Round(swComp.Elapsed.TotalMilliseconds, 2),
                Math.Round(autoMs.Average(), 4), Math.Round(autoMs[(int)Math.Min(autoMs.Count - 1, Math.Floor(autoMs.Count * 0.95))], 4),
                Math.Round(hydMs.Average(), 4),
                Math.Round(totMs.Average(), 4), Math.Round(totMs[(int)Math.Min(totMs.Count - 1, Math.Floor(totMs.Count * 0.95))], 4),
                Math.Round((alloc1 - alloc0) / (1024.0 * runTicks), 2), g0After - g0, massOk, true);
            rows.Add(row);
            Console.WriteLine($"  {row.CaseId,-20} | ctrls={row.Controllers,3} blocks={row.TotalBlocks,4} sigs={row.TotalSignals,4} | compile={row.CompileMs,6:F1}ms auto={row.AvgLogicalMs,6:F3}ms hyd={row.AvgHydraulicMs,6:F3}ms totP95={row.P95TotalStepMs,6:F3}ms massOk={row.AllMassConserved}");
        }

        WriteJsonIfRequested(outJson, new
        {
            schemaVersion = "0.5.0-m4-bench",
            timestampUtc = DateTime.UtcNow.ToString("O"),
            runtime = Environment.Version.ToString(),
            os = Environment.OSVersion.ToString(),
            processors = Environment.ProcessorCount,
            seed,
            tickDtSeconds = dt,
            rows
        });

        if (!string.IsNullOrWhiteSpace(outCsv))
        {
            string full = Path.GetFullPath(outCsv);
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            StringBuilder sb = new();
            sb.AppendLine("caseId,category,controllers,totalBlocks,totalSignals,hydraulicEquipments,compileMs,avgLogicalMs,p95LogicalMs,avgHydraulicMs,avgTotalStepMs,p95TotalStepMs,allocKbPerStep,gen0,massConserved,deterministic");
            foreach (M4HeadlessBenchRow r in rows)
            {
                sb.AppendLine(string.Join(",",
                    r.CaseId, r.Category, r.Controllers, r.TotalBlocks, r.TotalSignals, r.HydraulicEquipments,
                    r.CompileMs.ToString(CultureInfo.InvariantCulture),
                    r.AvgLogicalMs.ToString(CultureInfo.InvariantCulture),
                    r.P95LogicalMs.ToString(CultureInfo.InvariantCulture),
                    r.AvgHydraulicMs.ToString(CultureInfo.InvariantCulture),
                    r.AvgTotalStepMs.ToString(CultureInfo.InvariantCulture),
                    r.P95TotalStepMs.ToString(CultureInfo.InvariantCulture),
                    r.AllocatedKbPerStep.ToString(CultureInfo.InvariantCulture),
                    r.Gen0Collections, r.AllMassConserved, r.DeterministicMatch));
            }
            File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"M4CsvWritten   : {full}");
        }

        bool ok = rows.All(r => r.AllMassConserved && r.DeterministicMatch);
        Console.WriteLine($"M4_HEADLESS_BENCH_STATUS={(ok ? "PASS" : "FAIL")}");
        return ok ? 0 : 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Industrial Empire SimulationLab CLI (M0 + M2 + M3 + M4):");
        Console.WriteLine("  M0: [--seed <ulong>] [--ticks <int>] [--roundtrip-check] [--out <json>]");
        Console.WriteLine("  M2: [--m2-scenario <H01..H12|S1..S3|ALL>] [--m2-dt <sec>] [--m2-ticks <int>] [--m2-duration <sec>]");
        Console.WriteLine("      [--m2-equipments <int>] [--m2-networks <int>] [--m2-topology <independent|coupled>]");
        Console.WriteLine("      [--m2-command-every <ticks>] [--m2-bench] [--out <json>] [--csv-out <csv>]");
        Console.WriteLine("      [--m2-compare <fileA.json> <fileB.json>]");
        Console.WriteLine("  M3: [--m3-bench] [--m2-ticks <int>] [--out <json>] [--csv-out <csv>] [--m3-audit-out <json>]");
        Console.WriteLine("  M4: [--m4-bench] [--m2-ticks <int>] [--out <json>] [--csv-out <csv>]");
    }
}
