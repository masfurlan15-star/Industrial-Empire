using System.Diagnostics;

namespace IndustrialEmpire.Core.Hydraulics;

/// <summary>
/// Evaluates Darcy-Weisbach pipe friction across all flow regimes using exact Hagen-Poiseuille
/// in deep laminar flow (Re <= 100) and Churchill's (1977) smooth all-regime equation for Re > 100,
/// plus local minor losses (K * V^2 / (2g)).
/// Guarantees C^1 smoothness and strictly positive d(h_L)/dQ at Q = 0 (zero singularity).
/// </summary>
public static class DarcyWeisbachFriction
{
    private const double DeepLaminarReynolds = 100.0;

    public static double ComputeChurchillFrictionFactor(double reynolds, double relativeRoughness)
    {
        double re = Math.Max(reynolds, 1.0);
        double termA = -2.457 * Math.Log(Math.Pow(7.0 / re, 0.9) + 0.27 * relativeRoughness);
        double a = Math.Pow(termA, 16.0);
        double b = Math.Pow(37_530.0 / re, 16.0);
        double inner = Math.Pow(8.0 / re, 12.0) + Math.Pow(a + b, -1.5);
        return 8.0 * Math.Pow(inner, 1.0 / 12.0);
    }

    /// <summary>
    /// Computes signed headloss h_L(Q) (m) and positive tangent derivative d(h_L)/dQ (s/m²) for a pipe.
    /// </summary>
    public static (double HeadLossM, double DerivativeSecPerM2) EvaluatePipeHeadLoss(
        PipeSpec pipe,
        FluidProperties fluid,
        double flowM3s)
    {
        double d = pipe.InnerDiameterM;
        double area = pipe.CrossSectionAreaM2;
        double d4 = d * d * d * d;
        double rLaminar = (128.0 * fluid.KinematicViscosityM2PerS * pipe.LengthM)
            / (Math.PI * PhysicalConstants.StandardGravity * d4);
        double minorCoeff = pipe.MinorLossK / (2.0 * PhysicalConstants.StandardGravity * area * area);

        double absQ = Math.Abs(flowM3s);
        double re = (4.0 * absQ) / (Math.PI * d * fluid.KinematicViscosityM2PerS);

        if (re <= DeepLaminarReynolds)
        {
            double hl = rLaminar * flowM3s + minorCoeff * flowM3s * absQ;
            double deriv = rLaminar + 2.0 * minorCoeff * absQ;
            return (hl, Math.Max(deriv, 1.0e-9));
        }

        double hlMag = EvaluateTurbulentMagnitude(pipe, fluid, absQ);
        double delta = Math.Max(1.0e-10, absQ * 1.0e-6);
        double hlPlus = EvaluateTurbulentMagnitude(pipe, fluid, absQ + delta);
        double hlMinus = EvaluateTurbulentMagnitude(pipe, fluid, Math.Max(0.0, absQ - delta));
        double derivNum = (hlPlus - hlMinus) / (absQ + delta - Math.Max(0.0, absQ - delta));

        double signedHl = flowM3s >= 0.0 ? hlMag : -hlMag;
        return (signedHl, Math.Max(derivNum, 0.5 * rLaminar));
    }

    private static double EvaluateTurbulentMagnitude(PipeSpec pipe, FluidProperties fluid, double absQ)
    {
        if (absQ <= 0.0) return 0.0;
        double d = pipe.InnerDiameterM;
        double area = pipe.CrossSectionAreaM2;
        double re = (4.0 * absQ) / (Math.PI * d * fluid.KinematicViscosityM2PerS);
        double relRough = pipe.RoughnessM / d;
        double f = ComputeChurchillFrictionFactor(re, relRough);
        double kTotal = f * (pipe.LengthM / d) + pipe.MinorLossK;
        return kTotal * (absQ * absQ) / (2.0 * PhysicalConstants.StandardGravity * area * area);
    }

    /// <summary>
    /// Computes signed headloss and positive derivative for an open valve using local loss K(u)
    /// plus tiny linear low-flow regularization for smooth conditioning at Q = 0.
    /// </summary>
    public static (double HeadLossM, double DerivativeSecPerM2) EvaluateValveHeadLoss(
        ValveSpec valve,
        FluidProperties fluid,
        double opening,
        double flowM3s)
    {
        double area = valve.CrossSectionAreaM2;
        double kEff = valve.EvaluateEffectiveLossK(opening);
        double cQuad = kEff / (2.0 * PhysicalConstants.StandardGravity * area * area);
        // Tiny equivalent laminar seat resistance (length = 2*D) guarantees invertible derivative at Q = 0.
        double d = valve.InnerDiameterM;
        double rLin = (128.0 * fluid.KinematicViscosityM2PerS * (2.0 * d))
            / (Math.PI * PhysicalConstants.StandardGravity * d * d * d * d);

        double absQ = Math.Abs(flowM3s);
        double hl = rLin * flowM3s + cQuad * flowM3s * absQ;
        double deriv = rLin + 2.0 * cQuad * absQ;
        return (hl, Math.Max(deriv, 1.0e-7));
    }
}

