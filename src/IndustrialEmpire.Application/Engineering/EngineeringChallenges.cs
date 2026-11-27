using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Application.Engineering;

public enum EngineeringChallengeId
{
    C01_TankToTankTransfer = 1,
    C02_PumpSelectionForDemand = 2,
    C03_BranchedMultiConsumer = 3,
    C04_PipeDiameterComparison = 4,
    C05_ParallelPumpsWithCheckValves = 5
}

public sealed record EngineeringChallengeDefinition(
    EngineeringChallengeId Id,
    string Code,
    string TitlePt,
    string TitleEn,
    string BriefPt,
    string BriefEn,
    string TipPt,
    string TipEn);

public sealed record ChallengeCriterionResult(
    string LabelPt,
    string LabelEn,
    bool Passed,
    string MeasuredText);

public sealed record ChallengeEvaluationResult(
    EngineeringChallengeId ChallengeId,
    bool AllPassed,
    IReadOnlyList<ChallengeCriterionResult> Criteria,
    string SummaryPt,
    string SummaryEn);

/// <summary>
/// Five open-ended M3 Engineering Challenges with optional starter sites and physical/topological evaluators.
/// Never enforces a single scripted placement; any physically valid player design meeting the engineering goals passes.
/// </summary>
public static class EngineeringChallengeLibrary
{
    public static IReadOnlyList<EngineeringChallengeDefinition> All { get; } =
    [
        new(
            EngineeringChallengeId.C01_TankToTankTransfer, "C01",
            "1. Transferência Tanque a Tanque",
            "1. Tank-to-Tank Transfer",
            "Projete uma instalação que transfira ao menos 2,0 m³ de água de um tanque de alimentação para um tanque receptor com conservação de massa.",
            "Design a plant that transfers at least 2.0 m³ of water from a feed tank to a receiver tank with conserved mass.",
            "Use dois tanques (por gravidade com elevação diferente ou com uma bomba centrífuga + válvula aberta) e conecte saída→entrada.",
            "Place two tanks (gravity via elevation difference or a centrifugal pump + open valve) and route outlet→inlet piping."),
        new(
            EngineeringChallengeId.C02_PumpSelectionForDemand, "C02",
            "2. Seleção de Bomba para Demanda de Processo",
            "2. Pump Selection for Process Demand",
            "Atenda um Consumidor de Processo (≥ 45 m³/h) com entrega efetiva ≥ 95% sob pressão requerida, escolhendo livremente bomba e tubulação.",
            "Supply a Process Consumer (≥ 45 m³/h) achieving ≥ 95% delivered demand at required pressure using your choice of pump and piping.",
            "Compare HCP-45, HCP-90 e HCP-140H no Catálogo; observe vazão nominal, altura manométrica e consumo elétrico.",
            "Compare HCP-45, HCP-90, and HCP-140H in the Catalog; check rated flow, head, and electrical power draw."),
        new(
            EngineeringChallengeId.C03_BranchedMultiConsumer, "C03",
            "3. Distribuição Ramificada Multi-Consumidor",
            "3. Branched Multi-Consumer Distribution",
            "Construa uma rede ramificada (com Tê/Manifold) alimentando ao menos 2 Consumidores de Processo simultaneamente com ≥ 90% da demanda atendida.",
            "Build a branched network (with a Tee/Manifold) feeding at least 2 Process Consumers simultaneously with ≥ 90% total demand met.",
            "Use um Tê Distribuidor (TEE-150) na descarga da bomba ou do reservatório para dividir a linha para dois consumidores.",
            "Use a Distribution Tee (TEE-150) downstream of your pump or reservoir to branch the main to two consumers."),
        new(
            EngineeringChallengeId.C04_PipeDiameterComparison, "C04",
            "4. Otimização de Diâmetro (DN100 vs DN150/DN200)",
            "4. Pipe Diameter Optimization (DN100 vs DN150/DN200)",
            "Reduza a perda de carga hidráulica em uma linha longa mantendo vazão ≥ 40 m³/h e perda total nas tubulações ≤ 4,5 m.",
            "Reduce hydraulic friction loss in a long transfer line while maintaining flow ≥ 40 m³/h and total pipe headloss ≤ 4.5 m.",
            "No projeto inicial com DN100 a perda Darcy-Weisbach é alta; troque a linha para DN150 ou DN200 (ou Inox 316L) e compare.",
            "The starter DN100 line suffers high Darcy-Weisbach friction; upgrade pipes to DN150/DN200 (or SS316) and compare."),
        new(
            EngineeringChallengeId.C05_ParallelPumpsWithCheckValves, "C05",
            "5. Bombas em Paralelo com Retenção",
            "5. Parallel Pumps with Check Valves",
            "Instale ao menos 2 bombas em paralelo, cada uma com válvula de retenção (VCK-150), entregando ≥ 85 m³/h ao processo sem fluxo reverso.",
            "Install at least 2 pumps in parallel, each protected by a check valve (VCK-150), delivering ≥ 85 m³/h with zero reverse flow.",
            "Use Tês Distribuidores na sucção e na descarga para ligar duas bombas em paralelo com retenção na descarga de cada uma.",
            "Use Distribution Tees on suction and discharge headers to run two pumps in parallel with a check valve on each discharge.")
    ];

