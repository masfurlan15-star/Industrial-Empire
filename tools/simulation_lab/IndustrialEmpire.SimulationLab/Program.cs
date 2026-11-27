using System.Globalization;
using System.Text.Json;
using IndustrialEmpire.Application;
using IndustrialEmpire.Core;

namespace IndustrialEmpire.SimulationLab;

public static class Program
{
    public static int Main(string[] args)
    {
        ulong seed = M0FixtureFactory.DefaultSeed;
        int ticks = 120;
        bool runRoundTrip = false;
        string? outputJsonPath = null;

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

                    // Verify continued deterministic execution after reload matches un-reloaded continuation.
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
                    if (File.Exists(tempSnapshot))
                    {
                        File.Delete(tempSnapshot);
                    }

                    string bak = tempSnapshot + ".bak";
                    if (File.Exists(bak))
                    {
                        File.Delete(bak);
                    }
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

            if (!string.IsNullOrWhiteSpace(outputJsonPath))
            {
                string fullOut = Path.GetFullPath(outputJsonPath);
                string? dir = Path.GetDirectoryName(fullOut);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string serialized = JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(fullOut, serialized);
                Console.WriteLine($"SummaryWritten : {fullOut}");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SimulationLab fatal error: {ex.Message}");
            return 1;
        }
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

    private static void PrintUsage()
    {
        Console.WriteLine("Usage: IndustrialEmpire.SimulationLab [--seed <ulong>] [--ticks <int>] [--roundtrip-check] [--out <path>]");
    }
}
