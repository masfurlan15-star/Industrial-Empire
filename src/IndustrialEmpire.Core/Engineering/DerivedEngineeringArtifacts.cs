using System.Globalization;
using System.Text;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Core.Engineering;

// ==================== 1. PROJECT -> M2 ISC HYDRAULIC COMPILER ====================

public sealed record CompiledEquipmentBinding(
    string EquipmentId,
    string NetworkId,
    string? HydraulicNodeId,
    string? HydraulicLinkId,
    string? InstrumentId);

public sealed record ProjectCompilationResult(
    bool Succeeded,
    HydraulicSimulationEngine? Engine,
    IReadOnlyDictionary<string, CompiledEquipmentBinding> BindingsByEquipmentId,
    IReadOnlyDictionary<string, (string NetworkId, string LinkId)> PipeLinkByConnectionId,
    int TotalHydraulicNodes,
    int TotalHydraulicLinks,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Compiles ANY player-built IndustrialProject directly into the authoritative M2 HydraulicSimulationEngine
/// using the exact same GGA/PDA/Darcy-Weisbach physics models (zero special-case editor physics).
/// Connected installations compile into coupled networks; independent installations compile into concurrent networks.
/// </summary>
public static class ProjectToHydraulicCompiler
{
    public static ProjectCompilationResult Compile(
        IndustrialProject project,
        IndustrialCatalog catalog,
        ulong seed = 20261127UL,
        double tickDtSeconds = 0.5)
    {
        List<string> errors = [];
        List<string> warnings = [];

        // Partition physically simulated hydraulic equipments into connected components via Water connections
        List<ProjectEquipment> hydEquipments = [];
        Dictionary<string, CatalogItemDefinition> catMap = new(StringComparer.Ordinal);
        HashSet<string> poweredPumpIds = new(StringComparer.Ordinal);
        bool hasAnyPowerSource = false;

        foreach (ProjectEquipment eq in project.Equipments)
        {
            if (!catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat))
            {
                errors.Add($"Equipment '{eq.Id.Value}' references unknown catalog '{eq.CatalogId}'.");
                continue;
            }
            catMap[eq.Id.Value] = cat;
            if (cat.PhysicalRole == PhysicalEquipmentRole.PowerSource) hasAnyPowerSource = true;
            if (IsHydraulicRole(cat)) hydEquipments.Add(eq);
        }

        if (errors.Count > 0)
        {
            return new(false, null, new Dictionary<string, CompiledEquipmentBinding>(), new Dictionary<string, (string, string)>(), 0, 0, errors, warnings);
        }

        // Check electrical power connections
        foreach (ProjectConnection conn in project.Connections)
        {
            if (conn.NetworkType != PortNetworkType.Power) continue;
            poweredPumpIds.Add(conn.FromEquipmentId.Value);
            poweredPumpIds.Add(conn.ToEquipmentId.Value);
        }

        List<ProjectConnection> waterConns = project.Connections.Where(c => c.NetworkType == PortNetworkType.Water).ToList();
        List<ProjectConnection> signalConns = project.Connections.Where(c => c.NetworkType == PortNetworkType.Signal).ToList();

        // Build adjacency over water connections to partition into independent connected hydraulic networks
        Dictionary<string, List<string>> adj = new(StringComparer.Ordinal);
        foreach (ProjectEquipment eq in hydEquipments) adj[eq.Id.Value] = [];
        foreach (ProjectConnection wc in waterConns)
        {
            if (adj.ContainsKey(wc.FromEquipmentId.Value) && adj.ContainsKey(wc.ToEquipmentId.Value))
            {
                adj[wc.FromEquipmentId.Value].Add(wc.ToEquipmentId.Value);
                adj[wc.ToEquipmentId.Value].Add(wc.FromEquipmentId.Value);
            }
        }

        HashSet<string> visited = new(StringComparer.Ordinal);
        List<List<ProjectEquipment>> groups = [];
        foreach (ProjectEquipment eq in hydEquipments.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
        {
            if (visited.Contains(eq.Id.Value)) continue;
            List<ProjectEquipment> comp = [];
            Queue<string> q = new();
            visited.Add(eq.Id.Value);
            q.Enqueue(eq.Id.Value);
            while (q.Count > 0)
            {
                string cur = q.Dequeue();
                if (project.TryGetEquipment(cur, out ProjectEquipment curEq)) comp.Add(curEq);
                foreach (string next in adj[cur])
                {
                    if (visited.Add(next)) q.Enqueue(next);
                }
            }
            groups.Add(comp);
        }

        HydraulicSimulationEngine engine = new(project.ProjectId.Value, seed, tickDtSeconds);
        Dictionary<string, CompiledEquipmentBinding> bindings = new(StringComparer.Ordinal);
        Dictionary<string, (string NetworkId, string LinkId)> pipeMap = new(StringComparer.Ordinal);
        int totalNodes = 0;
        int totalLinks = 0;

        for (int gIdx = 0; gIdx < groups.Count; gIdx++)
        {
            List<ProjectEquipment> group = groups[gIdx];
            HashSet<string> groupIds = group.Select(e => e.Id.Value).ToHashSet(StringComparer.Ordinal);
            string netId = $"NET-{gIdx + 1:00}";
            string facId = group[0].FacilityId;

            List<HydraulicNodeDefinition> nodes = [];
            List<HydraulicLinkDefinition> links = [];
            List<InstrumentSpec> instruments = [];

            // Map (EquipmentId, PortId) -> HydraulicNodeId so arbitrary connections wire cleanly
            Dictionary<(string EqId, string PortId), string> portToNode = new();
            List<(ProjectEquipment Eq, string LinkId)> pumpsWithoutPower = [];

            foreach (ProjectEquipment eq in group)
            {
                CatalogItemDefinition cat = catMap[eq.Id.Value];
                string eid = eq.Id.Value;

                switch (cat.PhysicalRole)
                {
                    case PhysicalEquipmentRole.Tank:
                    {
                        CatalogTankDefaults td = cat.TankDefaults!;
                        double cap = eq.Parameters.TankCapacityOverrideM3 ?? (td.CrossSectionAreaM2 * td.MaxHeightM);
                        double area = cap / td.MaxHeightM;
                        double initVol = Math.Clamp(eq.Parameters.TankInitialVolumeM3 ?? td.InitialVolumeM3, 0.0, cap);
                        bool allowOvf = eq.Parameters.TankAllowOverflow ?? td.AllowOverflow;

                        string nId = $"N:{eid}";
                        nodes.Add(new HydraulicNodeDefinition(nId, eq.DisplayName, HydraulicNodeKind.Tank, eq.ElevationM, eq.Id,
                            Tank: new TankSpec(area, td.MaxHeightM, initVol, allowOvf)));
                        foreach (CatalogPortSpec p in cat.Ports.Where(p => p.NetworkType == PortNetworkType.Water))
                            portToNode[(eid, p.PortId)] = nId;
                        bindings[eid] = new CompiledEquipmentBinding(eid, netId, nId, null, null);
                        break;
                    }
                    case PhysicalEquipmentRole.Reservoir:
                    {
                        CatalogReservoirDefaults rd = cat.ReservoirDefaults!;
                        double head = eq.Parameters.ReservoirHeadM ?? rd.InitialHeadM;
                        string nId = $"N:{eid}";
                        nodes.Add(new HydraulicNodeDefinition(nId, eq.DisplayName, HydraulicNodeKind.Reservoir, eq.ElevationM, eq.Id,
                            Reservoir: new ReservoirSpec(head, rd.IsExternalSupply)));
                        foreach (CatalogPortSpec p in cat.Ports.Where(p => p.NetworkType == PortNetworkType.Water))
                            portToNode[(eid, p.PortId)] = nId;
                        bindings[eid] = new CompiledEquipmentBinding(eid, netId, nId, null, null);
                        break;
                    }
                    case PhysicalEquipmentRole.Consumer:
                    {
                        CatalogConsumerDefaults cd = cat.ConsumerDefaults!;
                        double dem = eq.Parameters.ConsumerDemandM3s ?? cd.InitialRequestedDemandM3s;
                        double pReq = eq.Parameters.ConsumerRequiredPressurePa ?? cd.RequiredPressurePa;
                        string nId = $"N:{eid}";
                        nodes.Add(new HydraulicNodeDefinition(nId, eq.DisplayName, HydraulicNodeKind.Consumer, eq.ElevationM, eq.Id,
                            Consumer: new ConsumerSpec(dem, cd.MinPressurePa, pReq, cd.PressureExponent)));
                        foreach (CatalogPortSpec p in cat.Ports.Where(p => p.NetworkType == PortNetworkType.Water))
                            portToNode[(eid, p.PortId)] = nId;
                        bindings[eid] = new CompiledEquipmentBinding(eid, netId, nId, null, null);
                        break;
                    }
                    case PhysicalEquipmentRole.Junction:
                    {
                        string nId = $"N:{eid}";
                        nodes.Add(new HydraulicNodeDefinition(nId, eq.DisplayName, HydraulicNodeKind.Junction, eq.ElevationM, eq.Id));
                        foreach (CatalogPortSpec p in cat.Ports.Where(p => p.NetworkType == PortNetworkType.Water))
                            portToNode[(eid, p.PortId)] = nId;
                        bindings[eid] = new CompiledEquipmentBinding(eid, netId, nId, null, null);
                        break;
                    }
                    case PhysicalEquipmentRole.Pump:
                    {
                        CatalogPumpDefaults pd = cat.PumpDefaults!;
                        string nSuc = $"N:{eid}:suc";
                        string nDis = $"N:{eid}:dis";
                        string lId = $"L:{eid}";
                        bool run = eq.Parameters.PumpInitialRunning ?? true;
                        double spd = eq.Parameters.PumpRelativeSpeed ?? 1.0;

                        nodes.Add(new HydraulicNodeDefinition(nSuc, $"{eq.DisplayName} Suction", HydraulicNodeKind.Junction, eq.ElevationM + 0.5, eq.Id, "suction"));
                        nodes.Add(new HydraulicNodeDefinition(nDis, $"{eq.DisplayName} Discharge", HydraulicNodeKind.Junction, eq.ElevationM + 1.0, eq.Id, "discharge"));
                        links.Add(new HydraulicLinkDefinition(lId, eq.DisplayName, HydraulicLinkKind.Pump, nSuc, nDis, eq.Id, "suction", "discharge",
                            Pump: new PumpCurveSpec(pd.ShutoffHeadM, pd.RatedFlowM3s, pd.RatedHeadM, pd.RatedSpeedRpm, pd.BestEfficiencyFraction, pd.RatedElectricalPowerW, pd.ShutoffPowerFraction, pd.CurveExponent, InitialRunning: run, InitialRelativeSpeed: spd)));

                        portToNode[(eid, "suction")] = nSuc;
                        portToNode[(eid, "discharge")] = nDis;
                        bindings[eid] = new CompiledEquipmentBinding(eid, netId, null, lId, null);

                        bool explicitlyUnpowered = eq.Parameters.PumpPowered.HasValue && !eq.Parameters.PumpPowered.Value;
                        if (explicitlyUnpowered)
                        {
                            pumpsWithoutPower.Add((eq, lId));
                        }
                        else if (hasAnyPowerSource && !poweredPumpIds.Contains(eid))
                        {
                            warnings.Add($"Pump '{eq.DisplayName}' has no cable connection to an MCC/VFD panel (using bench power unless disabled).");
                        }
                        break;
                    }
                    case PhysicalEquipmentRole.Valve:
                    {
                        CatalogValveDefaults vd = cat.ValveDefaults!;
                        string nIn = $"N:{eid}:in";
                        string nOut = $"N:{eid}:out";
                        string lId = $"L:{eid}";
                        double open = eq.Parameters.ValveOpening ?? vd.InitialOpening;

                        nodes.Add(new HydraulicNodeDefinition(nIn, $"{eq.DisplayName} In", HydraulicNodeKind.Junction, eq.ElevationM + 0.3, eq.Id, "inlet"));
                        nodes.Add(new HydraulicNodeDefinition(nOut, $"{eq.DisplayName} Out", HydraulicNodeKind.Junction, eq.ElevationM + 0.3, eq.Id, "outlet"));
                        links.Add(new HydraulicLinkDefinition(lId, eq.DisplayName, HydraulicLinkKind.Valve, nIn, nOut, eq.Id, "inlet", "outlet",
                            Valve: new ValveSpec(vd.InnerDiameterM, vd.Kind, vd.FullyOpenLossK, vd.RangeabilityR, open)));

                        portToNode[(eid, "inlet")] = nIn;
                        portToNode[(eid, "outlet")] = nOut;
                        bindings[eid] = new CompiledEquipmentBinding(eid, netId, null, lId, null);
                        break;
                    }
                    case PhysicalEquipmentRole.Instrument:
                    {
                        CatalogInstrumentDefaults idf = cat.InstrumentDefaults!;
                        if (idf.Kind == InstrumentMeasurementKind.GaugePressurePa || idf.Kind == InstrumentMeasurementKind.FlowRateM3s)
                        {
                            string nTap = $"N:{eid}";
                            nodes.Add(new HydraulicNodeDefinition(nTap, eq.DisplayName, HydraulicNodeKind.Junction, eq.ElevationM + 0.25, eq.Id));
                            foreach (CatalogPortSpec p in cat.Ports.Where(p => p.NetworkType == PortNetworkType.Water))
                                portToNode[(eid, p.PortId)] = nTap;

                            if (idf.Kind == InstrumentMeasurementKind.GaugePressurePa)
                            {
                                string instId = $"INST:{eid}";
                                instruments.Add(new InstrumentSpec(instId, eq.DisplayName, InstrumentMeasurementKind.GaugePressurePa, nTap, idf.EngineeringUnit, eq.Id));
                                bindings[eid] = new CompiledEquipmentBinding(eid, netId, nTap, null, instId);
                            }
                            else
                            {
                                bindings[eid] = new CompiledEquipmentBinding(eid, netId, nTap, null, null);
                            }
                        }
                        break;
                    }
                }
            }

            // Compile routed water connections into Darcy-Weisbach Pipe links
            foreach (ProjectConnection wc in waterConns)
            {
                if (!groupIds.Contains(wc.FromEquipmentId.Value) || !groupIds.Contains(wc.ToEquipmentId.Value)) continue;
                if (!portToNode.TryGetValue((wc.FromEquipmentId.Value, wc.FromPortId), out string? nFrom)
                    || !portToNode.TryGetValue((wc.ToEquipmentId.Value, wc.ToPortId), out string? nTo))
                {
                    continue;
                }
                if (string.Equals(nFrom, nTo, StringComparison.Ordinal)) continue;

                string linkId = $"P:{wc.ConnectionId}";
                links.Add(new HydraulicLinkDefinition(
                    linkId,
                    $"Pipe {wc.ConnectionId} (DN{wc.NominalDiameterMm}, {wc.CalculatedLengthM:F1}m)",
                    HydraulicLinkKind.Pipe,
                    nFrom, nTo,
                    FromPortId: wc.FromPortId,
                    ToPortId: wc.ToPortId,
                    Pipe: new PipeSpec(wc.CalculatedLengthM, wc.InnerDiameterM, wc.RoughnessM, wc.CalculatedMinorLossK)));

                pipeMap[wc.ConnectionId] = (netId, linkId);

                // Attach FlowMeter instrument if either endpoint is a FlowRateM3s inline instrument
                AttachFlowInstrumentIfApplicable(wc.FromEquipmentId.Value, linkId, netId, catMap, project, instruments, bindings);
                AttachFlowInstrumentIfApplicable(wc.ToEquipmentId.Value, linkId, netId, catMap, project, instruments, bindings);
            }

            // Attach signal-connected LevelTransmitters targeting Tanks in this group
            foreach (ProjectConnection sc in signalConns)
            {
                string? tankEqId = null;
                string? instEqId = null;
                if (groupIds.Contains(sc.FromEquipmentId.Value) && catMap.TryGetValue(sc.FromEquipmentId.Value, out var c1) && c1.PhysicalRole == PhysicalEquipmentRole.Tank)
                {
                    tankEqId = sc.FromEquipmentId.Value;
                    instEqId = sc.ToEquipmentId.Value;
                }
                else if (groupIds.Contains(sc.ToEquipmentId.Value) && catMap.TryGetValue(sc.ToEquipmentId.Value, out var c2) && c2.PhysicalRole == PhysicalEquipmentRole.Tank)
                {
                    tankEqId = sc.ToEquipmentId.Value;
                    instEqId = sc.FromEquipmentId.Value;
                }

                if (tankEqId is not null && instEqId is not null && project.TryGetEquipment(instEqId, out ProjectEquipment instEq))
                {
                    string instId = $"INST:{instEqId}";
                    instruments.Add(new InstrumentSpec(instId, instEq.DisplayName, InstrumentMeasurementKind.TankLevelM, $"N:{tankEqId}", "m", instEq.Id));
                    bindings[instEqId] = new CompiledEquipmentBinding(instEqId, netId, $"N:{tankEqId}", null, instId);
                }
            }

            HydraulicNetworkDefinition netDef = new(netId, $"{project.Name} — {netId}", facId, FluidProperties.IndustrialWater20C, nodes, links, instruments);
            HydraulicTopologyValidationResult val = netDef.ValidateTopology();
            if (!val.IsValid)
            {
                errors.AddRange(val.Errors.Select(e => $"[{netId}] {e}"));
                continue;
            }
            warnings.AddRange(val.Warnings.Select(w => $"[{netId}] {w}"));

            HydraulicNetworkRuntime rt = engine.RegisterNetwork(netDef);
            foreach (var (_, pLinkId) in pumpsWithoutPower)
            {
                if (netDef.TryGetLinkIndex(pLinkId, out int idx)) rt.PumpPowered[idx] = false;
            }

            totalNodes += netDef.Nodes.Count;
            totalLinks += netDef.Links.Count;
        }

        if (groups.Count == 0)
        {
            warnings.Add("Project currently has zero hydraulically simulated equipments.");
        }

        return new ProjectCompilationResult(
            errors.Count == 0,
            errors.Count == 0 ? engine : null,
            bindings,
            pipeMap,
            totalNodes,
            totalLinks,
            errors,
            warnings);
    }

    private static void AttachFlowInstrumentIfApplicable(
        string eqId,
        string pipeLinkId,
        string netId,
        Dictionary<string, CatalogItemDefinition> catMap,
        IndustrialProject project,
        List<InstrumentSpec> instruments,
        Dictionary<string, CompiledEquipmentBinding> bindings)
    {
        if (!catMap.TryGetValue(eqId, out CatalogItemDefinition? cat)
            || cat.PhysicalRole != PhysicalEquipmentRole.Instrument
            || cat.InstrumentDefaults?.Kind != InstrumentMeasurementKind.FlowRateM3s)
        {
            return;
        }

        string instId = $"INST:{eqId}";
        if (instruments.Any(i => i.InstrumentId == instId)) return;
        string name = project.TryGetEquipment(eqId, out ProjectEquipment eq) ? eq.DisplayName : eqId;
        instruments.Add(new InstrumentSpec(instId, name, InstrumentMeasurementKind.FlowRateM3s, pipeLinkId, cat.InstrumentDefaults.EngineeringUnit, new StableId(eqId)));
        bindings[eqId] = new CompiledEquipmentBinding(eqId, netId, $"N:{eqId}", pipeLinkId, instId);
    }

    private static bool IsHydraulicRole(CatalogItemDefinition cat) => cat.PhysicalRole switch
    {
        PhysicalEquipmentRole.Tank or PhysicalEquipmentRole.Reservoir or PhysicalEquipmentRole.Consumer
            or PhysicalEquipmentRole.Pump or PhysicalEquipmentRole.Valve or PhysicalEquipmentRole.Junction => true,
        PhysicalEquipmentRole.Instrument => cat.Ports.Any(p => p.NetworkType == PortNetworkType.Water),
        _ => false
    };
}

// ==================== 2. AUTOMATIC DERIVED BILL OF MATERIALS (BOM) ====================

public enum BomItemCategory
{
    CatalogSimulatedEquipment = 0,
    CatalogStructuralEquipment = 1,
    ProceduralPiping = 2,
    DerivedFittingsAndFlanges = 3
}

public sealed record BomLineItem(
    string CatalogId,
    string CommercialModel,
    string FictionalManufacturer,
    string Family,
    BomItemCategory Category,
    double Quantity,
    string Unit,
    decimal UnitReferencePriceCredits,
    decimal ExtendedReferencePriceCredits,
    int LeadTimeDays);

public sealed record ProjectBomReport(
    string ProjectId,
    string ProjectName,
    long ProjectRevision,
    IReadOnlyList<BomLineItem> Lines,
    decimal TotalFictionalReferenceCostCredits,
    int MaxLeadTimeDays,
    double TotalPipeLengthMeters,
    int TotalEquipmentCount,
    int SimulatedEquipmentCount,
    int StructuralEquipmentCount,
    string Disclaimer);

/// <summary>
/// Derives an exact, deterministic Bill of Materials directly from IndustrialProject.
/// Never double-counts LOD variants and explicitly separates catalog items, procedural piping, and fittings.
/// </summary>
public static class BomGenerator
{
    public static ProjectBomReport Generate(IndustrialProject project, IndustrialCatalog catalog)
    {
        List<BomLineItem> lines = [];
        int simCount = 0;
        int structCount = 0;

        // 1. Group placed equipments by CatalogId (strictly 1 count per logical ProjectEquipment — zero LOD duplication!)
        foreach (var grp in project.Equipments.GroupBy(e => e.CatalogId).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (!catalog.TryGetItem(grp.Key, out CatalogItemDefinition cat)) continue;
            int qty = grp.Count();
            if (cat.IsPhysicallySimulated) simCount += qty;
            else structCount += qty;

            lines.Add(new BomLineItem(
                cat.CatalogId,
                cat.CommercialModel,
                cat.FictionalManufacturer,
                cat.Family,
                cat.IsPhysicallySimulated ? BomItemCategory.CatalogSimulatedEquipment : BomItemCategory.CatalogStructuralEquipment,
                qty,
                "un",
                cat.FictionalPriceCredits,
                cat.FictionalPriceCredits * qty,
                cat.LeadTimeDays));
        }

        // 2. Aggregate procedural pipe lengths by PipeCatalogId (meters)
        double totalPipeLen = 0.0;
        int totalElbows = 0;
        int totalReducers = 0;
        int totalFlangePairs = 0;

        foreach (var pGrp in project.Connections
            .Where(c => c.NetworkType == PortNetworkType.Water)
            .GroupBy(c => c.PipeCatalogId)
            .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            double lenM = pGrp.Sum(c => c.CalculatedLengthM);
            totalPipeLen += lenM;
            totalElbows += pGrp.Sum(c => c.ElbowCount);
            totalReducers += pGrp.Sum(c => c.ReducerCount);
            totalFlangePairs += pGrp.Count() * 2; // 2 flanged ends per hydraulic spool run

            if (catalog.TryGetItem(pGrp.Key, out CatalogItemDefinition pipeCat))
            {
                decimal roundedLen = Math.Round((decimal)lenM, 2);
                lines.Add(new BomLineItem(
                    pipeCat.CatalogId,
                    pipeCat.CommercialModel,
                    pipeCat.FictionalManufacturer,
                    pipeCat.Family,
                    BomItemCategory.ProceduralPiping,
                    Math.Round(lenM, 2),
                    "m",
                    pipeCat.FictionalPriceCredits,
                    Math.Round(pipeCat.FictionalPriceCredits * roundedLen, 2),
                    pipeCat.LeadTimeDays));
            }
        }

        // 3. Derived fittings (90° elbows, flanged joints, concentric reducers)
        AddDerivedFitting(lines, catalog, "cat.fitting.elbow90_dn150", totalElbows);
        AddDerivedFitting(lines, catalog, "cat.fitting.flange_pair_dn150", totalFlangePairs);
        AddDerivedFitting(lines, catalog, "cat.fitting.reducer_dn200_150", totalReducers);

        decimal totalCost = lines.Sum(l => l.ExtendedReferencePriceCredits);
        int maxLead = lines.Count > 0 ? lines.Max(l => l.LeadTimeDays) : 0;

        return new ProjectBomReport(
            project.ProjectId.Value,
            project.Name,
            project.ProjectRevision,
            lines,
            totalCost,
            maxLead,
            Math.Round(totalPipeLen, 2),
            project.Equipments.Count,
            simCount,
            structCount,
            catalog.Disclaimer);
    }

    public static string ExportCsv(ProjectBomReport bom)
    {
        StringBuilder sb = new();
        sb.AppendLine("catalogId,commercialModel,fictionalManufacturer,family,category,quantity,unit,unitRefCredits,extendedRefCredits,leadTimeDays");
        foreach (BomLineItem l in bom.Lines)
        {
            sb.AppendLine(string.Join(",",
                EscapeCsv(l.CatalogId),
                EscapeCsv(l.CommercialModel),
                EscapeCsv(l.FictionalManufacturer),
                EscapeCsv(l.Family),
                l.Category.ToString(),
                l.Quantity.ToString("G", CultureInfo.InvariantCulture),
                EscapeCsv(l.Unit),
                l.UnitReferencePriceCredits.ToString("F2", CultureInfo.InvariantCulture),
                l.ExtendedReferencePriceCredits.ToString("F2", CultureInfo.InvariantCulture),
                l.LeadTimeDays.ToString(CultureInfo.InvariantCulture)));
        }
        return sb.ToString();
    }

    private static void AddDerivedFitting(List<BomLineItem> lines, IndustrialCatalog catalog, string catId, int count)
    {
        if (count <= 0 || !catalog.TryGetItem(catId, out CatalogItemDefinition cat)) return;
        lines.Add(new BomLineItem(
            cat.CatalogId,
            cat.CommercialModel,
            cat.FictionalManufacturer,
            cat.Family,
            BomItemCategory.DerivedFittingsAndFlanges,
            count,
            "un",
            cat.FictionalPriceCredits,
            cat.FictionalPriceCredits * count,
            cat.LeadTimeDays));
    }

    private static string EscapeCsv(string raw) =>
        raw.Contains(',') || raw.Contains('"') ? $"\"{raw.Replace("\"", "\"\"")}\"" : raw;
}

