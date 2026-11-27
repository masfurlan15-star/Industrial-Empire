using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Core.Automation;

public enum ProgramDiagnosticSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2
}

public sealed record ProgramCompileDiagnostic(
    string Code,
    ProgramDiagnosticSeverity Severity,
    string? BlockId,
    string? WireId,
    string MessagePt,
    string MessageEn);

public sealed record CompiledInputBinding(
    int InputPortIndex,
    int SourceValueSlot,
    bool ReadsPreviousScanState);

public sealed record CompiledBlockStep(
    int ExecutionOrderIndex,
    string BlockId,
    FbdBlockKind Kind,
    FbdBlockParameters Parameters,
    int OutputStartSlot,
    int OutputCount,
    int TagRegistryIndex,
    int SecondaryTagRegistryIndex,
    int StateSlotIndex,
    CompiledInputBinding[] InputBindings);

/// <summary>
/// Flat, pre-indexed, deterministic execution plan compiled from an FbdProgramDefinition.
/// Eliminates graph interpretation and dictionary lookups during real-time PLC scan execution.
/// </summary>
public sealed class CompiledFbdPlan
{
    public string ProgramId { get; }
    public string ProgramName { get; }
    public int ProgramVersion { get; }
    public int TotalValueSlots { get; }
    public int TotalStateSlots { get; }
    public CompiledBlockStep[] Steps { get; }
    public IReadOnlyDictionary<string, int> StepIndexByBlockId { get; }
    public IReadOnlyList<int> WrittenTagIndices { get; }
    public IReadOnlyList<int> ReadTagIndices { get; }
    public double CompileTimeMs { get; }

    public CompiledFbdPlan(
        string programId,
        string programName,
        int programVersion,
        int totalValueSlots,
        int totalStateSlots,
        CompiledBlockStep[] steps,
        Dictionary<string, int> stepIndexByBlockId,
        List<int> writtenTagIndices,
        List<int> readTagIndices,
        double compileTimeMs)
    {
        ProgramId = programId;
        ProgramName = programName;
        ProgramVersion = programVersion;
        TotalValueSlots = totalValueSlots;
        TotalStateSlots = totalStateSlots;
        Steps = steps;
        StepIndexByBlockId = stepIndexByBlockId;
        WrittenTagIndices = writtenTagIndices;
        ReadTagIndices = readTagIndices;
        CompileTimeMs = compileTimeMs;
    }
}

public sealed record FbdCompileResult(
    bool Succeeded,
    CompiledFbdPlan? Plan,
    IReadOnlyList<ProgramCompileDiagnostic> Diagnostics);