/// <summary>
/// Evaluates Wagner (1988) / EPANET 2.2 Pressure-Driven Analysis (PDA) consumer demands:
///   P <= P_min          => Q_del = 0
///   P_min < P < P_req   => Q_del = Q_req * ((P - P_min) / (P_req - P_min))^beta
///   P >= P_req          => Q_del = Q_req
/// Includes smooth finite slope bounding near P = P_min to preserve Newton-Raphson SPD stability.
/// </summary>
public static class PressureDrivenDemandModel
{
    public static (double DeliveredM3s, double DerivativeWrtHeadM2s) Evaluate(
        ConsumerSpec spec,
        double requestedDemandM3s,
        double nodeHeadM,
        double nodeElevationM,
        FluidProperties fluid)
    {
        if (requestedDemandM3s <= 0.0)
        {
            return (0.0, 0.0);
        }

        double rhoG = fluid.SpecificWeightNPerM3;
        double pGauge = rhoG * (nodeHeadM - nodeElevationM);
        if (pGauge <= spec.MinPressurePa)
        {
            return (0.0, 0.0);
        }

        if (pGauge >= spec.RequiredPressurePa)
        {
            return (requestedDemandM3s, 0.0);
        }

        double span = spec.RequiredPressurePa - spec.MinPressurePa;
        double frac = (pGauge - spec.MinPressurePa) / span;
        double delivered = requestedDemandM3s * Math.Pow(frac, spec.PressureExponent);

        // Smooth bounded Jacobian slope near frac -> 0 prevents singular derivative when beta < 1.
        double safeFrac = Math.Max(frac, 1.0e-3);
        double dQdP = requestedDemandM3s * spec.PressureExponent * Math.Pow(safeFrac, spec.PressureExponent - 1.0) / span;
        double dQdH = dQdP * rhoG;
        return (delivered, dQdH);
    }
}

/// <summary>
/// Quasi-steady instant snapshot inputs to the GGA hydraulic solver for one sub-step.
/// </summary>
public sealed class HydraulicInstantaneousInputs
{
    public required double[] FixedHeadsM { get; init; } // valid for Tank & Reservoir nodes
    public required bool[] TankBlockOutflow { get; init; } // true when tank is empty (inflow allowed, outflow blocked)
    public required bool[] TankBlockInflow { get; init; }  // true when full tank has AllowOverflow == false
    public required bool[] PumpRunning { get; init; }
    public required bool[] PumpPowered { get; init; }
    public required bool[] PumpFaulted { get; init; }
    public required double[] PumpRelativeSpeed { get; init; }
    public required double[] ValveOpening { get; init; }
    public required double[] ConsumerRequestedDemandM3s { get; init; }
}

public sealed class HydraulicInstantaneousSolution
{
    public required bool AllComponentsConverged { get; init; }
    public required int TotalGgaIterations { get; init; }
    public required double MaxNodalResidualM3s { get; init; }
    public required double[] NodeHeadsM { get; init; }
    public required double[] NodeDeliveredDemandM3s { get; init; }
    public required double[] NodeResidualsM3s { get; init; }
    public required double[] LinkFlowsM3s { get; init; }
    public required double[] LinkHeadLossM { get; init; }
    public required double[] LinkPumpHeadGainM { get; init; }
    public required double[] LinkHydraulicPowerW { get; init; }
    public required double[] LinkElectricalPowerW { get; init; }
    public required double[] LinkEfficiency { get; init; }
    public required bool[] LinkIsOpen { get; init; }
    public required bool[] LinkReverseBlocked { get; init; }
    public required double[] FixedNodeNetInflowM3s { get; init; } // net flow entering each fixed-head node (+ = into node)
    public required IReadOnlyList<ComponentSolveDiagnostic> Components { get; init; }
}

/// <summary>
/// Todini & Pilati (1988) Global Gradient Algorithm (GGA) hydraulic network solver with:
/// - Connected component decomposition (independent sub-networks solved independently).
/// - Topological handling of closed valves, offline pumps, empty/full tank boundary directions,
///   and active-set check valves (zero ill-conditioned 1e12 resistances).
/// - Sparse RCM + LDL^T direct SPD solves (zero dense matrices).
/// - Wagner Pressure-Driven Analysis (PDA) for physically conservative unmet-demand handling.
/// - Adaptive step damping for robust convergence near steep PDA or check-valve transitions.
/// </summary>
public sealed class GlobalGradientHydraulicSolver
{
    private readonly HydraulicSolverOptions _options;
    private readonly Dictionary<ulong, SparseLdltSolver> _factorCache = new();

    public GlobalGradientHydraulicSolver(HydraulicSolverOptions? options = null)
    {
        _options = options ?? new HydraulicSolverOptions();
    }

