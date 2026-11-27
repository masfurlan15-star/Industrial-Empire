using System.Globalization;
using IndustrialEmpire.Core;

namespace IndustrialEmpire.Core.Automation;

/// <summary>
/// Explicitly typed industrial signal values supported by the M4 Automation Core.
/// Entertainment simulation only — not certified IEC 61131-3 or real industrial safety PLC compliance.
/// </summary>
public enum SignalDataType
{
    Bool = 0,
    Int = 1,
    Real = 2
}

public enum SignalCategory
{
    DigitalInput = 0,
    DigitalOutput = 1,
    AnalogInput = 2,
    AnalogOutput = 3,
    InternalVariable = 4,
    Setpoint = 5,
    Constant = 6
}

public enum SignalQuality
{
    Good = 0,
    Uncertain = 1,
    BadSensorFault = 2,
    BadDisconnected = 3,
    BadOverflow = 4,
    ForcedTest = 5
}

public enum PlcRunState
{
    Stop = 0,
    Run = 1,
    Fault = 2
}

public enum ControlOperationMode
{
    Auto = 0,
    Manual = 1
}

public enum OutputStopPolicy
{
    SafeFallback = 0,
    HoldLast = 1
}

/// <summary>
/// Allocation-free typed value carrier for deterministic PLC execution without boxing.
/// Rejects non-finite real values explicitly by tagging SignalQuality.BadOverflow.
/// </summary>
public readonly record struct SignalValue(
    SignalDataType DataType,
    bool BoolValue,
    long IntValue,
    double RealValue,
    SignalQuality Quality)
{
    public bool IsGoodOrForced => Quality is SignalQuality.Good or SignalQuality.ForcedTest;

    public static SignalValue FromBool(bool v, SignalQuality q = SignalQuality.Good) =>
        new(SignalDataType.Bool, v, v ? 1L : 0L, v ? 1.0 : 0.0, q);

    public static SignalValue FromInt(long v, SignalQuality q = SignalQuality.Good) =>
        new(SignalDataType.Int, v != 0L, v, v, q);

    public static SignalValue FromReal(double v, SignalQuality q = SignalQuality.Good)
    {
        if (!double.IsFinite(v))
        {
            return new(SignalDataType.Real, false, 0L, 0.0, SignalQuality.BadOverflow);
        }
        return new(SignalDataType.Real, Math.Abs(v) > 1e-12, (long)Math.Clamp(Math.Round(v), long.MinValue / 2, long.MaxValue / 2), v, q);
    }

    public static SignalValue DefaultFor(SignalDataType type, SignalQuality q = SignalQuality.Good) => type switch
    {
        SignalDataType.Bool => FromBool(false, q),
        SignalDataType.Int => FromInt(0, q),
        _ => FromReal(0.0, q)
    };

    public SignalValue WithQuality(SignalQuality q) => this with { Quality = q };

    public string FormatShort(string unit = "")
    {
        string qTag = Quality == SignalQuality.Good ? "" : $" [{Quality}]";
        string val = DataType switch
        {
            SignalDataType.Bool => BoolValue ? "TRUE" : "FALSE",
            SignalDataType.Int => IntValue.ToString(CultureInfo.InvariantCulture),
            _ => RealValue.ToString("F2", CultureInfo.InvariantCulture)
        };
        return string.IsNullOrWhiteSpace(unit) ? $"{val}{qTag}" : $"{val} {unit}{qTag}";
    }
}

/// <summary>
/// Parameterized virtual PLC hardware specification stored in catalog & project metadata.
/// </summary>
public sealed record VirtualPlcHardwareSpec(
    string ModelCode,
    int DigitalInputCapacity,
    int DigitalOutputCapacity,
    int AnalogInputCapacity,
    int AnalogOutputCapacity,
    double DefaultScanHz,
    double MaxScanHz,
    int MaxBlocks,
    int MaxVariables,
    IReadOnlyList<string> DefaultModules);

/// <summary>
/// Authoritative signal / tag definition registered in the central SignalRegistry.
/// Links cleanly to M3 IndustrialProject equipment StableId and M2 ISC properties.
/// </summary>
public sealed record SignalTagDefinition(
    string TagId,
    string DisplayName,
    SignalDataType DataType,
    SignalCategory Category,
    string EngineeringUnit,
    string? EquipmentId,
    string? PropertyKey,
    SignalValue DefaultValue,
    SignalValue SafeFallbackValue,
    string? OwnerControllerId = null);

/// <summary>
/// Records requested command, arbitration outcome (accepted vs rejected), and effective physical state.
/// </summary>
public sealed record ActuatorArbitrationRecord(
    string TagId,
    string EquipmentId,
    string PropertyKey,
    ControlOperationMode EffectiveMode,
    string SourceActor,
    SignalValue RequestedValue,
    SignalValue AcceptedValue,
    bool WasRejected,
    string? RejectionReason);