// ==================== 3. DERIVED 2D PROCESS FLOWSHEET (PFD) ====================

public sealed record FlowsheetNode(
    string EquipmentId,
    string DisplayName,
    PhysicalEquipmentRole Role,
    string FacilityId,
    Vec2D Position2D,
    string StatusText,
    string TelemetryShort,
    bool HasAlarm);

public sealed record FlowsheetEdge(
    string ConnectionId,
    string FromEquipmentId,
    string ToEquipmentId,
    PortNetworkType NetworkType,
    int NominalDiameterMm,
    double LengthMeters,
    double LiveFlowM3h,
    bool IsReverseFlow);

public sealed record ProcessFlowsheetGraph(
    string ProjectId,
    long ProjectRevision,
    IReadOnlyList<FlowsheetNode> Nodes,
    IReadOnlyList<FlowsheetEdge> Edges);

/// <summary>
/// Derives a clean 2D Process Flowsheet directly from IndustrialProject + optional live ISC physics results.
/// Respects user 2D layout offsets without ever modifying 3D equipment coordinates.
/// </summary>
public static class ProcessFlowsheetDeriver
{
    public static ProcessFlowsheetGraph Derive(
        IndustrialProject project,
        IndustrialCatalog catalog,
        ProjectCompilationResult? compiled = null,
        IReadOnlyDictionary<string, HydraulicStepResult>? latestResults = null)
    {
        List<ProjectEquipment> relevant = project.Equipments
            .Where(e => catalog.TryGetItem(e.CatalogId, out var c) && c.PhysicalRole != PhysicalEquipmentRole.StructuralOnly)
            .OrderBy(e => e.FacilityId, StringComparer.Ordinal)
            .ThenBy(e => GetLayerOrder(catalog.GetRequired(e.CatalogId).PhysicalRole))
            .ThenBy(e => e.Id.Value, StringComparer.Ordinal)
            .ToList();

        Dictionary<int, int> rowCounterByLayer = new();
        List<FlowsheetNode> nodes = new(relevant.Count);

        foreach (ProjectEquipment eq in relevant)
        {
            CatalogItemDefinition cat = catalog.GetRequired(eq.CatalogId);
            int layer = GetLayerOrder(cat.PhysicalRole);
            rowCounterByLayer.TryGetValue(layer, out int rowIdx);
            rowCounterByLayer[layer] = rowIdx + 1;

            Vec2D autoPos = new(60.0 + layer * 135.0, 48.0 + rowIdx * 76.0);
            Vec2D pos = eq.FlowsheetPosition2D ?? autoPos;

            string status = "Ready";
            string telemetry = cat.PhysicalRole.ToString();
            bool hasAlarm = false;

            if (compiled is not null && latestResults is not null
                && compiled.BindingsByEquipmentId.TryGetValue(eq.Id.Value, out CompiledEquipmentBinding? bind)
                && latestResults.TryGetValue(bind.NetworkId, out HydraulicStepResult? step))
            {
                if (bind.HydraulicNodeId is not null)
                {
                    HydraulicTankResult? tk = step.Tanks.FirstOrDefault(t => t.NodeId == bind.HydraulicNodeId);
                    if (tk is not null)
                    {
                        status = tk.IsEmpty ? "EMPTY" : (tk.StepOverflowVolumeM3 > 1e-6 ? "OVERFLOW" : "OK");
                        telemetry = $"{tk.FillFraction * 100:F0}% ({tk.VolumeM3:F1}m³)";
                        hasAlarm = tk.IsEmpty || tk.StepOverflowVolumeM3 > 1e-6;
                    }
                    else
                    {
                        HydraulicNodeResult? nd = step.Nodes.FirstOrDefault(n => n.NodeId == bind.HydraulicNodeId);
                        if (nd is not null)
                        {
                            telemetry = $"{UnitConversions.PaToBar(nd.GaugePressurePa):F2} bar";
                            status = nd.UnmetDemandM3s > 1e-6 ? "UNMET" : "OK";
                            hasAlarm = nd.UnmetDemandM3s > 1e-6;
                        }
                    }
                }
                else if (bind.HydraulicLinkId is not null)
                {
                    HydraulicLinkResult? lk = step.Links.FirstOrDefault(l => l.LinkId == bind.HydraulicLinkId);
                    if (lk is not null)
                    {
                        telemetry = $"{UnitConversions.FlowM3sToM3h(lk.FlowRateM3s):F1} m³/h";
                        status = lk.IsTopologicallyOpen ? "OPEN" : "CLOSED";
                        hasAlarm = step.Alarms.Any(a => a.EntityId == lk.LinkId && a.Severity >= HydraulicAlarmSeverity.Warning);
                    }
                }
            }

            nodes.Add(new FlowsheetNode(eq.Id.Value, eq.DisplayName, cat.PhysicalRole, eq.FacilityId, pos, status, telemetry, hasAlarm));
        }

        List<FlowsheetEdge> edges = new(project.Connections.Count);
        foreach (ProjectConnection conn in project.Connections)
        {
            double flowM3h = 0.0;
            bool rev = false;
            if (compiled is not null && latestResults is not null
                && compiled.PipeLinkByConnectionId.TryGetValue(conn.ConnectionId, out var pRef)
                && latestResults.TryGetValue(pRef.NetworkId, out HydraulicStepResult? step))
            {
                HydraulicLinkResult? lk = step.Links.FirstOrDefault(l => l.LinkId == pRef.LinkId);
                if (lk is not null)
                {
                    flowM3h = UnitConversions.FlowM3sToM3h(lk.FlowRateM3s);
                    rev = lk.IsReverseFlow;
                }
            }

            edges.Add(new FlowsheetEdge(
                conn.ConnectionId, conn.FromEquipmentId.Value, conn.ToEquipmentId.Value,
                conn.NetworkType, conn.NominalDiameterMm, conn.CalculatedLengthM, flowM3h, rev));
        }

        return new ProcessFlowsheetGraph(project.ProjectId.Value, project.ProjectRevision, nodes, edges);
    }