    public HydraulicInstantaneousSolution Solve(
        HydraulicNetworkDefinition network,
        HydraulicInstantaneousInputs inputs,
        double[]? warmStartFlows = null,
        double[]? warmStartHeads = null)
    {
        int nodeCount = network.Nodes.Count;
        int linkCount = network.Links.Count;

        int[] fromIdx = new int[linkCount];
        int[] toIdx = new int[linkCount];
        for (int e = 0; e < linkCount; e++)
        {
            network.TryGetNodeIndex(network.Links[e].FromNodeId, out fromIdx[e]);
            network.TryGetNodeIndex(network.Links[e].ToNodeId, out toIdx[e]);
        }

        double[] heads = new double[nodeCount];
        double[] delivered = new double[nodeCount];
        double[] residuals = new double[nodeCount];
        double[] fixedNetInflow = new double[nodeCount];

        double[] flows = new double[linkCount];
        double[] headLosses = new double[linkCount];
        double[] pumpGains = new double[linkCount];
        double[] hydPowers = new double[linkCount];
        double[] elecPowers = new double[linkCount];
        double[] efficiencies = new double[linkCount];
        bool[] linkOpen = new bool[linkCount];
        bool[] linkRevBlocked = new bool[linkCount];

        // Determine structurally open links (before active-set check-valve/tank-direction loop)
        bool[] baseOpen = new bool[linkCount];
        bool[] activeCheckOrDirectional = new bool[linkCount];

        for (int e = 0; e < linkCount; e++)
        {
            HydraulicLinkDefinition link = network.Links[e];
            if (link.Kind == HydraulicLinkKind.Pipe)
            {
                baseOpen[e] = true;
            }
            else if (link.Kind == HydraulicLinkKind.Valve)
            {
                if (link.Valve!.Kind == ValveKind.Check)
                {
                    baseOpen[e] = true;
                    activeCheckOrDirectional[e] = true;
                }
                else
                {
                    baseOpen[e] = inputs.ValveOpening[e] > _options.ValveClosedThreshold;
                }
            }
            else if (link.Kind == HydraulicLinkKind.Pump)
            {
                bool runningOk = inputs.PumpRunning[e] && inputs.PumpPowered[e] && !inputs.PumpFaulted[e];
                baseOpen[e] = runningOk;
                if (runningOk && link.Pump!.BuiltInCheckValve)
                {
                    activeCheckOrDirectional[e] = true;
                }
            }

            // Tank directional boundary guards (empty tank blocks outflow; full non-overflow tank blocks inflow)
            int u = fromIdx[e];
            int v = toIdx[e];
            if (network.Nodes[u].Kind == HydraulicNodeKind.Tank && (inputs.TankBlockOutflow[u] || inputs.TankBlockInflow[u]))
            {
                activeCheckOrDirectional[e] = true;
            }
            if (network.Nodes[v].Kind == HydraulicNodeKind.Tank && (inputs.TankBlockOutflow[v] || inputs.TankBlockInflow[v]))
            {
                activeCheckOrDirectional[e] = true;
            }
        }

        // Active-set mask starts at baseOpen
        bool[] currentOpen = (bool[])baseOpen.Clone();
        // Immediately enforce tank empty/full directional links that are strictly one-way (e.g. pump/check leaving empty tank)
        for (int e = 0; e < linkCount; e++)
        {
            if (!currentOpen[e]) continue;
            int u = fromIdx[e];
            int v = toIdx[e];
            bool isOneWay = network.Links[e].Kind == HydraulicLinkKind.Pump && network.Links[e].Pump!.BuiltInCheckValve
                            || (network.Links[e].Kind == HydraulicLinkKind.Valve && network.Links[e].Valve!.Kind == ValveKind.Check);
            if (isOneWay && network.Nodes[u].Kind == HydraulicNodeKind.Tank && inputs.TankBlockOutflow[u])
            {
                currentOpen[e] = false;
            }
            if (isOneWay && network.Nodes[v].Kind == HydraulicNodeKind.Tank && inputs.TankBlockInflow[v])
            {
                currentOpen[e] = false;
            }
        }

        List<ComponentSolveDiagnostic> finalComponentDiagnostics = [];
        int totalGgaIterations = 0;
        bool allConverged = true;

        // Track visited active-set states to guarantee no infinite oscillation
        HashSet<string> visitedActiveSets = new(StringComparer.Ordinal);

        for (int activeIter = 1; activeIter <= _options.MaxActiveSetIterations; activeIter++)
        {
            string stateSig = BuildMaskSignature(currentOpen);
            visitedActiveSets.Add(stateSig);

            finalComponentDiagnostics.Clear();
            allConverged = true;

            // Reset arrays for this active-set pass
            Array.Clear(delivered, 0, nodeCount);
            Array.Clear(residuals, 0, nodeCount);
            Array.Clear(fixedNetInflow, 0, nodeCount);
            Array.Clear(flows, 0, linkCount);
            Array.Clear(headLosses, 0, linkCount);
            Array.Clear(pumpGains, 0, linkCount);

            // Partition graph into connected components over currently active edges
            List<(List<int> Nodes, List<int> Links)> components = DecomposeComponents(nodeCount, linkCount, fromIdx, toIdx, currentOpen);

            for (int cIdx = 0; cIdx < components.Count; cIdx++)
            {
                (List<int> compNodes, List<int> compLinks) = components[cIdx];
                ComponentSolveDiagnostic diag = SolveSingleComponent(
                    cIdx,
                    network,
                    inputs,
                    fromIdx,
                    toIdx,
                    compNodes,
                    compLinks,
                    activeIter,
                    warmStartFlows,
                    warmStartHeads,
                    heads,
                    delivered,
                    residuals,
                    flows,
                    headLosses,
                    pumpGains);

                finalComponentDiagnostics.Add(diag);
                totalGgaIterations += diag.GgaIterations;
                if (!diag.Converged)
                {
                    allConverged = false;
                }
            }

            // Check active-set directional constraints (check valves, pump reverse protection, empty/full tank direction)
            bool activeSetChanged = false;
            Array.Clear(linkRevBlocked, 0, linkCount);

            for (int e = 0; e < linkCount; e++)
            {
                if (!baseOpen[e] || !activeCheckOrDirectional[e]) continue;

                int u = fromIdx[e];
                int v = toIdx[e];
                HydraulicLinkDefinition link = network.Links[e];
                bool blocksReverse = (link.Kind == HydraulicLinkKind.Valve && link.Valve!.Kind == ValveKind.Check)
                    || (link.Kind == HydraulicLinkKind.Pump && link.Pump!.BuiltInCheckValve);

                if (currentOpen[e])
                {
                    bool violatesCheck = blocksReverse && flows[e] < -_options.AbsoluteFlowToleranceM3s * 10.0;
                    bool violatesTankUOut = network.Nodes[u].Kind == HydraulicNodeKind.Tank && inputs.TankBlockOutflow[u] && flows[e] > _options.AbsoluteFlowToleranceM3s * 10.0;
                    bool violatesTankUIn = network.Nodes[u].Kind == HydraulicNodeKind.Tank && inputs.TankBlockInflow[u] && flows[e] < -_options.AbsoluteFlowToleranceM3s * 10.0;
                    bool violatesTankVIn = network.Nodes[v].Kind == HydraulicNodeKind.Tank && inputs.TankBlockInflow[v] && flows[e] > _options.AbsoluteFlowToleranceM3s * 10.0;
                    bool violatesTankVOut = network.Nodes[v].Kind == HydraulicNodeKind.Tank && inputs.TankBlockOutflow[v] && flows[e] < -_options.AbsoluteFlowToleranceM3s * 10.0;

                    if (violatesCheck || violatesTankUOut || violatesTankUIn || violatesTankVIn || violatesTankVOut)
                    {
                        currentOpen[e] = false;
                        if (violatesCheck) linkRevBlocked[e] = true;
                        activeSetChanged = true;
                    }
                }
                else
                {
                    // Closed by active-set: check whether head differential now wants valid forward flow
                    double drivingHead = heads[u] - heads[v];
                    if (link.Kind == HydraulicLinkKind.Pump)
                    {
                        drivingHead += link.Pump!.EvaluateHeadGainM(0.0, inputs.PumpRelativeSpeed[e]);
                    }

                    bool wantsForward = drivingHead > 1.0e-5;
                    bool wantsReverse = !blocksReverse && drivingHead < -1.0e-5;

                    bool forwardAllowed = !(network.Nodes[u].Kind == HydraulicNodeKind.Tank && inputs.TankBlockOutflow[u])
                                          && !(network.Nodes[v].Kind == HydraulicNodeKind.Tank && inputs.TankBlockInflow[v]);
                    bool reverseAllowed = !blocksReverse
                                          && !(network.Nodes[u].Kind == HydraulicNodeKind.Tank && inputs.TankBlockInflow[u])
                                          && !(network.Nodes[v].Kind == HydraulicNodeKind.Tank && inputs.TankBlockOutflow[v]);

                    if ((wantsForward && forwardAllowed) || (wantsReverse && reverseAllowed))
                    {
                        currentOpen[e] = true;
                        activeSetChanged = true;
                    }
                    else if (blocksReverse && drivingHead < -1.0e-5)
                    {
                        linkRevBlocked[e] = true;
                    }
                }
            }

            if (!activeSetChanged)
            {
                break;
            }

            string nextSig = BuildMaskSignature(currentOpen);
            if (visitedActiveSets.Contains(nextSig))
            {
                // Anti-cycling safeguard: accept current converged state if toggling repeats
                break;
            }
        }

        // Compute final link open status, pump powers (including shutoff electrical power!), and fixed-node net inflows
        double maxResidual = 0.0;
        for (int i = 0; i < nodeCount; i++)
        {
            double absR = Math.Abs(residuals[i]);
            if (absR > maxResidual) maxResidual = absR;
        }

        for (int e = 0; e < linkCount; e++)
        {
            linkOpen[e] = currentOpen[e];
            HydraulicLinkDefinition link = network.Links[e];
            int u = fromIdx[e];
            int v = toIdx[e];

            if (linkOpen[e])
            {
                if (IsFixedHead(network.Nodes[u].Kind)) fixedNetInflow[u] -= flows[e];
                if (IsFixedHead(network.Nodes[v].Kind)) fixedNetInflow[v] += flows[e];
            }

            if (link.Kind == HydraulicLinkKind.Pump)
            {
                bool runningAndPowered = inputs.PumpRunning[e] && inputs.PumpPowered[e] && !inputs.PumpFaulted[e];
                double q = linkOpen[e] ? flows[e] : 0.0;
                double hGain = runningAndPowered
                    ? (linkOpen[e] ? pumpGains[e] : link.Pump!.EvaluateHeadGainM(0.0, inputs.PumpRelativeSpeed[e]))
                    : 0.0;
                pumpGains[e] = hGain;

                (double pHyd, double pElec, double eff) = link.Pump!.EvaluatePowers(
                    q, hGain, inputs.PumpRelativeSpeed[e], runningAndPowered, network.Fluid);
                hydPowers[e] = pHyd;
                elecPowers[e] = pElec;
                efficiencies[e] = eff;
            }
        }

        return new HydraulicInstantaneousSolution
        {
            AllComponentsConverged = allConverged,
            TotalGgaIterations = totalGgaIterations,
            MaxNodalResidualM3s = maxResidual,
            NodeHeadsM = heads,
            NodeDeliveredDemandM3s = delivered,
            NodeResidualsM3s = residuals,
            LinkFlowsM3s = flows,
            LinkHeadLossM = headLosses,
            LinkPumpHeadGainM = pumpGains,
            LinkHydraulicPowerW = hydPowers,
            LinkElectricalPowerW = elecPowers,
            LinkEfficiency = efficiencies,
            LinkIsOpen = linkOpen,
            LinkReverseBlocked = linkRevBlocked,
            FixedNodeNetInflowM3s = fixedNetInflow,
            Components = finalComponentDiagnostics
        };
    }