/// <summary>
/// Deterministic FBD graph compiler & static validator (Section 8).
/// Validates types, ports, required inputs, tag references, concurrent output writers, hardware capacity,
/// finite parameters, and distinguishes illegal combinational cycles from legitimate stateful feedback loops.
/// Uses Kahn topological sorting with deterministic (X, Y, BlockId) tie-breaking.
/// </summary>
public static class FbdProgramCompiler
{
    public static FbdCompileResult Compile(
        FbdProgramDefinition program,
        SignalRegistry registry,
        VirtualPlcHardwareSpec? hardwareLimits = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(registry);

        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        List<ProgramCompileDiagnostic> diags = [];

        // 1. Hardware block capacity check
        if (hardwareLimits is not null && program.Blocks.Count > hardwareLimits.MaxBlocks)
        {
            diags.Add(new("PLC_MAX_BLOCKS_EXCEEDED", ProgramDiagnosticSeverity.Error, null, null,
                $"Programa possui {program.Blocks.Count} blocos, excedendo a capacidade do CLP {hardwareLimits.ModelCode} ({hardwareLimits.MaxBlocks}).",
                $"Program has {program.Blocks.Count} blocks, exceeding {hardwareLimits.ModelCode} capacity ({hardwareLimits.MaxBlocks})."));
        }

        // 2. Index blocks & check duplicate IDs + parameters
        Dictionary<string, FbdBlockNode> blockById = new(StringComparer.Ordinal);
        Dictionary<string, string> writerTagToBlock = new(StringComparer.Ordinal);
        HashSet<int> readTags = [];
        HashSet<int> writtenTags = [];

        foreach (FbdBlockNode b in program.Blocks)
        {
            if (!blockById.TryAdd(b.BlockId, b))
            {
                diags.Add(new("DUPLICATE_BLOCK_ID", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                    $"ID de bloco duplicado: '{b.BlockId}'.", $"Duplicate block ID: '{b.BlockId}'."));
                continue;
            }

            ValidateBlockParametersAndTags(b, registry, diags, writerTagToBlock, readTags, writtenTags);
        }

        // 3. Hardware I/O capacity check
        if (hardwareLimits is not null)
        {
            int diUsed = 0, doUsed = 0, aiUsed = 0, aoUsed = 0;
            foreach (int idx in readTags.Concat(writtenTags).Distinct())
            {
                SignalCategory cat = registry.Definitions[idx].Category;
                if (cat == SignalCategory.DigitalInput) diUsed++;
                else if (cat == SignalCategory.DigitalOutput) doUsed++;
                else if (cat == SignalCategory.AnalogInput) aiUsed++;
                else if (cat == SignalCategory.AnalogOutput) aoUsed++;
            }
            if (diUsed > hardwareLimits.DigitalInputCapacity || doUsed > hardwareLimits.DigitalOutputCapacity
                || aiUsed > hardwareLimits.AnalogInputCapacity || aoUsed > hardwareLimits.AnalogOutputCapacity)
            {
                diags.Add(new("PLC_IO_CAPACITY_EXCEEDED", ProgramDiagnosticSeverity.Error, null, null,
                    $"Capacidade de I/O do CLP {hardwareLimits.ModelCode} excedida (DI:{diUsed}/{hardwareLimits.DigitalInputCapacity}, DO:{doUsed}/{hardwareLimits.DigitalOutputCapacity}, AI:{aiUsed}/{hardwareLimits.AnalogInputCapacity}, AO:{aoUsed}/{hardwareLimits.AnalogOutputCapacity}).",
                    $"PLC {hardwareLimits.ModelCode} I/O capacity exceeded (DI:{diUsed}/{hardwareLimits.DigitalInputCapacity}, DO:{doUsed}/{hardwareLimits.DigitalOutputCapacity}, AI:{aiUsed}/{hardwareLimits.AnalogInputCapacity}, AO:{aoUsed}/{hardwareLimits.AnalogOutputCapacity})."));
            }
        }

        // 4. Validate wires (ports, types, duplicate target input pin)
        Dictionary<(string BlockId, string PortName), FbdWire> wireToInput = new();
        Dictionary<string, List<FbdWire>> outgoingByBlock = new(StringComparer.Ordinal);
        foreach (string id in blockById.Keys) outgoingByBlock[id] = [];

        foreach (FbdWire w in program.Wires)
        {
            if (!blockById.TryGetValue(w.FromBlockId, out FbdBlockNode? fromB) || !blockById.TryGetValue(w.ToBlockId, out FbdBlockNode? toB))
            {
                diags.Add(new("MISSING_WIRE_ENDPOINT", ProgramDiagnosticSeverity.Error, w.FromBlockId, w.WireId,
                    $"Conexão '{w.WireId}' aponta para bloco inexistente.", $"Wire '{w.WireId}' references missing block."));
                continue;
            }

            FbdBlockDescriptor fromDesc = FbdBlockCatalog.Get(fromB.Kind);
            FbdBlockDescriptor toDesc = FbdBlockCatalog.Get(toB.Kind);
            FbdPortSpec? outPort = fromDesc.Outputs.FirstOrDefault(p => string.Equals(p.Name, w.FromPort, StringComparison.Ordinal));
            FbdPortSpec? inPort = toDesc.Inputs.FirstOrDefault(p => string.Equals(p.Name, w.ToPort, StringComparison.Ordinal));

            if (outPort is null || inPort is null)
            {
                diags.Add(new("INVALID_PORT", ProgramDiagnosticSeverity.Error, toB.BlockId, w.WireId,
                    $"Porta inválida na conexão '{w.WireId}' ({w.FromBlockId}.{w.FromPort} → {w.ToBlockId}.{w.ToPort}).",
                    $"Invalid port on wire '{w.WireId}' ({w.FromBlockId}.{w.FromPort} → {w.ToBlockId}.{w.ToPort})."));
                continue;
            }

            // Determine actual concrete output type when TagRead reads a typed tag!
            FbdPortSpec effectiveOut = ResolveEffectiveOutputPort(fromB, outPort, registry);
            FbdPortSpec effectiveIn = ResolveEffectiveInputPort(toB, inPort, registry);

            if (!FbdBlockCatalog.ArePortsTypeCompatible(effectiveOut, effectiveIn))
            {
                diags.Add(new("TYPE_MISMATCH", ProgramDiagnosticSeverity.Error, toB.BlockId, w.WireId,
                    $"Tipo incompatível em '{w.WireId}': {effectiveOut.DataType} ({fromB.Label}.{w.FromPort}) → {effectiveIn.DataType} ({toB.Label}.{w.ToPort}).",
                    $"Type mismatch on '{w.WireId}': {effectiveOut.DataType} ({fromB.Label}.{w.FromPort}) → {effectiveIn.DataType} ({toB.Label}.{w.ToPort})."));
                continue;
            }

            if (!wireToInput.TryAdd((w.ToBlockId, w.ToPort), w))
            {
                diags.Add(new("CONCURRENT_INPUT_WIRE", ProgramDiagnosticSeverity.Error, toB.BlockId, w.WireId,
                    $"Entrada '{toB.Label}.{w.ToPort}' possui múltiplas conexões simultâneas.",
                    $"Input '{toB.Label}.{w.ToPort}' has multiple simultaneous source wires."));
                continue;
            }

            outgoingByBlock[w.FromBlockId].Add(w);
        }

        // 5. Required input checks
        foreach (FbdBlockNode b in blockById.Values)
        {
            FbdBlockDescriptor desc = FbdBlockCatalog.Get(b.Kind);
            foreach (FbdPortSpec inp in desc.Inputs)
            {
                if (inp.IsRequired && !wireToInput.ContainsKey((b.BlockId, inp.Name)))
                {
                    diags.Add(new("MISSING_REQUIRED_INPUT", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                        $"Bloco '{b.Label}' ({desc.Code}) exige conexão na entrada obrigatória '{inp.Name}'.",
                        $"Block '{b.Label}' ({desc.Code}) is missing required input '{inp.Name}'."));
                }
            }
        }

        // 6. Topological sort separating combinational cycles (ERROR) from legitimate stateful feedback (allowed via PrevState!)
        // Edges originating from stateful feedback breakers (SR, RS, TON, TOF, TP, CTU, CTD, R_TRIG, F_TRIG, DelayMemory, Hysteresis, OnOff, PID)
        // only become feedback-breaks if they would close a cycle! First try full DAG; if cycle remains, break edges from stateful blocks.
        List<FbdBlockNode> ordered = [];
        HashSet<string> feedbackBrokenWireIds = new(StringComparer.Ordinal);

        if (!TryTopologicalOrder(blockById, outgoingByBlock, breakStatefulBackEdges: false, out ordered, out List<string> cycleBlocks))
        {
            // Retry allowing stateful blocks to serve previous-scan outputs on cycle-closing edges
            if (!TryTopologicalOrder(blockById, outgoingByBlock, breakStatefulBackEdges: true, out ordered, out cycleBlocks, feedbackBrokenWireIds))
            {
                string cycleNames = string.Join(" → ", cycleBlocks);
                diags.Add(new("COMBINATIONAL_CYCLE", ProgramDiagnosticSeverity.Error, cycleBlocks.FirstOrDefault(), null,
                    $"Ciclo combinatório inválido detectado ({cycleNames}). Insira um bloco de memória (SR/RS/Z_DELAY/TON) para realimentação legítima.",
                    $"Illegal combinational cycle detected ({cycleNames}). Insert a stateful memory block (SR/RS/Z_DELAY/TON) for valid feedback."));
            }
            else if (feedbackBrokenWireIds.Count > 0)
            {
                diags.Add(new("STATEFUL_FEEDBACK_LOOP", ProgramDiagnosticSeverity.Info, null, null,
                    $"Realimentação temporal legítima detectada ({feedbackBrokenWireIds.Count} conexão(ões) via estado do ciclo anterior).",
                    $"Valid stateful feedback loop detected ({feedbackBrokenWireIds.Count} wire(s) reading previous-scan state)."));
            }
        }

        bool hasErrors = diags.Any(d => d.Severity == ProgramDiagnosticSeverity.Error);
        if (hasErrors)
        {
            sw.Stop();
            return new FbdCompileResult(false, null, diags);
        }

        // 7. Allocate flat value slots and stateful memory slots deterministically
        Dictionary<(string BlockId, string PortName), int> outputSlotMap = new();
        int nextValueSlot = 0;
        int nextStateSlot = 0;
        Dictionary<string, int> outputStartByBlock = new(StringComparer.Ordinal);
        Dictionary<string, int> stateSlotByBlock = new(StringComparer.Ordinal);

        foreach (FbdBlockNode b in ordered)
        {
            FbdBlockDescriptor desc = FbdBlockCatalog.Get(b.Kind);
            outputStartByBlock[b.BlockId] = nextValueSlot;
            for (int o = 0; o < desc.Outputs.Count; o++)
            {
                outputSlotMap[(b.BlockId, desc.Outputs[o].Name)] = nextValueSlot++;
            }

            if (desc.IsStatefulFeedbackBreaker)
            {
                stateSlotByBlock[b.BlockId] = nextStateSlot++;
            }
            else
            {
                stateSlotByBlock[b.BlockId] = -1;
            }
        }

        // 8. Build final flat CompiledBlockStep[]
        CompiledBlockStep[] steps = new CompiledBlockStep[ordered.Count];
        Dictionary<string, int> stepIndexByBlockId = new(ordered.Count, StringComparer.Ordinal);

        for (int i = 0; i < ordered.Count; i++)
        {
            FbdBlockNode b = ordered[i];
            FbdBlockDescriptor desc = FbdBlockCatalog.Get(b.Kind);
            stepIndexByBlockId[b.BlockId] = i;

            CompiledInputBinding[] bindings = new CompiledInputBinding[desc.Inputs.Count];
            for (int p = 0; p < desc.Inputs.Count; p++)
            {
                FbdPortSpec inp = desc.Inputs[p];
                if (wireToInput.TryGetValue((b.BlockId, inp.Name), out FbdWire? w)
                    && outputSlotMap.TryGetValue((w.FromBlockId, w.FromPort), out int srcSlot))
                {
                    bindings[p] = new CompiledInputBinding(p, srcSlot, feedbackBrokenWireIds.Contains(w.WireId));
                }
                else
                {
                    bindings[p] = new CompiledInputBinding(p, -1, false);
                }
            }

            int tagIdx = (!string.IsNullOrWhiteSpace(b.Parameters.TagId) && registry.TryGetIndex(b.Parameters.TagId, out int t1)) ? t1 : -1;
            int secIdx = (!string.IsNullOrWhiteSpace(b.Parameters.SecondaryTagId) && registry.TryGetIndex(b.Parameters.SecondaryTagId, out int t2)) ? t2 : -1;

            steps[i] = new CompiledBlockStep(
                ExecutionOrderIndex: i,
                BlockId: b.BlockId,
                Kind: b.Kind,
                Parameters: b.Parameters,
                OutputStartSlot: outputStartByBlock[b.BlockId],
                OutputCount: desc.Outputs.Count,
                TagRegistryIndex: tagIdx,
                SecondaryTagRegistryIndex: secIdx,
                StateSlotIndex: stateSlotByBlock[b.BlockId],
                InputBindings: bindings);
        }

        sw.Stop();
        CompiledFbdPlan plan = new(
            program.ProgramId,
            program.Name,
            program.ProgramVersion,
            nextValueSlot,
            nextStateSlot,
            steps,
            stepIndexByBlockId,
            writtenTags.OrderBy(x => x).ToList(),
            readTags.OrderBy(x => x).ToList(),
            sw.Elapsed.TotalMilliseconds);

        return new FbdCompileResult(true, plan, diags);
    }