    private static int GetLayerOrder(PhysicalEquipmentRole role) => role switch
    {
        PhysicalEquipmentRole.Reservoir => 0,
        PhysicalEquipmentRole.Tank => 0,
        PhysicalEquipmentRole.PowerSource => 0,
        PhysicalEquipmentRole.Pump => 1,
        PhysicalEquipmentRole.Valve => 2,
        PhysicalEquipmentRole.Junction => 2,
        PhysicalEquipmentRole.Instrument => 3,
        PhysicalEquipmentRole.Consumer => 4,
        _ => 3
    };
}

// ==================== 4. DETERMINISTIC ENGINEERING ASSISTANT ====================

public enum DiagnosticSeverity
{
    Info = 0,
    Warning = 1,
    BlockingError = 2
}

public enum DiagnosticOrigin
{
    TopologicalStatic = 0,
    LiveSimulationPhysics = 1
}

public sealed record EngineeringDiagnostic(
    string Code,
    DiagnosticSeverity Severity,
    DiagnosticOrigin Origin,
    string? TargetEquipmentId,
    string MessagePt,
    string MessageEn,
    string SuggestionPt,
    string SuggestionEn);

public sealed record EngineeringAssistantReport(
    int InfoCount,
    int WarningCount,
    int BlockingErrorCount,
    bool IsReadyToSimulate,
    IReadOnlyList<EngineeringDiagnostic> Diagnostics);