    public static EngineeringChallengeDefinition GetDefinition(EngineeringChallengeId id) =>
        All.First(c => c.Id == id);

    /// <summary>
    /// Creates an optional starter project for a challenge (players are equally free to solve from an empty project!).
    /// </summary>
    public static IndustrialProject CreateStarterProject(EngineeringChallengeId id, IndustrialCatalog catalog)
    {
        IndustrialProject proj = IndustrialProject.CreateEmpty($"Desafio {GetDefinition(id).Code} — {GetDefinition(id).TitlePt}");
        TransactionalProjectEditor ed = new(proj, catalog);

        switch (id)
        {
            case EngineeringChallengeId.C01_TankToTankTransfer:
            {
                ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-8, 0, 0)), "TK-Alimentação",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 16.0)));
                ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(8, 0, 0)), "TK-Recepção",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 2.0)));
                break;
            }
            case EngineeringChallengeId.C02_PumpSelectionForDemand:
            {
                ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(-10, 0, 0)), "TK-Suprimento",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 34.0)));
                ed.Execute(new AddEquipmentCommand("cat.boundary.process_consumer", "FAC-01", new SpatialTransform(new Vec3D(10, 4.0, 0)), "Consumidor-Processo",
                    new EquipmentParameterOverrides(ConsumerDemandM3s: 0.015, ConsumerRequiredPressurePa: 140_000.0)));
                break;
            }
            case EngineeringChallengeId.C03_BranchedMultiConsumer:
            {
                ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(-12, 0, 0)), "TK-Principal",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 36.0)));
                ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-5, 0, 0)), "P-01"));
                ed.Execute(new AddEquipmentCommand("cat.boundary.process_consumer", "FAC-01", new SpatialTransform(new Vec3D(10, 0, -5)), "Consumidor-A",
                    new EquipmentParameterOverrides(ConsumerDemandM3s: 0.010, ConsumerRequiredPressurePa: 110_000.0)));
                ed.Execute(new AddEquipmentCommand("cat.boundary.process_consumer", "FAC-01", new SpatialTransform(new Vec3D(10, 0, 5)), "Consumidor-B",
                    new EquipmentParameterOverrides(ConsumerDemandM3s: 0.010, ConsumerRequiredPressurePa: 110_000.0)));
                break;
            }
            case EngineeringChallengeId.C04_PipeDiameterComparison:
            {
                // Starter deliberately built with undersized DN100 over a long 28 m distance so player sees high friction and upgrades it!
                var t1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(-14, 0, 0)), "TK-Origem",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 35.0)));
                var p1 = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-8, 0, 0)), "P-Transferência"));
                var t2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(18, 0, 10)), "TK-Destino",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 4.0)));
                ed.Execute(new CreateConnectionCommand(t1.AffectedEntityId!, "outlet", p1.AffectedEntityId!, "suction", "cat.pipe.steel_dn100"));
                ed.Execute(new CreateConnectionCommand(p1.AffectedEntityId!, "discharge", t2.AffectedEntityId!, "inlet", "cat.pipe.steel_dn100"));
                break;
            }
            case EngineeringChallengeId.C05_ParallelPumpsWithCheckValves:
            {
                ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(-14, 0, 0)), "TK-Sucção",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 38.0)));
                ed.Execute(new AddEquipmentCommand("cat.boundary.process_consumer", "FAC-01", new SpatialTransform(new Vec3D(14, 2.0, 0)), "Processo-Alta-Vazão",
                    new EquipmentParameterOverrides(ConsumerDemandM3s: 0.028, ConsumerRequiredPressurePa: 130_000.0)));
                break;
            }
        }

        ed.ClearHistory();
        return proj;
    }

    /// <summary>
    /// Evaluates any player-built project against the engineering challenge criteria using real M2 ISC simulation.
    /// </summary>
    public static ChallengeEvaluationResult Evaluate(
        EngineeringChallengeId challengeId,
        IndustrialProject project,
        IndustrialCatalog catalog,
        int evaluationTicks = 60,
        double tickDtSeconds = 0.5)
    {
        ProjectCompilationResult comp = ProjectToHydraulicCompiler.Compile(project, catalog, seed: 20260301UL, tickDtSeconds: tickDtSeconds);
        List<ChallengeCriterionResult> criteria = [];

        if (!comp.Succeeded || comp.Engine is null || comp.Engine.Networks.Count == 0)
        {
            criteria.Add(new("Topologia hidráulica válida", "Valid hydraulic topology", false,
                comp.Errors.Count > 0 ? comp.Errors[0] : "No hydraulic networks"));
            return new(challengeId, false, criteria,
                "Instalação ainda não compila para o motor hidráulico ISC.",
                "Installation does not compile into the ISC hydraulic engine yet.");
        }

        // Record initial tank volumes before stepping
        Dictionary<string, double> initialTankVols = new(StringComparer.Ordinal);
        foreach (HydraulicNetworkRuntime rt in comp.Engine.Networks)
        {
            for (int i = 0; i < rt.Definition.Nodes.Count; i++)
            {
                if (rt.Definition.Nodes[i].Kind == HydraulicNodeKind.Tank)
                {
                    initialTankVols[rt.Definition.Nodes[i].NodeId] = rt.TankVolumesM3[i];
                }
            }
        }

        IReadOnlyDictionary<string, HydraulicStepResult>? lastSteps = null;
        bool allConverged = true;
        bool allMassConserved = true;
        for (int t = 0; t < evaluationTicks; t++)
        {
            lastSteps = comp.Engine.StepOneTick();
            foreach (HydraulicStepResult r in lastSteps.Values)
            {
                if (!r.Converged) allConverged = false;
                if (!r.Audit.MassConservedWithinTolerance) allMassConserved = false;
            }
        }

        criteria.Add(new("Convergência & Balanço de Massa", "Convergence & Mass Balance", allConverged && allMassConserved,
            allConverged && allMassConserved ? "PASS" : "FAIL"));

        switch (challengeId)
        {
            case EngineeringChallengeId.C01_TankToTankTransfer:
            {
                int tankCount = project.Equipments.Count(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Tank);
                double maxGainM3 = 0.0;
                double maxLossM3 = 0.0;
                foreach (HydraulicNetworkRuntime rt in comp.Engine.Networks)
                {
                    for (int i = 0; i < rt.Definition.Nodes.Count; i++)
                    {
                        if (rt.Definition.Nodes[i].Kind != HydraulicNodeKind.Tank) continue;
                        double delta = rt.TankVolumesM3[i] - initialTankVols[rt.Definition.Nodes[i].NodeId];
                        if (delta > maxGainM3) maxGainM3 = delta;
                        if (-delta > maxLossM3) maxLossM3 = -delta;
                    }
                }
                criteria.Add(new("Mínimo 2 tanques instalados", "At least 2 tanks installed", tankCount >= 2, $"{tankCount} tanques"));
                criteria.Add(new("Transferência efetiva ≥ 2,0 m³", "Net transfer ≥ 2.0 m³", maxGainM3 >= 2.0 && maxLossM3 >= 2.0, $"+{maxGainM3:F2} m³"));
                break;
            }
            case EngineeringChallengeId.C02_PumpSelectionForDemand:
            {
                int pumpCount = project.Equipments.Count(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
                double reqM3h = 0.0, delM3h = 0.0, powerKw = 0.0;
                foreach (HydraulicStepResult r in lastSteps!.Values)
                {
                    foreach (HydraulicNodeResult n in r.Nodes)
                    {
                        if (n.Kind == HydraulicNodeKind.Consumer)
                        {
                            reqM3h += UnitConversions.FlowM3sToM3h(n.RequestedDemandM3s);
                            delM3h += UnitConversions.FlowM3sToM3h(n.DeliveredDemandM3s);
                        }
                    }
                    powerKw += r.Links.Sum(l => l.ElectricalPowerW) / 1000.0;
                }
                double ratio = reqM3h > 1e-6 ? delM3h / reqM3h : 0.0;
                criteria.Add(new("Bomba instalada e operando", "Pump installed & running", pumpCount >= 1 && powerKw > 0.1, $"{powerKw:F2} kW"));
                criteria.Add(new("Demanda atendida ≥ 45 m³/h (≥ 95%)", "Delivered ≥ 45 m³/h (≥ 95%)", delM3h >= 45.0 && ratio >= 0.95, $"{delM3h:F1}/{reqM3h:F1} m³/h ({ratio * 100:F0}%)"));
                break;
            }
            case EngineeringChallengeId.C03_BranchedMultiConsumer:
            {
                int consumers = project.Equipments.Count(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Consumer);
                int tees = project.Equipments.Count(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Junction);
                double reqM3h = 0.0, delM3h = 0.0;
                int satisfiedConsumers = 0;
                foreach (HydraulicStepResult r in lastSteps!.Values)
                {
                    foreach (HydraulicNodeResult n in r.Nodes.Where(x => x.Kind == HydraulicNodeKind.Consumer))
                    {
                        reqM3h += UnitConversions.FlowM3sToM3h(n.RequestedDemandM3s);
                        delM3h += UnitConversions.FlowM3sToM3h(n.DeliveredDemandM3s);
                        if (n.RequestedDemandM3s > 1e-6 && (n.DeliveredDemandM3s / n.RequestedDemandM3s) >= 0.90)
                            satisfiedConsumers++;
                    }
                }
                double ratio = reqM3h > 1e-6 ? delM3h / reqM3h : 0.0;
                criteria.Add(new("Rede ramificada (≥ 1 Tê + ≥ 2 Consumidores)", "Branched network (≥ 1 Tee + ≥ 2 Consumers)", tees >= 1 && consumers >= 2, $"{tees} Tê(s), {consumers} Consum."));
                criteria.Add(new("Entrega simultânea ≥ 90% nos consumidores", "Simultaneous ≥ 90% delivery", satisfiedConsumers >= 2 && ratio >= 0.90, $"{delM3h:F1}/{reqM3h:F1} m³/h ({ratio * 100:F0}%)"));
                break;
            }
            case EngineeringChallengeId.C04_PipeDiameterComparison:
            {
                double maxFlowM3h = 0.0;
                double totalPipeHeadLossM = 0.0;
                foreach (HydraulicStepResult r in lastSteps!.Values)
                {
                    foreach (HydraulicLinkResult l in r.Links.Where(x => x.Kind == HydraulicLinkKind.Pipe))
                    {
                        double q = Math.Abs(UnitConversions.FlowM3sToM3h(l.FlowRateM3s));
                        if (q > maxFlowM3h) maxFlowM3h = q;
                        totalPipeHeadLossM += Math.Abs(l.HeadLossM);
                    }
                }
                criteria.Add(new("Vazão na linha ≥ 40 m³/h", "Line flow ≥ 40 m³/h", maxFlowM3h >= 40.0, $"{maxFlowM3h:F1} m³/h"));
                criteria.Add(new("Perda de carga total em tubulações ≤ 4,5 m", "Total pipe headloss ≤ 4.5 m", totalPipeHeadLossM <= 4.5 && maxFlowM3h > 1.0, $"{totalPipeHeadLossM:F2} m"));
                break;
            }
            case EngineeringChallengeId.C05_ParallelPumpsWithCheckValves:
            {
                int pumps = project.Equipments.Count(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
                int checks = project.Equipments.Count(e => catalog.GetRequired(e.CatalogId).ValveDefaults?.Kind == ValveKind.Check);
                double totalPumpFlowM3h = 0.0;
                bool anyReverse = false;
                foreach (HydraulicStepResult r in lastSteps!.Values)
                {
                    foreach (HydraulicLinkResult l in r.Links)
                    {
                        if (l.Kind == HydraulicLinkKind.Pump) totalPumpFlowM3h += Math.Max(0.0, UnitConversions.FlowM3sToM3h(l.FlowRateM3s));
                        if (l.Kind == HydraulicLinkKind.Valve && l.IsReverseFlow) anyReverse = true;
                    }
                }
                criteria.Add(new("≥ 2 Bombas + ≥ 2 Válvulas de Retenção", "≥ 2 Pumps + ≥ 2 Check Valves", pumps >= 2 && checks >= 2, $"{pumps} bombas, {checks} retenções"));
                criteria.Add(new("Vazão paralela ≥ 85 m³/h sem retorno", "Parallel flow ≥ 85 m³/h, no backflow", totalPumpFlowM3h >= 85.0 && !anyReverse, $"{totalPumpFlowM3h:F1} m³/h"));
                break;
            }
        }

        bool ok = criteria.All(c => c.Passed);
        return new(
            challengeId, ok, criteria,
            ok ? $"Desafio {GetDefinition(challengeId).Code} CONCLUÍDO com validação física ISC!" : $"Desafio {GetDefinition(challengeId).Code} em andamento — ajuste o projeto e teste novamente.",
            ok ? $"Challenge {GetDefinition(challengeId).Code} PASSED with real ISC physics validation!" : $"Challenge {GetDefinition(challengeId).Code} in progress — refine your plant and re-test.");
    }
}