    private static void ValidateBlockParametersAndTags(
        FbdBlockNode b,
        SignalRegistry registry,
        List<ProgramCompileDiagnostic> diags,
        Dictionary<string, string> writerTagToBlock,
        HashSet<int> readTags,
        HashSet<int> writtenTags)
    {
        FbdBlockParameters p = b.Parameters;
        if (!double.IsFinite(p.RealConst) || !double.IsFinite(p.PresetTimeSec) || !double.IsFinite(p.LowThreshold)
            || !double.IsFinite(p.HighThreshold) || !double.IsFinite(p.InMin) || !double.IsFinite(p.InMax)
            || !double.IsFinite(p.OutMin) || !double.IsFinite(p.OutMax) || !double.IsFinite(p.Kp)
            || !double.IsFinite(p.Ki) || !double.IsFinite(p.Kd))
        {
            diags.Add(new("NON_FINITE_PARAM", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Bloco '{b.Label}' contém parâmetro numérico não finito (NaN/Infinity).",
                $"Block '{b.Label}' contains non-finite numeric parameter (NaN/Infinity)."));
        }

        if (b.Kind is FbdBlockKind.Ton or FbdBlockKind.Tof or FbdBlockKind.Tp && p.PresetTimeSec < 0.0)
        {
            diags.Add(new("NEGATIVE_TIMER_PT", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Temporizador '{b.Label}' não aceita PresetTimeSec negativo ({p.PresetTimeSec}).",
                $"Timer '{b.Label}' cannot have negative PresetTimeSec ({p.PresetTimeSec})."));
        }

        if (b.Kind is FbdBlockKind.Limit or FbdBlockKind.PidDiscrete && p.OutMin > p.OutMax)
        {
            diags.Add(new("INVALID_BOUNDS", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Bloco '{b.Label}' possui OutMin ({p.OutMin}) > OutMax ({p.OutMax}).",
                $"Block '{b.Label}' has OutMin ({p.OutMin}) > OutMax ({p.OutMax})."));
        }

        if (b.Kind == FbdBlockKind.Scale && Math.Abs(p.InMax - p.InMin) < 1e-12)
        {
            diags.Add(new("ZERO_SCALE_SPAN", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Bloco SCALE '{b.Label}' possui faixa de entrada nula (InMin == InMax).",
                $"SCALE block '{b.Label}' has zero input span (InMin == InMax)."));
        }

        if (b.Kind is FbdBlockKind.Hysteresis or FbdBlockKind.OnOffControl && p.LowThreshold > p.HighThreshold)
        {
            diags.Add(new("INVALID_HYSTERESIS", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Bloco '{b.Label}' possui limite inferior ({p.LowThreshold}) > limite superior ({p.HighThreshold}).",
                $"Block '{b.Label}' has LowThreshold ({p.LowThreshold}) > HighThreshold ({p.HighThreshold})."));
        }

        if (b.Kind == FbdBlockKind.TagRead)
        {
            if (string.IsNullOrWhiteSpace(p.TagId) || !registry.TryGetIndex(p.TagId, out int idx))
            {
                diags.Add(new("UNKNOWN_TAG_READ", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                    $"Bloco de leitura '{b.Label}' referencia tag inexistente '{p.TagId}'.",
                    $"Read block '{b.Label}' references unknown tag '{p.TagId}'."));
            }
            else
            {
                readTags.Add(idx);
            }
        }
        else if (b.Kind is FbdBlockKind.TagWrite or FbdBlockKind.ValveDrive)
        {
            ValidateSingleWriterTag(b, p.TagId, registry, diags, writerTagToBlock, writtenTags);
        }
        else if (b.Kind == FbdBlockKind.PumpDrive)
        {
            ValidateSingleWriterTag(b, p.TagId, registry, diags, writerTagToBlock, writtenTags);
            if (!string.IsNullOrWhiteSpace(p.SecondaryTagId))
            {
                ValidateSingleWriterTag(b, p.SecondaryTagId, registry, diags, writerTagToBlock, writtenTags);
            }
        }
    }