/// <summary>
/// Deterministic Engineering Assistant separating topological/static checks from live ISC physics checks.
/// Provides clickable navigation targets (TargetEquipmentId); explicitly not a real engineering certification tool.
/// </summary>
public static class EngineeringAssistant
{
    public static EngineeringAssistantReport Analyze(
        IndustrialProject project,
        IndustrialCatalog catalog,
        ProjectCompilationResult? compiled = null,
        IReadOnlyDictionary<string, HydraulicStepResult>? latestResults = null,
        bool skipSpatialOverlapCheck = false)
    {
        List<EngineeringDiagnostic> list = [];

        if (project.Equipments.Count == 0)
        {
            list.Add(new("EMPTY_PROJECT", DiagnosticSeverity.Info, DiagnosticOrigin.TopologicalStatic, null,
                "Projeto vazio: selecione equipamentos no Catálogo para começar a construir.",
                "Empty project: select equipment from the Catalog to start building.",
                "Posicione ao menos um Tanque ou Reservatório e conecte tubulações.",
                "Place at least one Tank or Reservoir and route connecting pipes."));
            return Summarize(list);
        }

        // Map occupied ports
        HashSet<(string EqId, string PortId)> connectedPorts = [];
        HashSet<string> poweredEquipIds = new(StringComparer.Ordinal);
        bool hasPowerPanel = false;
        int fixedBoundaryCount = 0;

        foreach (ProjectConnection c in project.Connections)
        {
            connectedPorts.Add((c.FromEquipmentId.Value, c.FromPortId));
            connectedPorts.Add((c.ToEquipmentId.Value, c.ToPortId));
            if (c.NetworkType == PortNetworkType.Power)
            {
                poweredEquipIds.Add(c.FromEquipmentId.Value);
                poweredEquipIds.Add(c.ToEquipmentId.Value);
            }
            if (c.ReducerCount > 0)
            {
                list.Add(new("DIAMETER_MISMATCH_REDUCER", DiagnosticSeverity.Info, DiagnosticOrigin.TopologicalStatic, c.FromEquipmentId.Value,
                    $"Conexão '{c.ConnectionId}' usa DN{c.NominalDiameterMm} com {c.ReducerCount} redução(ões) automática(s).",
                    $"Connection '{c.ConnectionId}' uses DN{c.NominalDiameterMm} with {c.ReducerCount} auto-inserted reducer(s).",
                    "Alinhe o diâmetro da tubulação às portas se desejar reduzir perdas localizadas.",
                    "Match pipe DN to equipment nozzles to reduce local minor losses."));
            }
        }

        foreach (ProjectEquipment eq in project.Equipments)
        {
            if (!catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat))
            {
                list.Add(new("UNKNOWN_CATALOG", DiagnosticSeverity.BlockingError, DiagnosticOrigin.TopologicalStatic, eq.Id.Value,
                    $"Equipamento '{eq.DisplayName}' possui catálogo inválido '{eq.CatalogId}'.",
                    $"Equipment '{eq.DisplayName}' references invalid catalog '{eq.CatalogId}'.",
                    "Remova ou substitua o equipamento.", "Remove or replace the equipment."));
                continue;
            }

            if (cat.PhysicalRole is PhysicalEquipmentRole.Tank or PhysicalEquipmentRole.Reservoir) fixedBoundaryCount++;
            if (cat.PhysicalRole == PhysicalEquipmentRole.PowerSource) hasPowerPanel = true;

            // Check disconnected hydraulic ports
            List<CatalogPortSpec> waterPorts = cat.Ports.Where(p => p.NetworkType == PortNetworkType.Water).ToList();
            if (waterPorts.Count > 0)
            {
                int connectedWater = waterPorts.Count(p => connectedPorts.Contains((eq.Id.Value, p.PortId)));
                if (connectedWater == 0)
                {
                    list.Add(new("DISCONNECTED_EQUIPMENT", DiagnosticSeverity.Warning, DiagnosticOrigin.TopologicalStatic, eq.Id.Value,
                        $"'{eq.DisplayName}' está desconectado hidraulicamente ({waterPorts.Count} porta(s) livre(s)).",
                        $"'{eq.DisplayName}' is hydraulically disconnected ({waterPorts.Count} open port(s)).",
                        "Use a ferramenta Conectar Portas para interligá-lo à rede.",
                        "Use the Connect Ports tool to connect it to the network."));
                }
                else if ((cat.PhysicalRole == PhysicalEquipmentRole.Pump || cat.PhysicalRole == PhysicalEquipmentRole.Valve) && connectedWater < 2)
                {
                    list.Add(new("OPEN_INLINE_PORT", DiagnosticSeverity.Warning, DiagnosticOrigin.TopologicalStatic, eq.Id.Value,
                        $"'{eq.DisplayName}' possui porta de entrada ou saída sem tubulação conectada.",
                        $"'{eq.DisplayName}' has an unconnected suction/discharge or inlet/outlet port.",
                        "Conecte ambas as portas para permitir escoamento contínuo.",
                        "Connect both ports to allow continuous flow."));
                }
            }

            if (cat.PhysicalRole == PhysicalEquipmentRole.Pump)
            {
                bool explicitNoPower = eq.Parameters.PumpPowered.HasValue && !eq.Parameters.PumpPowered.Value;
                if (explicitNoPower)
                {
                    list.Add(new("PUMP_NO_POWER", DiagnosticSeverity.Warning, DiagnosticOrigin.TopologicalStatic, eq.Id.Value,
                        $"Bomba '{eq.DisplayName}' está com alimentação elétrica desligada.",
                        $"Pump '{eq.DisplayName}' has electrical power disabled.",
                        "Ative a alimentação elétrica nas propriedades ou no painel operacional.",
                        "Enable electrical power in properties or the operational panel."));
                }
                else if (hasPowerPanel && !poweredEquipIds.Contains(eq.Id.Value))
                {
                    list.Add(new("PUMP_UNWIRED_POWER", DiagnosticSeverity.Info, DiagnosticOrigin.TopologicalStatic, eq.Id.Value,
                        $"Bomba '{eq.DisplayName}' não possui cabo conectado ao CCM/VFD (usando energia de bancada).",
                        $"Pump '{eq.DisplayName}' is not cabled to an MCC/VFD panel (using bench power).",
                        "Conecte a porta 'power_in' a um Painel CCM ou Inversor VFD.",
                        "Connect 'power_in' port to an MCC Panel or VFD Drive."));
                }
            }

            // Check overlap warning (skipped during live Test Mode ticks to eliminate O(N^2) runtime spikes!)
            if (!skipSpatialOverlapCheck && PortCompatibilityAndRouter.CheckEquipmentOverlap(project, catalog, eq.CatalogId, eq.Transform.Position, eq.Id.Value, out string? otherName))
            {
                list.Add(new("VISUAL_OVERLAP", DiagnosticSeverity.Warning, DiagnosticOrigin.TopologicalStatic, eq.Id.Value,
                    $"Sobreposição espacial próxima entre '{eq.DisplayName}' e '{otherName}'.",
                    $"Spatial overlap proximity between '{eq.DisplayName}' and '{otherName}'.",
                    "Afaste os equipamentos usando a ferramenta Mover.", "Separate equipments using the Move tool."));
            }
        }