    private ComponentSolveDiagnostic SolveSingleComponent(
        int componentIndex,
        HydraulicNetworkDefinition network,
        HydraulicInstantaneousInputs inputs,
        int[] fromIdx,
        int[] toIdx,
        List<int> compNodes,
        List<int> compLinks,
        int activeSetIteration,
        double[]? warmStartFlows,
        double[]? warmStartHeads,
        double[] globalHeads,
        double[] globalDelivered,
        double[] globalResiduals,
        double[] globalFlows,
        double[] globalHeadLosses,
        double[] globalPumpGains)
    {
        List<int> unknownNodes = new(compNodes.Count);
        Dictionary<int, int> globalToLocalUnknown = new(compNodes.Count);
        int fixedHeadCount = 0;
        double fixedHeadSum = 0.0;

        for (int i = 0; i < compNodes.Count; i++)
        {
            int gNode = compNodes[i];
            HydraulicNodeDefinition nd = network.Nodes[gNode];
            if (IsFixedHead(nd.Kind))
            {
                fixedHeadCount++;
                double fh = inputs.FixedHeadsM[gNode];
                globalHeads[gNode] = fh;
                fixedHeadSum += fh;
            }
            else
            {
                globalToLocalUnknown[gNode] = unknownNodes.Count;
                unknownNodes.Add(gNode);
            }
        }

        // Case A: Isolated component with ZERO fixed-head reference nodes (e.g. closed valves on both sides or H10)
        if (fixedHeadCount == 0)
        {
            for (int i = 0; i < unknownNodes.Count; i++)
            {
                int gNode = unknownNodes[i];
                globalHeads[gNode] = network.Nodes[gNode].ElevationM;
                globalDelivered[gNode] = 0.0;
                globalResiduals[gNode] = 0.0;
            }
            for (int k = 0; k < compLinks.Count; k++)
            {
                int e = compLinks[k];
                globalFlows[e] = 0.0;
                globalHeadLosses[e] = 0.0;
                globalPumpGains[e] = 0.0;
            }

            return new ComponentSolveDiagnostic(
                componentIndex,
                compNodes.Count,
                compLinks.Count,
                0,
                Converged: true,
                IsIsolatedNoReferenceHead: true,
                GgaIterations: 0,
                ActiveSetIterations: activeSetIteration,
                MaxNodalResidualM3s: 0.0,
                StatusMessage: "Isolated hydraulic sub-component (no fixed-head boundary); zero flow enforced.");
        }

        int nu = unknownNodes.Count;
        int m = compLinks.Count;

        // Case B: Direct fixed-head-to-fixed-head links with ZERO unknown intermediate nodes (e.g. H03 Reservoir -> Pipe -> Reservoir)
        if (nu == 0)
        {
            int maxScalarIters = 0;
            bool allScalarOk = true;
            for (int k = 0; k < m; k++)
            {
                int e = compLinks[k];
                double dH = globalHeads[fromIdx[e]] - globalHeads[toIdx[e]];
                (double qSol, double hlSol, double pumpGain, int iters, bool ok) = SolveDirectTwoFixedNodeLink(
                    network.Links[e], network.Fluid, inputs, e, dH, warmStartFlows?[e] ?? 0.0);
                globalFlows[e] = qSol;
                globalHeadLosses[e] = hlSol;
                globalPumpGains[e] = pumpGain;
                if (iters > maxScalarIters) maxScalarIters = iters;
                if (!ok) allScalarOk = false;
            }

            return new ComponentSolveDiagnostic(
                componentIndex,
                compNodes.Count,
                m,
                fixedHeadCount,
                Converged: allScalarOk,
                IsIsolatedNoReferenceHead: false,
                GgaIterations: maxScalarIters,
                ActiveSetIterations: activeSetIteration,
                MaxNodalResidualM3s: 0.0,
                StatusMessage: allScalarOk ? "Converged (direct boundary-to-boundary links)." : "Direct link Newton failed to converge.");
        }

        // Case C: General coupled network with unknown nodes -> Todini-Pilati GGA + Sparse RCM LDL^T
        double meanFixedHead = fixedHeadSum / fixedHeadCount;

        double[] localH = new double[nu];
        double[] localQ = new double[m];
        double[] localHL = new double[m];
        double[] localPumpGain = new double[m];
        double[] localInvG = new double[m];
        double[] localDelivered = new double[nu];
        double[] localDqdH = new double[nu];
        double[] rNode = new double[nu];
        double[] rLink = new double[m];
        double[] rhs = new double[nu];
        double[] deltaH = new double[nu];
        double[] deltaQ = new double[m];

        // Map link endpoints to local unknown indices (-1 means fixed head)
        int[] linkLocalU = new int[m];
        int[] linkLocalV = new int[m];
        List<(int Row, int Col)> unknownEdges = new(m);

        for (int k = 0; k < m; k++)
        {
            int e = compLinks[k];
            linkLocalU[k] = globalToLocalUnknown.TryGetValue(fromIdx[e], out int lu) ? lu : -1;
            linkLocalV[k] = globalToLocalUnknown.TryGetValue(toIdx[e], out int lv) ? lv : -1;
            if (linkLocalU[k] >= 0 && linkLocalV[k] >= 0)
            {
                unknownEdges.Add((linkLocalU[k], linkLocalV[k]));
            }
        }

        // Initialize heads & flows smoothly (warm start when finite, otherwise safe mean fixed head)
        for (int i = 0; i < nu; i++)
        {
            int gNode = unknownNodes[i];
            double hInit = (warmStartHeads is not null && double.IsFinite(warmStartHeads[gNode]))
                ? warmStartHeads[gNode]
                : Math.Max(meanFixedHead, network.Nodes[gNode].ElevationM + 5.0);
            localH[i] = hInit;
        }

        for (int k = 0; k < m; k++)
        {
            int e = compLinks[k];
            HydraulicLinkDefinition link = network.Links[e];
            if (warmStartFlows is not null && double.IsFinite(warmStartFlows[e]) && Math.Abs(warmStartFlows[e]) > 1.0e-9)
            {
                localQ[k] = warmStartFlows[e];
            }
            else if (link.Kind == HydraulicLinkKind.Pump)
            {
                localQ[k] = link.Pump!.RatedFlowM3s * inputs.PumpRelativeSpeed[e] * 0.5;
            }
            else
            {
                localQ[k] = 1.0e-3;
            }
        }

        SparseLdltSolver linearSolver = GetOrBuildSparseSolver(nu, unknownEdges);

        bool converged = false;
        int itersUsed = 0;
        double maxNodalRes = double.PositiveInfinity;
        string statusMsg = "Maximum GGA iterations exceeded.";

        for (int iter = 1; iter <= _options.MaxGgaIterations; iter++)
        {
            itersUsed = iter;

            // 1. Evaluate links: headloss h_e(Q_e), derivative g_e, energy residual r_L
            double maxLinkRes = 0.0;
            for (int k = 0; k < m; k++)
            {
                int e = compLinks[k];
                HydraulicLinkDefinition link = network.Links[e];
                (double hl, double deriv, double pGain) = EvaluateLink(link, network.Fluid, inputs, e, localQ[k]);
                localHL[k] = hl;
                localPumpGain[k] = pGain;
                localInvG[k] = 1.0 / deriv;

                double hu = linkLocalU[k] >= 0 ? localH[linkLocalU[k]] : globalHeads[fromIdx[e]];
                double hv = linkLocalV[k] >= 0 ? localH[linkLocalV[k]] : globalHeads[toIdx[e]];
                double rl = hl - (hu - hv);
                rLink[k] = rl;
                double absRl = Math.Abs(rl);
                if (absRl > maxLinkRes) maxLinkRes = absRl;
            }

            // 2. Evaluate unknown nodes: PDA delivered demand & continuity residual r_N = Inflow - Outflow - Delivered
            Array.Clear(rNode, 0, nu);
            for (int k = 0; k < m; k++)
            {
                int lu = linkLocalU[k];
                int lv = linkLocalV[k];
                if (lu >= 0) rNode[lu] -= localQ[k];
                if (lv >= 0) rNode[lv] += localQ[k];
            }

            maxNodalRes = 0.0;
            for (int i = 0; i < nu; i++)
            {
                int gNode = unknownNodes[i];
                HydraulicNodeDefinition nd = network.Nodes[gNode];
                if (nd.Kind == HydraulicNodeKind.Consumer)
                {
                    (double del, double dQdH) = PressureDrivenDemandModel.Evaluate(
                        nd.Consumer!,
                        inputs.ConsumerRequestedDemandM3s[gNode],
                        localH[i],
                        nd.ElevationM,
                        network.Fluid);
                    localDelivered[i] = del;
                    localDqdH[i] = dQdH;
                    rNode[i] -= del;
                }
                else
                {
                    localDelivered[i] = 0.0;
                    localDqdH[i] = 0.0;
                }

                double absRn = Math.Abs(rNode[i]);
                if (absRn > maxNodalRes) maxNodalRes = absRn;
            }

            // Check convergence before linear solve (after at least 1 step so flows match heads)
            if (iter > 1 && maxNodalRes <= _options.NodalContinuityToleranceM3s && maxLinkRes <= 1.0e-6)
            {
                converged = true;
                statusMsg = $"Converged in {iter - 1} GGA iterations.";
                break;
            }

            // 3. Assemble SPD system: (A21 * G^-1 * A12 + D_d) * deltaH = r_N - A21 * G^-1 * r_L
            linearSolver.ClearValues();
            for (int i = 0; i < nu; i++)
            {
                rhs[i] = rNode[i];
                if (localDqdH[i] > 0.0)
                {
                    linearSolver.AddSymmetricEntry(i, i, localDqdH[i]);
                }
            }

            for (int k = 0; k < m; k++)
            {
                double p = localInvG[k];
                int lu = linkLocalU[k];
                int lv = linkLocalV[k];
                double pRl = p * rLink[k];

                if (lu >= 0)
                {
                    linearSolver.AddSymmetricEntry(lu, lu, p);
                    rhs[lu] += pRl;
                }
                if (lv >= 0)
                {
                    linearSolver.AddSymmetricEntry(lv, lv, p);
                    rhs[lv] -= pRl;
                }
                if (lu >= 0 && lv >= 0)
                {
                    linearSolver.AddSymmetricEntry(lu, lv, -p);
                }
            }

            // 4. Solve sparse SPD system directly via LDL^T
            if (!linearSolver.FactorizeAndSolve(rhs, deltaH))
            {
                converged = false;
                statusMsg = $"Sparse LDL^T factorization failed (non-PD or singular Jacobian at GGA iter {iter}).";
                break;
            }

            // 5. Recover exact Newton flow step: deltaQ_e = p_e * (deltaH_u - deltaH_v - r_L)
            double sumAbsDeltaQ = 0.0;
            double sumAbsQ = 0.0;
            double maxDeltaH = 0.0;

            for (int i = 0; i < nu; i++)
            {
                double adh = Math.Abs(deltaH[i]);
                if (adh > maxDeltaH) maxDeltaH = adh;
            }

            for (int k = 0; k < m; k++)
            {
                double dhu = linkLocalU[k] >= 0 ? deltaH[linkLocalU[k]] : 0.0;
                double dhv = linkLocalV[k] >= 0 ? deltaH[linkLocalV[k]] : 0.0;
                double dq = localInvG[k] * (dhu - dhv - rLink[k]);
                deltaQ[k] = dq;
                sumAbsDeltaQ += Math.Abs(dq);
                sumAbsQ += Math.Abs(localQ[k]);
            }

            // Adaptive relaxation + Wagner PDA band-crossing safeguard:
            // If a Newton step would leap completely across a Consumer's active PDA band [H_min, H_req]
            // (where dQ/dH = 0 on both outer sides), land inside the band midpoint so dQ/dH > 0 engages immediately.
            double stepAlpha = 1.0;
            if (maxDeltaH > 200.0)
            {
                stepAlpha = Math.Min(stepAlpha, 200.0 / maxDeltaH);
            }

            double rhoG = network.Fluid.SpecificWeightNPerM3;
            for (int i = 0; i < nu; i++)
            {
                int gNode = unknownNodes[i];
                HydraulicNodeDefinition nd = network.Nodes[gNode];
                if (nd.Kind != HydraulicNodeKind.Consumer || inputs.ConsumerRequestedDemandM3s[gNode] <= 0.0)
                {
                    continue;
                }

                ConsumerSpec cSpec = nd.Consumer!;
                double hMin = nd.ElevationM + cSpec.MinPressurePa / rhoG;
                double hReq = nd.ElevationM + cSpec.RequiredPressurePa / rhoG;
                double hCur = localH[i];
                double dh = deltaH[i];
                double hNext = hCur + stepAlpha * dh;

                bool crossedDown = hCur >= hReq && hNext <= hMin && dh < -1.0e-9;
                bool crossedUp = hCur <= hMin && hNext >= hReq && dh > 1.0e-9;
                if (crossedDown || crossedUp)
                {
                    double hMid = 0.5 * (hMin + hReq);
                    double alphaLand = (hMid - hCur) / dh;
                    if (alphaLand > 0.02 && alphaLand < stepAlpha)
                    {
                        stepAlpha = alphaLand;
                    }
                }
            }

            if (iter >= 16)
            {
                stepAlpha = Math.Min(stepAlpha, 0.5);
            }
            if (iter >= 32)
            {
                stepAlpha = Math.Min(stepAlpha, 0.25);
            }
            if (iter >= 46)
            {
                stepAlpha = Math.Min(stepAlpha, 0.15);
            }

            for (int i = 0; i < nu; i++)
            {
                localH[i] += stepAlpha * deltaH[i];
            }

            for (int k = 0; k < m; k++)
            {
                localQ[k] += stepAlpha * deltaQ[k];
            }

            double relFlowChange = sumAbsDeltaQ / Math.Max(sumAbsQ, 1.0e-9);
            if (relFlowChange <= _options.RelativeFlowTolerance
                && sumAbsDeltaQ <= Math.Max(_options.AbsoluteFlowToleranceM3s * m, 1.0e-10)
                && maxDeltaH <= 1.0e-6)
            {
                // Perform one final residual verification at updated state
                RecomputeFinalResiduals(
                    network, inputs, fromIdx, toIdx, unknownNodes, compLinks,
                    linkLocalU, linkLocalV, globalHeads, localH, localQ,
                    localHL, localPumpGain, localDelivered, rNode, out maxNodalRes, out maxLinkRes);

                if (maxNodalRes <= _options.NodalContinuityToleranceM3s && maxLinkRes <= 1.0e-5)
                {
                    converged = true;
                    statusMsg = $"Converged in {iter} GGA iterations.";
                    break;
                }
            }
        }

        // Write final component values back to global output buffers
        RecomputeFinalResiduals(
            network, inputs, fromIdx, toIdx, unknownNodes, compLinks,
            linkLocalU, linkLocalV, globalHeads, localH, localQ,
            localHL, localPumpGain, localDelivered, rNode, out maxNodalRes, out _);

        for (int i = 0; i < nu; i++)
        {
            int gNode = unknownNodes[i];
            globalHeads[gNode] = localH[i];
            globalDelivered[gNode] = localDelivered[i];
            globalResiduals[gNode] = rNode[i];
        }

        for (int k = 0; k < m; k++)
        {
            int e = compLinks[k];
            globalFlows[e] = localQ[k];
            globalHeadLosses[e] = localHL[k];
            globalPumpGains[e] = localPumpGain[k];
        }

        return new ComponentSolveDiagnostic(
            componentIndex,
            compNodes.Count,
            m,
            fixedHeadCount,
            Converged: converged,
            IsIsolatedNoReferenceHead: false,
            GgaIterations: itersUsed,
            ActiveSetIterations: activeSetIteration,
            MaxNodalResidualM3s: maxNodalRes,
            StatusMessage: statusMsg);
    }