    private static void ValidateSingleWriterTag(
        FbdBlockNode b,
        string? tagId,
        SignalRegistry registry,
        List<ProgramCompileDiagnostic> diags,
        Dictionary<string, string> writerTagToBlock,
        HashSet<int> writtenTags)
    {
        if (string.IsNullOrWhiteSpace(tagId) || !registry.TryGetIndex(tagId, out int idx))
        {
            diags.Add(new("UNKNOWN_TAG_WRITE", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Bloco de saída '{b.Label}' referencia tag inexistente '{tagId}'.",
                $"Output block '{b.Label}' references unknown tag '{tagId}'."));
            return;
        }

        SignalTagDefinition def = registry.Definitions[idx];
        if (def.Category is SignalCategory.DigitalInput or SignalCategory.AnalogInput or SignalCategory.Constant)
        {
            diags.Add(new("READONLY_TAG_WRITE", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Bloco '{b.Label}' tentou escrever na tag somente-leitura '{tagId}' ({def.Category}).",
                $"Block '{b.Label}' attempted to write read-only tag '{tagId}' ({def.Category})."));
            return;
        }

        if (writerTagToBlock.TryGetValue(tagId, out string? otherBlock))
        {
            diags.Add(new("CONCURRENT_TAG_WRITE", ProgramDiagnosticSeverity.Error, b.BlockId, null,
                $"Escrita concorrente detectada na tag '{tagId}' pelos blocos '{otherBlock}' e '{b.BlockId}'.",
                $"Concurrent write detected on tag '{tagId}' by blocks '{otherBlock}' and '{b.BlockId}'."));
            return;
        }

        writerTagToBlock[tagId] = b.BlockId;
        writtenTags.Add(idx);
    }