        // M4 Automation integrity check: never allow FBD programs silently bound to deleted equipments!
        foreach (FbdProgramDefinition prog in project.Programs)
        {
            if (!string.IsNullOrWhiteSpace(prog.BoundControllerId) && !project.TryGetEquipment(prog.BoundControllerId, out _))
            {
                list.Add(new("ORPHAN_AUTOMATION_PROGRAM", DiagnosticSeverity.Warning, DiagnosticOrigin.TopologicalStatic, null,
                    $"Programa FBD '{prog.Name}' está vinculado a um CLP removido ('{prog.BoundControllerId}').",
                    $"FBD program '{prog.Name}' is bound to a removed PLC ('{prog.BoundControllerId}').",
                    "Associe o programa a um CLP existente ou remova-o.", "Bind the program to an active PLC or remove it."));
            }

            foreach (FbdBlockNode b in prog.Blocks)
            {
                CheckProgramTagReference(project, prog, b, b.Parameters.TagId, list);
                CheckProgramTagReference(project, prog, b, b.Parameters.SecondaryTagId, list);
            }
        }

        if (fixedBoundaryCount == 0 && project.Equipments.Any(e => catalog.TryGetItem(e.CatalogId, out var c) && c.IsPhysicallySimulated))
        {
            list.Add(new("NO_BOUNDARY_HEAD", DiagnosticSeverity.BlockingError, DiagnosticOrigin.TopologicalStatic, project.Equipments[0].Id.Value,
                "A instalação não possui nenhum Tanque ou Reservatório (condição de contorno de carga fixa).",
                "Installation lacks any Tank or Reservoir fixed-head boundary condition.",
                "Adicione ao menos um Tanque ou Reservatório Externo para referenciar a pressão da rede.",
                "Add at least one Tank or External Reservoir to establish a hydraulic head reference."));
        }

