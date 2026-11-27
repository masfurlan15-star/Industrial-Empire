using System.Reflection;
using IndustrialEmpire.Core;
using Xunit;

namespace IndustrialEmpire.Core.Tests;

public sealed class SimulationCoreTests
{
    [Fact]
    public void CoreAssembly_MustNotReferenceGodotOrDatabasePackages()
    {
        Assembly coreAssembly = typeof(SimulationSession).Assembly;
        AssemblyName[] references = coreAssembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, r => r.Name is not null && r.Name.Contains("Godot", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.Name is not null && r.Name.Contains("Sqlite", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.Name is not null && r.Name.Contains("Windows", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FixedSeed_TwoIndependentSessionsProduceIdenticalCanonicalDigest()
    {
        const ulong seed = 987654321UL;
        SimulationSession a = BuildSession(seed);
        SimulationSession b = BuildSession(seed);

        a.StepTicks(250);
        b.StepTicks(250);

        Assert.Equal(a.ComputeCanonicalDigest(), b.ComputeCanonicalDigest());
        Assert.Equal(250, a.Clock.Tick);
        Assert.True(a.ValidateInvariants().IsValid);
    }

    [Fact]
    public void DifferentSeeds_ProduceDifferentCanonicalDigests()
    {
        SimulationSession a = BuildSession(1001UL);
        SimulationSession b = BuildSession(1002UL);

        a.StepTicks(60);
        b.StepTicks(60);

        Assert.NotEqual(a.ComputeCanonicalDigest(), b.ComputeCanonicalDigest());
    }

    [Fact]
    public void AssetWearLimit_TransitionsToFaultedAndBlocksRestart()
    {
        SimulationSession session = BuildSession(42UL);

        // Wear increases 0.0005 per running tick -> reaches 1.0 at tick 2000.
        session.StepTicks(2005);

        IndustrialAssetFixture pump = Assert.Single(session.Assets, a => a.Id.Value == "test.pump.01");
        Assert.Equal(AssetOperatingMode.Faulted, pump.Mode);
        Assert.Equal(1.0, pump.WearFraction, precision: 12);
        Assert.Equal(2000, pump.RunningTicks);
        Assert.True(session.ValidateInvariants().IsValid);

        bool restarted = session.TrySetAssetMode("test.pump.01", AssetOperatingMode.Running, "Attempt restart", out string? error);
        Assert.False(restarted);
        Assert.NotNull(error);
    }

    [Fact]
    public void SnapshotRestore_PreservesStateAndContinuedDeterministicSequence()
    {
        SimulationSession original = BuildSession(20261127UL);
        original.StepTicks(75);
        SimulationSnapshot snapshot = original.CreateSnapshot();

        SimulationSession restored = SimulationSession.RestoreFromSnapshot(snapshot);
        Assert.Equal(original.ComputeCanonicalDigest(), restored.ComputeCanonicalDigest());

        original.StepTicks(50);
        restored.StepTicks(50);
        Assert.Equal(original.ComputeCanonicalDigest(), restored.ComputeCanonicalDigest());
    }

    [Fact]
    public void SnapshotRestore_RejectsInvalidInvariants()
    {
        SimulationSession session = BuildSession(7UL);
        SimulationSnapshot valid = session.CreateSnapshot();
        AssetSnapshotRecord invalidAsset = valid.Assets[0] with { WearFraction = 1.5 };
        SimulationSnapshot corrupted = valid with { Assets = [invalidAsset] };

        Assert.Throws<InvalidOperationException>(() => SimulationSession.RestoreFromSnapshot(corrupted));
    }

    [Fact]
    public void StableId_RejectsEmptyOrWhitespace()
    {
        Assert.Throws<ArgumentException>(() => new StableId(""));
        Assert.Throws<ArgumentException>(() => new StableId("   "));
    }

    private static SimulationSession BuildSession(ulong seed)
    {
        SimulationSession session = new("UnitTestFixture", seed, tickDurationSeconds: 1.0, workingCapitalFixture: 50_000m);
        session.RegisterAsset(new IndustrialAssetFixture(
            new StableId("test.pump.01"),
            new StableId("cat.test.pump"),
            "Test Pump 01",
            AssetOperatingMode.Running,
            nominalFlowM3PerHour: 100.0));
        return session;
    }
}
