using System.Text.Json;
using Xunit;

namespace IndustrialEmpire.Integration.Tests;

public sealed class M1AssetPipelineTests
{
    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "IndustrialEmpire.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate IndustrialEmpire.sln repository root.");
    }

    [Fact]
    public void AssetRegistry_EnforcesM1PilotGateAndAllRegisteredRuntimeFilesExist()
    {
        string repoRoot = FindRepoRoot();
        string registryPath = Path.Combine(repoRoot, "assets", "ASSET_REGISTRY.json");
        Assert.True(File.Exists(registryPath), "assets/ASSET_REGISTRY.json must exist.");

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(registryPath));
        JsonElement root = doc.RootElement;

        bool pilotApproved = root.GetProperty("m1_human_pilot_approved").GetBoolean();
        if (pilotApproved)
        {
            // When human approval is granted (DEC-015), a verifiable formal approval record must exist on disk.
            Assert.True(root.TryGetProperty("human_approval_record", out JsonElement approvalRec),
                "Approved registry must reference a formal human_approval_record path.");
            string approvalRel = approvalRec.GetString() ?? "";
            Assert.False(string.IsNullOrWhiteSpace(approvalRel));
            string fullApprovalPath = Path.Combine(repoRoot, approvalRel.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(fullApprovalPath), $"Human approval record missing on disk: {approvalRel}");
        }

        JsonElement assets = root.GetProperty("assets");
        Assert.True(assets.GetArrayLength() >= 40, "Expected at least 40 M1+ assets (CC0 textures + procedural textures + GLBs).");

        foreach (JsonElement item in assets.EnumerateArray())
        {
            string id = item.GetProperty("asset_id").GetString() ?? "";
            string status = item.GetProperty("review_status").GetString() ?? "";
            string runtimeRel = item.GetProperty("runtime_path").GetString() ?? "";
            string sourceHash = item.GetProperty("source_hash").GetString() ?? "";
            bool commercialOk = item.GetProperty("commercial_use_verified").GetBoolean();

            if (!pilotApproved)
            {
                Assert.NotEqual("approved", status); // Cannot approve before human sign-off
            }
            else if (status == "approved")
            {
                Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("reviewer").GetString()),
                    $"Approved asset '{id}' must record human reviewer.");
                Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("review_date").GetString()),
                    $"Approved asset '{id}' must record review_date.");
            }

            Assert.NotEqual("rejected", status);
            Assert.True(commercialOk, $"Asset '{id}' must have commercial_use_verified=true.");
            Assert.StartsWith("sha256:", sourceHash);

            string fullRuntime = Path.Combine(repoRoot, runtimeRel.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(fullRuntime), $"Registered runtime asset missing on disk: {runtimeRel}");
        }
    }

    [Fact]
    public void ProceduralMeshKit_BothProfilesShareAllModularAssetsAndDioramaReducesTriangles()
    {
        string repoRoot = FindRepoRoot();
        string manifestPath = Path.Combine(repoRoot, "art-source", "procedural", "generated_meshes_manifest.json");
        Assert.True(File.Exists(manifestPath), "generated_meshes_manifest.json must exist.");

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        Dictionary<string, int> techTris = new();
        Dictionary<string, int> dioramaTris = new();

        foreach (JsonElement item in doc.RootElement.EnumerateArray())
        {
            string profile = item.GetProperty("profile").GetString() ?? "";
            string name = item.GetProperty("name").GetString() ?? "";
            int tris = item.GetProperty("triangles").GetInt32();
            Assert.True(tris > 0, $"Mesh '{profile}/{name}' must have positive triangle count.");

            if (profile == "technical") techTris[name] = tris;
            else if (profile == "diorama") dioramaTris[name] = tris;
        }

        Assert.Equal(18, techTris.Count);
        Assert.Equal(techTris.Keys.OrderBy(k => k), dioramaTris.Keys.OrderBy(k => k));

        int totalTech = techTris.Values.Sum();
        int totalDiorama = dioramaTris.Values.Sum();
        Assert.True(
            totalDiorama < totalTech,
            $"Expected Stylized Diorama geometry ({totalDiorama} tris) to be lighter than Technical Realism ({totalTech} tris).");
    }
}