        if (compiled is not null)
        {
            foreach (string err in compiled.Errors)
            {
                list.Add(new("COMPILE_ERROR", DiagnosticSeverity.BlockingError, DiagnosticOrigin.TopologicalStatic, null, err, err,
                    "Corrija os parâmetros inválidos antes de iniciar o Modo de Teste.",
                    "Fix invalid parameters before starting Test Mode."));
            }
        }

        // Simulation-dependent diagnostics (strictly tagged LiveSimulationPhysics!)
        if (latestResults is not null && compiled is not null)
        {
            Dictionary<string, string> nodeOrLinkToEq = new(StringComparer.Ordinal);
            foreach (var kv in compiled.BindingsByEquipmentId)
            {
                if (kv.Value.HydraulicNodeId is not null) nodeOrLinkToEq[kv.Value.HydraulicNodeId] = kv.Key;
                if (kv.Value.HydraulicLinkId is not null) nodeOrLinkToEq[kv.Value.HydraulicLinkId] = kv.Key;
            }

            foreach (HydraulicStepResult r in latestResults.Values)
            {
                if (!r.Converged)
                {
                    list.Add(new("SOLVER_CONVERGENCE_FAIL", DiagnosticSeverity.BlockingError, DiagnosticOrigin.LiveSimulationPhysics, null,
                        $"Rede '{r.NetworkId}' falhou em convergir e foi pausada com segurança.",
                        $"Network '{r.NetworkId}' failed to converge and was safely halted.",
                        "Verifique válvulas fechadas, elevações ou curvas de bomba incompatíveis.",
                        "Inspect closed valves, excessive elevations, or incompatible pump curves."));
                }

                foreach (HydraulicAlarm alarm in r.Alarms)
                {
                    nodeOrLinkToEq.TryGetValue(alarm.EntityId, out string? eqId);
                    DiagnosticSeverity sev = alarm.Severity switch
                    {
                        HydraulicAlarmSeverity.Critical => DiagnosticSeverity.BlockingError,
                        HydraulicAlarmSeverity.Warning => DiagnosticSeverity.Warning,
                        _ => DiagnosticSeverity.Info
                    };
                    list.Add(new($"SIM_{alarm.Code}", sev, DiagnosticOrigin.LiveSimulationPhysics, eqId,
                        $"[Simulação] {alarm.Message}",
                        $"[Simulation] {alarm.Message}",
                        "Verifique abertura de válvulas, curva/velocidade da bomba e nível dos tanques.",
                        "Check valve openings, pump curve/speed, and tank levels."));
                }
            }
        }