    private static FbdPortSpec ResolveEffectiveOutputPort(FbdBlockNode fromBlock, FbdPortSpec outPort, SignalRegistry registry)
    {
        if (fromBlock.Kind == FbdBlockKind.TagRead && outPort.Name == "VAL"
            && !string.IsNullOrWhiteSpace(fromBlock.Parameters.TagId)
            && registry.TryGetDefinition(fromBlock.Parameters.TagId, out SignalTagDefinition def))
        {
            return outPort with { DataType = def.DataType, AcceptsAnyType = false };
        }
        return outPort;
    }

    private static FbdPortSpec ResolveEffectiveInputPort(FbdBlockNode toBlock, FbdPortSpec inPort, SignalRegistry registry)
    {
        if (toBlock.Kind == FbdBlockKind.TagWrite && inPort.Name == "IN"
            && !string.IsNullOrWhiteSpace(toBlock.Parameters.TagId)
            && registry.TryGetDefinition(toBlock.Parameters.TagId, out SignalTagDefinition def))
        {
            return inPort with { DataType = def.DataType, AcceptsAnyType = false, AcceptsAnyNumeric = def.DataType == SignalDataType.Real };
        }
        return inPort;
    }

    private static bool TryTopologicalOrder(
        Dictionary<string, FbdBlockNode> blocks,
        Dictionary<string, List<FbdWire>> outgoing,
        bool breakStatefulBackEdges,
        out List<FbdBlockNode> ordered,
        out List<string> cycleBlocks,
        HashSet<string>? brokenWireIds = null)
    {
        Dictionary<string, int> inDegree = new(blocks.Count, StringComparer.Ordinal);
        foreach (string id in blocks.Keys) inDegree[id] = 0;

        foreach (var kv in outgoing)
        {
            FbdBlockDescriptor srcDesc = FbdBlockCatalog.Get(blocks[kv.Key].Kind);
            foreach (FbdWire w in kv.Value)
            {
                if (!blocks.ContainsKey(w.ToBlockId)) continue;
                if (breakStatefulBackEdges && srcDesc.IsStatefulFeedbackBreaker)
                {
                    brokenWireIds?.Add(w.WireId);
                    continue;
                }
                inDegree[w.ToBlockId]++;
            }
        }

        // Deterministic priority queue ordered by (X, Y, BlockId) so visual layout produces reproducible scan order!
        List<FbdBlockNode> ready = inDegree
            .Where(kv => kv.Value == 0)
            .Select(kv => blocks[kv.Key])
            .OrderBy(b => b.Position2D.X)
            .ThenBy(b => b.Position2D.Y)
            .ThenBy(b => b.BlockId, StringComparer.Ordinal)
            .ToList();

        ordered = new List<FbdBlockNode>(blocks.Count);
        while (ready.Count > 0)
        {
            FbdBlockNode cur = ready[0];
            ready.RemoveAt(0);
            ordered.Add(cur);

            FbdBlockDescriptor curDesc = FbdBlockCatalog.Get(cur.Kind);
            foreach (FbdWire w in outgoing[cur.BlockId])
            {
                if (!blocks.ContainsKey(w.ToBlockId)) continue;
                if (breakStatefulBackEdges && curDesc.IsStatefulFeedbackBreaker) continue;

                inDegree[w.ToBlockId]--;
                if (inDegree[w.ToBlockId] == 0)
                {
                    InsertDeterministically(ready, blocks[w.ToBlockId]);
                }
            }
        }

        if (ordered.Count == blocks.Count)
        {
            cycleBlocks = [];
            return true;
        }

        cycleBlocks = inDegree.Where(kv => kv.Value > 0).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        return false;
    }