/// <summary>
/// Central industrial signal and tag registry with O(1) slot-indexed value storage for zero-allocation hot-path scans.
/// Explicitly separates physical state, commissioning forced overrides, requested commands, and accepted outputs.
/// </summary>
public sealed class SignalRegistry
{
    private readonly List<SignalTagDefinition> _definitions = [];
    private readonly Dictionary<string, int> _indexByTagId = new(StringComparer.Ordinal);
    private SignalValue[] _values = new SignalValue[64];
    private SignalValue[] _physicalValues = new SignalValue[64];
    private bool[] _hasForceOverride = new bool[64];
    private SignalValue[] _forceOverrides = new SignalValue[64];
    private readonly Dictionary<string, ActuatorArbitrationRecord> _lastArbitrationByTag = new(StringComparer.Ordinal);

    public int Count => _definitions.Count;
    public IReadOnlyList<SignalTagDefinition> Definitions => _definitions;
    public IReadOnlyDictionary<string, ActuatorArbitrationRecord> LastArbitrations => _lastArbitrationByTag;

    public int RegisterTag(SignalTagDefinition def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (string.IsNullOrWhiteSpace(def.TagId)) throw new ArgumentException("TagId required.", nameof(def));

        if (_indexByTagId.TryGetValue(def.TagId, out int existingIdx))
        {
            _definitions[existingIdx] = def;
            return existingIdx;
        }

        int idx = _definitions.Count;
        EnsureCapacity(idx + 1);
        _definitions.Add(def);
        _indexByTagId[def.TagId] = idx;
        _values[idx] = def.DefaultValue;
        _physicalValues[idx] = def.DefaultValue;
        _hasForceOverride[idx] = false;
        _forceOverrides[idx] = def.DefaultValue;
        return idx;
    }

    public bool TryGetIndex(string tagId, out int index) => _indexByTagId.TryGetValue(tagId, out index);

    public bool TryGetDefinition(string tagId, out SignalTagDefinition def)
    {
        if (_indexByTagId.TryGetValue(tagId, out int idx))
        {
            def = _definitions[idx];
            return true;
        }
        def = default!;
        return false;
    }

    public SignalValue ReadByIndex(int index) => _hasForceOverride[index] ? _forceOverrides[index] : _values[index];

    public SignalValue Read(string tagId) =>
        _indexByTagId.TryGetValue(tagId, out int idx)
            ? ReadByIndex(idx)
            : SignalValue.FromReal(0.0, SignalQuality.BadDisconnected);

    public SignalValue ReadPhysical(string tagId) =>
        _indexByTagId.TryGetValue(tagId, out int idx)
            ? _physicalValues[idx]
            : SignalValue.FromReal(0.0, SignalQuality.BadDisconnected);

    public void WritePhysicalByIndex(int index, SignalValue value)
    {
        _physicalValues[index] = value;
        _values[index] = value;
    }

    public void WritePhysical(string tagId, SignalValue value)
    {
        if (_indexByTagId.TryGetValue(tagId, out int idx))
        {
            WritePhysicalByIndex(idx, value);
        }
    }

    public void WriteLogicalByIndex(int index, SignalValue value) => _values[index] = value;

    public void WriteLogical(string tagId, SignalValue value)
    {
        if (_indexByTagId.TryGetValue(tagId, out int idx))
        {
            _values[idx] = value;
        }
    }

    /// <summary>
    /// Virtual commissioning signal force (explicitly marked ForcedTest; automatically cleared on exit from commissioning).
    /// </summary>
    public bool SetCommissioningForce(string tagId, SignalValue forcedValue)
    {
        if (!_indexByTagId.TryGetValue(tagId, out int idx)) return false;
        _hasForceOverride[idx] = true;
        _forceOverrides[idx] = forcedValue.WithQuality(SignalQuality.ForcedTest);
        return true;
    }

    public bool ClearCommissioningForce(string tagId)
    {
        if (!_indexByTagId.TryGetValue(tagId, out int idx)) return false;
        _hasForceOverride[idx] = false;
        return true;
    }

    public void ClearAllCommissioningForces()
    {
        Array.Clear(_hasForceOverride, 0, _definitions.Count);
    }

    public bool IsForced(string tagId) => _indexByTagId.TryGetValue(tagId, out int idx) && _hasForceOverride[idx];

    public int ActiveForceCount()
    {
        int count = 0;
        for (int i = 0; i < _definitions.Count; i++)
        {
            if (_hasForceOverride[i]) count++;
        }
        return count;
    }

    public IReadOnlyList<string> GetForcedTagIds()
    {
        List<string> list = [];
        for (int i = 0; i < _definitions.Count; i++)
        {
            if (_hasForceOverride[i]) list.Add(_definitions[i].TagId);
        }
        return list;
    }

    public void RecordArbitration(ActuatorArbitrationRecord record)
    {
        _lastArbitrationByTag[record.TagId] = record;
    }

    private void EnsureCapacity(int needed)
    {
        if (needed <= _values.Length) return;
        int next = Math.Max(needed, _values.Length * 2);
        Array.Resize(ref _values, next);
        Array.Resize(ref _physicalValues, next);
        Array.Resize(ref _hasForceOverride, next);
        Array.Resize(ref _forceOverrides, next);
    }
}
