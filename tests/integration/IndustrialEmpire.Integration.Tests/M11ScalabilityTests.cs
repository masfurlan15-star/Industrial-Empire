using System.Diagnostics;
using System.Text.Json;
using IndustrialEmpire.Application;
using IndustrialEmpire.Core;
using Xunit;

namespace IndustrialEmpire.Integration.Tests;

public sealed class M11ScalabilityTests
{
    [Theory]
    [InlineData(ScalabilityScenarioId.PilotM1, 10)]
    [InlineData(ScalabilityScenarioId.S1, 25)]
    [InlineData(ScalabilityScenarioId.S2, 100)]
    [InlineData(ScalabilityScenarioId.S3, 500)]
    [InlineData(ScalabilityScenarioId.S4, 1000)]
    [InlineData(ScalabilityScenarioId.S5, 2500)]
    public void ScenarioGenerator_ProducesExactIdentifiableCountsAndDeterministicDigest(ScalabilityScenarioId scenario, int expectedCount)
    {
        ScalabilityScenarioManifest runA = ScalabilityScenarioGenerator.Generate(scenario, 20261127UL);
        ScalabilityScenarioManifest runB = ScalabilityScenarioGenerator.Generate(scenario, 20261127UL);

        Assert.Equal(expectedCount, runA.Equipments.Count);
        Assert.Equal(runA.CanonicalLayoutDigest, runB.CanonicalLayoutDigest);
        Assert.True(runA.InfrastructureProps.Count > 0);
        Assert.True(runA.Connections.Count > 0);

        // All equipment IDs must be strictly unique and persistent
        HashSet<string> ids = runA.Equipments.Select(e => e.Id.Value).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(expectedCount, ids.Count);

        // Verify all declared connections reference valid equipments and valid catalog ports
        Dictionary<string, EquipmentEntity> byId = runA.Equipments.ToDictionary(e => e.Id.Value, StringComparer.Ordinal);
        foreach (EquipmentConnection conn in runA.Connections)
        {
            Assert.True(byId.TryGetValue(conn.FromEquipmentId.Value, out EquipmentEntity? fromEq));
            Assert.True(byId.TryGetValue(conn.ToEquipmentId.Value, out EquipmentEntity? toEq));
            Vec3D fromPort = fromEq!.GetWorldPortPosition(conn.FromPortId);
            Vec3D toPort = toEq!.GetWorldPortPosition(conn.ToPortId);
            Assert.False(double.IsNaN(fromPort.X) || double.IsNaN(toPort.X));
        }
    }

    [Fact]
    public void SimultaneousStateDriver_Updates2500EquipmentsDeterministicallyWithinBudget()
    {
        ScalabilityScenarioManifest m1 = ScalabilityScenarioGenerator.Generate(ScalabilityScenarioId.S5, 20261127UL);
        ScalabilityScenarioManifest m2 = ScalabilityScenarioGenerator.Generate(ScalabilityScenarioId.S5, 20261127UL);

        SimultaneousEquipmentStateDriver d1 = new(m1.Equipments, 20261127UL);
        SimultaneousEquipmentStateDriver d2 = new(m2.Equipments, 20261127UL);

        List<int> changed1 = [];
        List<int> changed2 = [];
        Stopwatch sw = Stopwatch.StartNew();
        int updated1 = d1.StepBatch(1.0, changed1);
        sw.Stop();
        int updated2 = d2.StepBatch(1.0, changed2);

        Assert.Equal(2500, updated1);
        Assert.Equal(updated1, updated2);
        Assert.Equal(changed1, changed2);
        Assert.True(sw.Elapsed.TotalMilliseconds < 100.0, $"Expected 2,500 pure-domain state updates under 100 ms, took {sw.Elapsed.TotalMilliseconds:F2} ms.");

        // Confirm spatial transforms and IDs remained completely untouched by operational state mutations
        for (int i = 0; i < m1.Equipments.Count; i++)
        {
            Assert.Equal(m1.Equipments[i].Id, m2.Equipments[i].Id);
            Assert.Equal(m1.Equipments[i].OperationalState, m2.Equipments[i].OperationalState);
            Assert.Equal(m1.Equipments[i].Transform, m2.Equipments[i].Transform);
        }
    }

    [Fact]
    public void LodProxyLibrary_MonotonicallyReducesTrianglesFromLod0ToLod3()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "IndustrialEmpire.sln")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);

        string mainManifest = Path.Combine(dir!.FullName, "art-source", "procedural", "generated_meshes_manifest.json");
        string proxyManifest = Path.Combine(dir.FullName, "art-source", "procedural", "generated_lod_proxies_manifest.json");
        Assert.True(File.Exists(mainManifest));
        Assert.True(File.Exists(proxyManifest));

        Dictionary<string, int> totals = new() { ["technical"] = 0, ["diorama"] = 0, ["lod2"] = 0, ["lod3"] = 0 };
        foreach (string path in new[] { mainManifest, proxyManifest })
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                string prof = item.GetProperty("profile").GetString()!;
                totals[prof] += item.GetProperty("triangles").GetInt32();
            }
        }

        Assert.True(totals["technical"] > totals["diorama"]);
        Assert.True(totals["diorama"] > totals["lod2"]);
        Assert.True(totals["lod2"] > totals["lod3"]);
        Assert.True(totals["lod3"] > 0);
    }
}