    private static void RecomputeFinalResiduals(
        HydraulicNetworkDefinition network,
        HydraulicInstantaneousInputs inputs,
        int[] fromIdx,
        int[] toIdx,
        List<int> unknownNodes,
        List<int> compLinks,
        int[] linkLocalU,
        int[] linkLocalV,
        double[] globalHeads,
        double[] localH,
        double[] localQ,
        double[] localHL,
        double[] localPumpGain,
        double[] localDelivered,
        double[] rNode,
        out double maxNodalRes,
        out double maxLinkRes)
    {
        int nu = unknownNodes.Count;
        int m = compLinks.Count;
        Array.Clear(rNode, 0, nu);
        maxLinkRes = 0.0;

        for (int k = 0; k < m; k++)
        {
            int e = compLinks[k];
            (double hl, _, double pGain) = EvaluateLink(network.Links[e], network.Fluid, inputs, e, localQ[k]);
            localHL[k] = hl;
            localPumpGain[k] = pGain;

            double hu = linkLocalU[k] >= 0 ? localH[linkLocalU[k]] : globalHeads[fromIdx[e]];
            double hv = linkLocalV[k] >= 0 ? localH[linkLocalV[k]] : globalHeads[toIdx[e]];
            double absRl = Math.Abs(hl - (hu - hv));
            if (absRl > maxLinkRes) maxLinkRes = absRl;

            if (linkLocalU[k] >= 0) rNode[linkLocalU[k]] -= localQ[k];
            if (linkLocalV[k] >= 0) rNode[linkLocalV[k]] += localQ[k];
        }

        maxNodalRes = 0.0;
        for (int i = 0; i < nu; i++)
        {
            int gNode = unknownNodes[i];
            HydraulicNodeDefinition nd = network.Nodes[gNode];
            if (nd.Kind == HydraulicNodeKind.Consumer)
            {
                (double del, _) = PressureDrivenDemandModel.Evaluate(
                    nd.Consumer!, inputs.ConsumerRequestedDemandM3s[gNode], localH[i], nd.ElevationM, network.Fluid);
                localDelivered[i] = del;
                rNode[i] -= del;
            }
            else
            {
                localDelivered[i] = 0.0;
            }

            double absRn = Math.Abs(rNode[i]);
            if (absRn > maxNodalRes) maxNodalRes = absRn;
        }
    }

