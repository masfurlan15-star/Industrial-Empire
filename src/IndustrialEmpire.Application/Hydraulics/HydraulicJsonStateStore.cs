using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Application.Hydraulics;

/// <summary>
/// Envelope supporting versioned experimental JSON snapshots across M0 (0.1.0-m0-experimental)
/// and M2 (0.2.0-m2-experimental) with atomic temp-file writes and .bak backup rotation.
/// SQLite remains intentionally deferred until a dedicated persistence ADR is justified.
/// </summary>
public sealed record CompatibleSnapshotEnvelope(
    string DetectedSchemaVersion,
    bool IsLegacyM0Snapshot,
    SimulationSnapshot? LegacyM0Snapshot,
    HydraulicEngineSnapshot? HydraulicM2Snapshot);

public sealed class HydraulicJsonStateStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FormatIdentifier => "json-m2-experimental";

    public void SaveHydraulic(string targetPath, HydraulicEngineSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ArgumentException("Target path cannot be empty.", nameof(targetPath));
        }

        ArgumentNullException.ThrowIfNull(snapshot);

        string fullPath = Path.GetFullPath(targetPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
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

    public HydraulicEngineSnapshot LoadHydraulic(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Source path cannot be empty.", nameof(sourcePath));
        }

        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        HydraulicEngineSnapshot? snap = JsonSerializer.Deserialize<HydraulicEngineSnapshot>(json, SerializerOptions);
        if (snap is null || string.IsNullOrWhiteSpace(snap.SchemaVersion))
        {
            throw new InvalidDataException($"Hydraulic snapshot '{sourcePath}' is invalid or missing schemaVersion.");
        }

        if (!string.Equals(snap.SchemaVersion, HydraulicSimulationEngine.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Snapshot schema '{snap.SchemaVersion}' is not '{HydraulicSimulationEngine.CurrentSchemaVersion}'. Use LoadAnyCompatible() for M0 legacy snapshots.");
        }

        return snap;
    }

    /// <summary>
    /// Reads either an M2 hydraulic snapshot (0.2.0-m2-experimental) or a legacy M0 snapshot
    /// (0.1.0-m0-experimental), proving verified backward compatibility with prior saves.
    /// </summary>
    public CompatibleSnapshotEnvelope LoadAnyCompatible(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Source path cannot be empty.", nameof(sourcePath));
        }

        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        using JsonDocument doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("schemaVersion", out JsonElement schemaEl))
        {
            throw new InvalidDataException($"Snapshot '{sourcePath}' does not contain 'schemaVersion'.");
        }

        string schema = schemaEl.GetString() ?? "";
        if (string.Equals(schema, SimulationSession.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            SimulationSnapshot m0 = JsonSerializer.Deserialize<SimulationSnapshot>(json, SerializerOptions)
                ?? throw new InvalidDataException("Failed to deserialize legacy M0 snapshot.");
            return new CompatibleSnapshotEnvelope(schema, true, m0, null);
        }

        if (string.Equals(schema, HydraulicSimulationEngine.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            HydraulicEngineSnapshot m2 = JsonSerializer.Deserialize<HydraulicEngineSnapshot>(json, SerializerOptions)
                ?? throw new InvalidDataException("Failed to deserialize M2 hydraulic snapshot.");
            return new CompatibleSnapshotEnvelope(schema, false, null, m2);
        }

        throw new InvalidOperationException($"Unsupported snapshot schema version '{schema}'.");
    }
}
