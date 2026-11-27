using IndustrialEmpire.Application;
using IndustrialEmpire.Core;
using Xunit;

namespace IndustrialEmpire.Integration.Tests;

public sealed class ApplicationIntegrationTests
{
    [Fact]
    public void WorkspaceService_CommandValidationAndQueryConsistency()
    {
        SimulationWorkspaceService workspace = SimulationWorkspaceService.CreateDefaultM0Workspace(20261127UL);

        CommandResult badStep = workspace.Execute(new StepSimulationCommand(0));
        Assert.False(badStep.Succeeded);
        Assert.Equal("INVALID_TICK_COUNT", badStep.ErrorCode);

        CommandResult badMode = workspace.Execute(new SetAssetModeCommand("m0.asset.valve_probe_01", AssetOperatingMode.Running, ""));
        Assert.False(badMode.Succeeded);
        Assert.Equal("MISSING_REASON", badMode.ErrorCode);

        CommandResult okMode = workspace.Execute(new SetAssetModeCommand("m0.asset.valve_probe_01", AssetOperatingMode.Running, "M0 test activation"));
        Assert.True(okMode.Succeeded);

        CommandResult okStep = workspace.Execute(new StepSimulationCommand(30));
        Assert.True(okStep.Succeeded);

        SimulationSummaryDto summary = workspace.GetSummary();
        Assert.Equal(30, summary.Tick);
        Assert.True(summary.InvariantsValid);
        Assert.Equal(2, summary.Assets.Count);
        Assert.All(summary.Assets, a => Assert.Equal("Running", a.Mode));
    }

    [Fact]
    public void ExperimentalJsonStore_RoundTripPreservesDigestAndRotatesBackup()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ie-m0-it-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string snapshotPath = Path.Combine(tempDir, "m0_fixture_snapshot.json");

        try
        {
            ExperimentalJsonStateStore store = new();
            SimulationWorkspaceService workspace = SimulationWorkspaceService.CreateDefaultM0Workspace(20261127UL);

            workspace.Execute(new StepSimulationCommand(40));
            workspace.SaveToStore(store, snapshotPath);
            Assert.True(File.Exists(snapshotPath));

            // Second save must create backup file atomically.
            workspace.Execute(new StepSimulationCommand(20));
            SimulationSummaryDto expectedSummary = workspace.GetSummary();
            workspace.SaveToStore(store, snapshotPath);
            Assert.True(File.Exists(snapshotPath + ".bak"));

            SimulationWorkspaceService reloaded = SimulationWorkspaceService.CreateDefaultM0Workspace(1UL);
            reloaded.LoadFromStore(store, snapshotPath);
            SimulationSummaryDto actualSummary = reloaded.GetSummary();

            Assert.Equal(expectedSummary.CanonicalDigest, actualSummary.CanonicalDigest);
            Assert.Equal(expectedSummary.Tick, actualSummary.Tick);
            Assert.Equal(expectedSummary.WorkingCapitalFixture, actualSummary.WorkingCapitalFixture);

            // Both instances continue identically after reload.
            workspace.Execute(new StepSimulationCommand(15));
            reloaded.Execute(new StepSimulationCommand(15));
            Assert.Equal(workspace.GetSummary().CanonicalDigest, reloaded.GetSummary().CanonicalDigest);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