    private (double FlowM3s, double HeadLossM, double PumpGainM, int Iters, bool Converged) SolveDirectTwoFixedNodeLink(
        HydraulicLinkDefinition link,
        FluidProperties fluid,
        HydraulicInstantaneousInputs inputs,
        int linkIndex,
        double deltaHeadM,
        double warmQ)
    {
        // Solve h_e(Q) = deltaHeadM (where deltaHeadM = H_from - H_to) via scalar safeguarded Newton.
        double q = double.IsFinite(warmQ) ? warmQ : 0.0;
        if (link.Kind == HydraulicLinkKind.Pump && q <= 0.0)
        {
            q = link.Pump!.RatedFlowM3s * inputs.PumpRelativeSpeed[linkIndex] * 0.5;
        }

        for (int iter = 1; iter <= _options.MaxGgaIterations; iter++)
        {
            (double hl, double deriv, double pGain) = EvaluateLink(link, fluid, inputs, linkIndex, q);
            double res = hl - deltaHeadM;
            if (Math.Abs(res) <= 1.0e-9)
            {
                return (q, hl, pGain, iter, true);
            }

            double step = -res / deriv;
            if (Math.Abs(step) > 5.0) step = Math.Sign(step) * 5.0;
            q += step;
            if (Math.Abs(step) <= _options.AbsoluteFlowToleranceM3s)
            {
                (double hlF, _, double pgF) = EvaluateLink(link, fluid, inputs, linkIndex, q);
                return (q, hlF, pgF, iter, Math.Abs(hlF - deltaHeadM) <= 1.0e-6);
            }
        }

        (double hlEnd, _, double pgEnd) = EvaluateLink(link, fluid, inputs, linkIndex, q);
        return (q, hlEnd, pgEnd, _options.MaxGgaIterations, Math.Abs(hlEnd - deltaHeadM) <= 1.0e-5);
    }