        return Summarize(list);
    }

    private static void CheckProgramTagReference(
        IndustrialProject project,
        FbdProgramDefinition prog,
        FbdBlockNode block,
        string? tagId,
        List<EngineeringDiagnostic> list)
    {
        if (string.IsNullOrWhiteSpace(tagId)) return;
        int dot = tagId.LastIndexOf('.');
        if (dot <= 0) return;
        string equipPrefix = tagId[..dot];
        // Ignore pure internal/user tags (int.*, sp.*, var.*)
        if (equipPrefix.StartsWith("int", StringComparison.OrdinalIgnoreCase)
            || equipPrefix.StartsWith("sp", StringComparison.OrdinalIgnoreCase)
            || equipPrefix.StartsWith("var", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        if (!project.TryGetEquipment(equipPrefix, out _))
        {
            list.Add(new("BROKEN_AUTOMATION_TAG_REF", DiagnosticSeverity.BlockingError, DiagnosticOrigin.TopologicalStatic, prog.BoundControllerId,
                $"Bloco '{block.Label}' no programa '{prog.Name}' referencia equipamento removido ('{tagId}').",
                $"Block '{block.Label}' in program '{prog.Name}' references missing equipment ('{tagId}').",
                "Atualize a tag no Editor FBD ou restaure o equipamento.",
                "Remap the tag in the FBD Editor or restore the equipment."));
        }
    }

    private static EngineeringAssistantReport Summarize(List<EngineeringDiagnostic> list)
    {
        int info = list.Count(d => d.Severity == DiagnosticSeverity.Info);
        int warn = list.Count(d => d.Severity == DiagnosticSeverity.Warning);
        int err = list.Count(d => d.Severity == DiagnosticSeverity.BlockingError);
        return new(info, warn, err, err == 0, list);
    }
}

// ==================== 5. PROJECT -> M4 AUTOMATION + M2 ISC CO-SIMULATION COMPILER ====================

public sealed record ProjectAutomationCompilationResult(
    bool HydraulicSucceeded,
    bool AllControllersCompiled,
    ProjectCompilationResult HydraulicCompilation,
    AutomationExecutionEngine? AutomationEngine,
    IReadOnlyDictionary<string, IReadOnlyList<ProgramCompileDiagnostic>> ControllerDiagnostics);

/// <summary>
/// Compiles an IndustrialProject containing both hydraulic equipment and virtual PLCs + FBD programs
/// into a coupled deterministic AutomationExecutionEngine + HydraulicSimulationEngine co-simulator.
/// </summary>
public static class ProjectToAutomationCompiler
{
    public static ProjectAutomationCompilationResult CompileAll(
        IndustrialProject project,
        IndustrialCatalog catalog,
        ulong seed = 20261127UL,
        double tickDtSeconds = 0.5)
    {
        ProjectCompilationResult hyd = ProjectToHydraulicCompiler.Compile(project, catalog, seed, tickDtSeconds);
        Dictionary<string, IReadOnlyList<ProgramCompileDiagnostic>> ctrlDiags = new(StringComparer.Ordinal);

        if (!hyd.Succeeded || hyd.Engine is null)
        {
            return new(false, false, hyd, null, ctrlDiags);
        }

        AutomationExecutionEngine auto = new();
        auto.BindToCompiledProject(project, catalog, hyd);

        // Register any custom internal/setpoint variables referenced in project programs (int.*, sp.*, var.*)
        foreach (FbdProgramDefinition prog in project.Programs)
        {
            foreach (FbdBlockNode b in prog.Blocks)
            {
                EnsureInternalTagRegistered(b.Parameters.TagId, auto.Registry);
                EnsureInternalTagRegistered(b.Parameters.SecondaryTagId, auto.Registry);
            }
        }

        bool allPlcOk = true;
        foreach (ProjectEquipment eq in project.Equipments.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
        {
            if (!catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat)
                || cat.PhysicalRole != PhysicalEquipmentRole.Controller
                || cat.ControllerDefaults is null)
            {
                continue;
            }

            FbdProgramDefinition prog = project.FindProgramForController(eq.Id.Value)
                ?? new FbdProgramDefinition($"prog.{eq.Id.Value}", $"{eq.DisplayName} Logic", boundControllerId: eq.Id.Value);

            VirtualControllerRuntime ctrl = new(eq.Id.Value, eq.DisplayName, cat.ControllerDefaults.ToHardwareSpec(), prog);
            if (project.ControllerConfigs.TryGetValue(eq.Id.Value, out ControllerProjectConfig? cfg))
            {
                ctrl.ScanHz = Math.Clamp(cfg.ScanHz, 0.25, ctrl.Hardware.MaxScanHz);
                ctrl.RunState = cfg.InitialRunState;
                ctrl.OperationMode = cfg.InitialMode;
                ctrl.StopPolicy = cfg.StopPolicy;
            }

            FbdCompileResult cRes = ctrl.TryCompileAndPromote(prog, auto.Registry, resetMemory: true);
            ctrlDiags[eq.Id.Value] = cRes.Diagnostics;
            if (!cRes.Succeeded)
            {
                allPlcOk = false;
                ctrl.RunState = PlcRunState.Fault;
                ctrl.LastFaultReason = "PROGRAM_INVALID";
            }

            auto.AddController(ctrl);
        }

        return new(true, allPlcOk, hyd, auto, ctrlDiags);
    }

    private static void EnsureInternalTagRegistered(string? tagId, SignalRegistry reg)
    {
        if (string.IsNullOrWhiteSpace(tagId) || reg.TryGetIndex(tagId, out _)) return;
        if (tagId.StartsWith("int.bool.", StringComparison.OrdinalIgnoreCase))
            reg.RegisterTag(new SignalTagDefinition(tagId, tagId, SignalDataType.Bool, SignalCategory.InternalVariable, "", null, null, SignalValue.FromBool(false), SignalValue.FromBool(false)));
        else if (tagId.StartsWith("int.int.", StringComparison.OrdinalIgnoreCase))
            reg.RegisterTag(new SignalTagDefinition(tagId, tagId, SignalDataType.Int, SignalCategory.InternalVariable, "", null, null, SignalValue.FromInt(0), SignalValue.FromInt(0)));
        else if (tagId.StartsWith("int.", StringComparison.OrdinalIgnoreCase) || tagId.StartsWith("var.", StringComparison.OrdinalIgnoreCase))
            reg.RegisterTag(new SignalTagDefinition(tagId, tagId, SignalDataType.Real, SignalCategory.InternalVariable, "", null, null, SignalValue.FromReal(0.0), SignalValue.FromReal(0.0)));
        else if (tagId.StartsWith("sp.", StringComparison.OrdinalIgnoreCase))
            reg.RegisterTag(new SignalTagDefinition(tagId, tagId, SignalDataType.Real, SignalCategory.Setpoint, "", null, null, SignalValue.FromReal(50.0), SignalValue.FromReal(50.0)));
    }
}