    private static void InsertDeterministically(List<FbdBlockNode> list, FbdBlockNode item)
    {
        int idx = 0;
        while (idx < list.Count)
        {
            FbdBlockNode cur = list[idx];
            int cmp = item.Position2D.X.CompareTo(cur.Position2D.X);
            if (cmp == 0) cmp = item.Position2D.Y.CompareTo(cur.Position2D.Y);
            if (cmp == 0) cmp = string.Compare(item.BlockId, cur.BlockId, StringComparison.Ordinal);
            if (cmp < 0) break;
            idx++;
        }
        list.Insert(idx, item);
    }
}

// ==================== TRANSACTIONAL FBD PROGRAM EDITOR (UNDO / REDO) ====================

public sealed record FbdEditResult(bool Succeeded, string ErrorCode, string Message, string? AffectedId = null)
{
    public static FbdEditResult Ok(string msg, string? id = null) => new(true, "OK", msg, id);
    public static FbdEditResult Fail(string code, string msg) => new(false, code, msg);
}

public interface IFbdEditCommand
{
    string Description { get; }
    FbdEditResult Execute(FbdProgramDefinition program);
    void Undo(FbdProgramDefinition program);
}

/// <summary>
/// Transactional Command History for FBD visual editing (compatible with M3 architecture).
/// Protects active running programs: edits mutate a working draft and only promote on explicit validated compile!
/// </summary>
public sealed class TransactionalFbdEditor
{
    private const int MaxDepth = 150;
    private readonly Stack<IFbdEditCommand> _undo = new();
    private readonly Stack<IFbdEditCommand> _redo = new();

    public FbdProgramDefinition DraftProgram { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public TransactionalFbdEditor(FbdProgramDefinition program)
    {
        DraftProgram = program ?? throw new ArgumentNullException(nameof(program));
    }

    public void ReplaceProgram(FbdProgramDefinition program)
    {
        DraftProgram = program ?? throw new ArgumentNullException(nameof(program));
        _undo.Clear();
        _redo.Clear();
    }

    public FbdEditResult Execute(IFbdEditCommand cmd)
    {
        FbdEditResult res = cmd.Execute(DraftProgram);
        if (!res.Succeeded) return res;
        DraftProgram.ProgramVersion++;
        _undo.Push(cmd);
        _redo.Clear();
        if (_undo.Count > MaxDepth)
        {
            IFbdEditCommand[] keep = _undo.Take(MaxDepth).Reverse().ToArray();
            _undo.Clear();
            foreach (IFbdEditCommand c in keep) _undo.Push(c);
        }
        return res;
    }

    public FbdEditResult Undo()
    {
        if (_undo.Count == 0) return FbdEditResult.Fail("EMPTY_UNDO", "Nothing to undo.");
        IFbdEditCommand cmd = _undo.Pop();
        cmd.Undo(DraftProgram);
        DraftProgram.ProgramVersion++;
        _redo.Push(cmd);
        return FbdEditResult.Ok($"Undone: {cmd.Description}");
    }

    public FbdEditResult Redo()
    {
        if (_redo.Count == 0) return FbdEditResult.Fail("EMPTY_REDO", "Nothing to redo.");
        IFbdEditCommand cmd = _redo.Pop();
        FbdEditResult res = cmd.Execute(DraftProgram);
        if (!res.Succeeded) return res;
        DraftProgram.ProgramVersion++;
        _undo.Push(cmd);
        return FbdEditResult.Ok($"Redone: {cmd.Description}", res.AffectedId);
    }
}

public sealed class AddFbdBlockCommand : IFbdEditCommand
{
    private readonly FbdBlockKind _kind;
    private readonly Vec2D _pos;
    private readonly string? _label;
    private readonly FbdBlockParameters? _params;
    private readonly string? _explicitId;
    private FbdBlockNode? _created;

