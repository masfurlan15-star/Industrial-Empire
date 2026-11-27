using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IndustrialEmpire.Core;

namespace IndustrialEmpire.Application;

/// <summary>
/// EXPERIMENTAL M0 snapshot serializer using JSON with atomic temporary-file write and backup rotation.
/// NOTE: Final persistence backend (SQLite vs JSON vs hybrid) is intentionally NOT decided in M0
/// and requires empirical comparison in a later ADR (see TECHNICAL_ARCHITECTURE.md and DECISION_REGISTER.md).
/// </summary>
public sealed class ExperimentalJsonStateStore : IStateSnapshotStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FormatIdentifier => "json-m0-experimental";

    public void Save(string targetPath, SimulationSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ArgumentException("Target path cannot be empty.", nameof(targetPath));
        }

        ArgumentNullException.ThrowIfNull(snapshot);

        string fullPath = Path.GetFullPath(targetPath);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        string backupPath = $"{fullPath}.bak";
        string json = JsonSerializer.Serialize(snapshot, SerializerOptions);

        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        if (File.Exists(fullPath))
        {
            File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(tempPath, fullPath);
        }
    }

    public SimulationSnapshot Load(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Source path cannot be empty.", nameof(sourcePath));
        }

        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        SimulationSnapshot? snapshot = JsonSerializer.Deserialize<SimulationSnapshot>(json, SerializerOptions);
        if (snapshot is null)
        {
            throw new InvalidDataException($"Snapshot file '{sourcePath}' deserialized to null.");
        }

        return snapshot;
    }
}