    private static (double HeadLossM, double DerivativeSecPerM2, double PumpHeadGainM) EvaluateLink(
        HydraulicLinkDefinition link,
        FluidProperties fluid,
        HydraulicInstantaneousInputs inputs,
        int linkIndex,
        double flowM3s)
    {
        switch (link.Kind)
        {
            case HydraulicLinkKind.Pipe:
            {
                (double hl, double deriv) = DarcyWeisbachFriction.EvaluatePipeHeadLoss(link.Pipe!, fluid, flowM3s);
                return (hl, deriv, 0.0);
            }
            case HydraulicLinkKind.Valve:
            {
                (double hl, double deriv) = DarcyWeisbachFriction.EvaluateValveHeadLoss(link.Valve!, fluid, inputs.ValveOpening[linkIndex], flowM3s);
                return (hl, deriv, 0.0);
            }
            case HydraulicLinkKind.Pump:
            {
                PumpCurveSpec pump = link.Pump!;
                double speed = inputs.PumpRelativeSpeed[linkIndex];
                if (flowM3s < 0.0)
                {
                    // C^1-continuous monotone continuation across Q = 0 (slope = 1.0 at Q = 0- matches EvaluateHeadLossDerivative floor 1.0 at Q = 0+)
                    double hShutoff = pump.EvaluateHeadGainM(0.0, speed);
                    double absQ = -flowM3s;
                    double rRev = pump.CurveCoefficientR;
                    double hl = -hShutoff - (1.0 * absQ + rRev * absQ * absQ);
                    double slope = 1.0 + 2.0 * rRev * absQ;
                    return (hl, slope, hShutoff);
                }

                double hGain = pump.EvaluateHeadGainM(flowM3s, speed);
                double deriv = pump.EvaluateHeadLossDerivative(flowM3s, speed);
                return (-hGain, deriv, hGain);
            }
            default:
                throw new NotSupportedException($"Unsupported link kind: {link.Kind}");
        }
    }