    public string Description => $"Add FBD block {_kind}";

    public AddFbdBlockCommand(FbdBlockKind kind, Vec2D pos, string? label = null, FbdBlockParameters? parameters = null, string? explicitId = null)
    {
        _kind = kind;
        _pos = pos;
        _label = label;
        _params = parameters;
        _explicitId = explicitId;
    }

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        if (!double.IsFinite(_pos.X) || !double.IsFinite(_pos.Y))
            return FbdEditResult.Fail("INVALID_POS", "Block 2D position must be finite.");
        _created ??= new FbdBlockNode(
            !string.IsNullOrWhiteSpace(_explicitId) ? _explicitId! : program.AllocateBlockId(_kind),
            _kind,
            string.IsNullOrWhiteSpace(_label) ? FbdBlockCatalog.Get(_kind).Code : _label!,
            _pos,
            _params);
        if (program.FindBlock(_created.BlockId) is not null)
            return FbdEditResult.Fail("DUPLICATE_ID", $"Block '{_created.BlockId}' already exists.");
        program.Blocks.Add(_created);
        return FbdEditResult.Ok($"Added {_created.Label}", _created.BlockId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        if (_created is not null) program.Blocks.RemoveAll(b => b.BlockId == _created.BlockId);
    }
}

public sealed class RemoveFbdBlockCommand : IFbdEditCommand
{
    private readonly string _blockId;
    private FbdBlockNode? _backupBlock;
    private List<FbdWire> _removedWires = [];

    public string Description => $"Remove block '{_blockId}'";
    public RemoveFbdBlockCommand(string blockId) => _blockId = blockId;

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        FbdBlockNode? b = program.FindBlock(_blockId);
        if (b is null) return FbdEditResult.Fail("NOT_FOUND", $"Block '{_blockId}' not found.");
        _backupBlock = b.DeepClone();
        _removedWires = program.Wires.Where(w => w.FromBlockId == _blockId || w.ToBlockId == _blockId).ToList();
        program.Wires.RemoveAll(w => w.FromBlockId == _blockId || w.ToBlockId == _blockId);
        program.Blocks.Remove(b);
        return FbdEditResult.Ok($"Removed '{b.Label}' and {_removedWires.Count} wire(s).", _blockId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        if (_backupBlock is null) return;
        program.Blocks.Add(_backupBlock.DeepClone());
        program.Wires.AddRange(_removedWires.Select(w => w with { }));
    }
}

public sealed class MoveFbdBlockCommand : IFbdEditCommand
{
    private readonly string _blockId;
    private readonly Vec2D _newPos;
    private Vec2D _oldPos = Vec2D.Zero;

    public string Description => $"Move block '{_blockId}'";
    public MoveFbdBlockCommand(string blockId, Vec2D newPos) { _blockId = blockId; _newPos = newPos; }

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        FbdBlockNode? b = program.FindBlock(_blockId);
        if (b is null) return FbdEditResult.Fail("NOT_FOUND", $"Block '{_blockId}' not found.");
        _oldPos = b.Position2D with { };
        b.Position2D = _newPos with { };
        return FbdEditResult.Ok($"Moved '{b.Label}'", _blockId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        FbdBlockNode? b = program.FindBlock(_blockId);
        if (b is not null) b.Position2D = _oldPos with { };
    }
}

public sealed class UpdateFbdBlockCommand : IFbdEditCommand
{
    private readonly string _blockId;
    private readonly string _newLabel;
    private readonly string _newComment;
    private readonly FbdBlockParameters _newParams;
    private string _oldLabel = "";
    private string _oldComment = "";
    private FbdBlockParameters _oldParams = new();