    private SparseLdltSolver GetOrBuildSparseSolver(int nu, List<(int Row, int Col)> edges)
    {
        // Deterministic 64-bit FNV-1a signature of sparsity pattern for zero-allocation caching across ticks
        ulong hash = 14695981039346656037UL;
        hash = (hash ^ (ulong)nu) * 1099511628211UL;
        hash = (hash ^ (ulong)edges.Count) * 1099511628211UL;
        for (int i = 0; i < edges.Count; i++)
        {
            ulong pair = ((ulong)(uint)edges[i].Row << 32) | (uint)edges[i].Col;
            hash = (hash ^ pair) * 1099511628211UL;
        }

        if (_factorCache.TryGetValue(hash, out SparseLdltSolver? cached) && cached.Dimension == nu)
        {
            return cached;
        }

        SparseLdltSolver solver = new();
        solver.AnalyzeStructure(nu, edges.ToArray());
        if (_factorCache.Count > 64) _factorCache.Clear();
        _factorCache[hash] = solver;
        return solver;
    }

    private static List<(List<int> Nodes, List<int> Links)> DecomposeComponents(
        int nodeCount,
        int linkCount,
        int[] fromIdx,
        int[] toIdx,
        bool[] openLinks)
    {
        List<int>[] nodeLinks = new List<int>[nodeCount];
        for (int i = 0; i < nodeCount; i++) nodeLinks[i] = new List<int>(4);

        for (int e = 0; e < linkCount; e++)
        {
            if (!openLinks[e]) continue;
            nodeLinks[fromIdx[e]].Add(e);
            nodeLinks[toIdx[e]].Add(e);
        }

        bool[] visitedNode = new bool[nodeCount];
        bool[] visitedLink = new bool[linkCount];
        List<(List<int> Nodes, List<int> Links)> components = [];
        Queue<int> q = new(nodeCount);

        for (int start = 0; start < nodeCount; start++)
        {
            if (visitedNode[start]) continue;
            List<int> compNodes = [];
            List<int> compLinks = [];

            visitedNode[start] = true;
            q.Enqueue(start);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                compNodes.Add(u);
                List<int> inc = nodeLinks[u];
                for (int k = 0; k < inc.Count; k++)
                {
                    int e = inc[k];
                    if (!visitedLink[e])
                    {
                        visitedLink[e] = true;
                        compLinks.Add(e);
                    }
                    int next = fromIdx[e] == u ? toIdx[e] : fromIdx[e];
                    if (!visitedNode[next])
                    {
                        visitedNode[next] = true;
                        q.Enqueue(next);
                    }
                }
            }

            compNodes.Sort();
            compLinks.Sort();
            components.Add((compNodes, compLinks));
        }

        return components;
    }

    private static string BuildMaskSignature(bool[] mask)
    {
        char[] chars = new char[mask.Length];
        for (int i = 0; i < mask.Length; i++) chars[i] = mask[i] ? '1' : '0';
        return new string(chars);
    }

    private static bool IsFixedHead(HydraulicNodeKind kind) =>
        kind == HydraulicNodeKind.Tank || kind == HydraulicNodeKind.Reservoir;
}