    public string Description => $"Update block '{_blockId}'";
    public UpdateFbdBlockCommand(string blockId, string newLabel, string newComment, FbdBlockParameters newParams)
    {
        _blockId = blockId; _newLabel = newLabel; _newComment = newComment; _newParams = newParams;
    }

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        FbdBlockNode? b = program.FindBlock(_blockId);
        if (b is null) return FbdEditResult.Fail("NOT_FOUND", $"Block '{_blockId}' not found.");
        _oldLabel = b.Label; _oldComment = b.Comment; _oldParams = b.Parameters with { };
        b.Label = string.IsNullOrWhiteSpace(_newLabel) ? b.BlockId : _newLabel.Trim();
        b.Comment = _newComment ?? "";
        b.Parameters = _newParams with { };
        return FbdEditResult.Ok($"Updated '{b.Label}'", _blockId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        FbdBlockNode? b = program.FindBlock(_blockId);
        if (b is not null) { b.Label = _oldLabel; b.Comment = _oldComment; b.Parameters = _oldParams with { }; }
    }
}

public sealed class AddFbdWireCommand : IFbdEditCommand
{
    private readonly string _fromBlockId;
    private readonly string _fromPort;
    private readonly string _toBlockId;
    private readonly string _toPort;
    private FbdWire? _created;

    public string Description => $"Connect {_fromBlockId}.{_fromPort} -> {_toBlockId}.{_toPort}";
    public AddFbdWireCommand(string fromBlockId, string fromPort, string toBlockId, string toPort)
    {
        _fromBlockId = fromBlockId; _fromPort = fromPort; _toBlockId = toBlockId; _toPort = toPort;
    }

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        FbdBlockNode? fb = program.FindBlock(_fromBlockId);
        FbdBlockNode? tb = program.FindBlock(_toBlockId);
        if (fb is null || tb is null) return FbdEditResult.Fail("NOT_FOUND", "Wire endpoint block missing.");
        FbdPortSpec? op = FbdBlockCatalog.Get(fb.Kind).Outputs.FirstOrDefault(p => p.Name == _fromPort);
        FbdPortSpec? ip = FbdBlockCatalog.Get(tb.Kind).Inputs.FirstOrDefault(p => p.Name == _toPort);
        if (op is null || ip is null) return FbdEditResult.Fail("INVALID_PORT", "Port does not exist.");
        if (!FbdBlockCatalog.ArePortsTypeCompatible(op, ip))
            return FbdEditResult.Fail("TYPE_MISMATCH", $"Incompatible port types: {op.DataType} → {ip.DataType}.");
        if (program.Wires.Any(w => w.ToBlockId == _toBlockId && w.ToPort == _toPort))
            return FbdEditResult.Fail("PORT_OCCUPIED", $"Input '{_toBlockId}.{_toPort}' already wired.");

        _created ??= new FbdWire(program.AllocateWireId(), _fromBlockId, _fromPort, _toBlockId, _toPort);
        program.Wires.Add(_created);
        return FbdEditResult.Ok($"Wired {_created.WireId}", _created.WireId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        if (_created is not null) program.Wires.RemoveAll(w => w.WireId == _created.WireId);
    }
}

public sealed class RemoveFbdWireCommand : IFbdEditCommand
{
    private readonly string _wireId;
    private FbdWire? _backup;

    public string Description => $"Remove wire '{_wireId}'";
    public RemoveFbdWireCommand(string wireId) => _wireId = wireId;

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        FbdWire? w = program.Wires.FirstOrDefault(x => x.WireId == _wireId);
        if (w is null) return FbdEditResult.Fail("NOT_FOUND", $"Wire '{_wireId}' not found.");
        _backup = w with { };
        program.Wires.Remove(w);
        return FbdEditResult.Ok($"Removed wire '{_wireId}'", _wireId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        if (_backup is not null) program.Wires.Add(_backup with { });
    }
}

public sealed class DuplicateFbdBlockCommand : IFbdEditCommand
{
    private readonly string _srcId;
    private readonly Vec2D _offset;
    private FbdBlockNode? _created;

    public string Description => $"Duplicate block '{_srcId}'";
    public DuplicateFbdBlockCommand(string srcId, Vec2D offset) { _srcId = srcId; _offset = offset; }

    public FbdEditResult Execute(FbdProgramDefinition program)
    {
        FbdBlockNode? src = program.FindBlock(_srcId);
        if (src is null) return FbdEditResult.Fail("NOT_FOUND", $"Block '{_srcId}' not found.");
        _created ??= new FbdBlockNode(
            program.AllocateBlockId(src.Kind), src.Kind, $"{src.Label}_2",
            new Vec2D(src.Position2D.X + _offset.X, src.Position2D.Y + _offset.Y),
            src.Parameters with { }, src.Comment);
        program.Blocks.Add(_created);
        return FbdEditResult.Ok($"Duplicated '{src.Label}'", _created.BlockId);
    }

    public void Undo(FbdProgramDefinition program)
    {
        if (_created is not null) program.Blocks.RemoveAll(b => b.BlockId == _created.BlockId);
    }
}
