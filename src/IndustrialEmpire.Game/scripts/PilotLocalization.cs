using System.Collections.Generic;

namespace IndustrialEmpire.Game;

public enum UiLanguage
{
    PtBr = 0,
    En = 1
}

/// <summary>
/// Key-based PT-BR / EN localization dictionary for M1.1 AIR & M2 Industrial Simulation Core UI.
/// </summary>
public static class PilotLocalization
{
    private static readonly Dictionary<string, (string Pt, string En)> Entries = new()
    {
        ["app.title"] = ("INDUSTRIAL EMPIRE", "INDUSTRIAL EMPIRE"),
        ["app.subtitle.m2"] = ("M2 INDUSTRIAL SIMULATION CORE (v0.3.0 — HIDRÁULICA ISC ATIVA)", "M2 INDUSTRIAL SIMULATION CORE (v0.3.0 — LIVE ISC HYDRAULICS)"),
        ["app.subtitle.demo"] = ("M1.1 MODO VISUAL DEMONSTRATIVO (SEM SOLVER FÍSICO)", "M1.1 VISUAL DEMO MODE (NO PHYSICS SOLVER)"),
        ["notice.m2"] = ("Simulação física ISC ativa (Darcy-Weisbach/GGA + PDA) • Direção AIR aprovada.", "Live ISC physics simulation (Darcy-Weisbach/GGA + PDA) • Approved AIR direction."),
        ["notice.pilot"] = ("MODO DEMONSTRATIVO M1.1: estados visuais de escala/LOD sem solver hidráulico.", "M1.1 DEMO MODE: visual scale/LOD states without hydraulic solver."),

        ["section.simmode"] = ("MODO DE EXECUÇÃO", "EXECUTION MODE"),
        ["simmode.physics"] = ("Física Real (M2 ISC)", "Live Physics (M2 ISC)"),
        ["simmode.demo"] = ("Demo Visual (M1.1)", "Visual Demo (M1.1)"),

        ["section.m2scenario"] = ("CENÁRIO HIDRÁULICO (H01–H12 / S1–S3)", "HYDRAULIC SCENARIO (H01–H12 / S1–S3)"),
        ["section.time"] = ("CONTROLE TEMPORAL (INDEP. FPS)", "TIME ENGINE (FPS-INDEPENDENT)"),
        ["time.play"] = ("▶ Rodar", "▶ Run"),
        ["time.pause"] = ("❚❚ Pausar", "❚❚ Pause"),
        ["time.step"] = ("+1 Tick", "+1 Tick"),
        ["time.reset"] = ("Reiniciar", "Reset"),
        ["time.save"] = ("Salvar", "Save"),
        ["time.load"] = ("Carregar", "Load"),

        ["section.overlays"] = ("CAMADAS DE DADOS FÍSICOS", "PHYSICAL DATA OVERLAYS"),
        ["overlay.none"] = ("AIR Natural", "Natural AIR"),
        ["overlay.flow"] = ("Vazão", "Flow"),
        ["overlay.pressure"] = ("Pressão", "Pressure"),
        ["overlay.level"] = ("Nível", "Level"),
        ["overlay.energy"] = ("Energia", "Energy"),

        ["section.controls"] = ("COMANDOS OPERACIONAIS", "OPERATIONAL CONTROLS"),
        ["ctrl.pump_toggle"] = ("Bomba: Ligar / Desligar", "Pump: Start / Stop"),
        ["ctrl.pump_power"] = ("Energia Elétrica: ON/OFF", "Electrical Power: ON/OFF"),
        ["ctrl.pump_speed"] = ("Velocidade Bomba", "Pump Speed"),
        ["ctrl.valve_open"] = ("Abertura Válvula", "Valve Opening"),
        ["ctrl.demand"] = ("Demanda Processo", "Process Demand"),
        ["ctrl.fault"] = ("Injetar / Limpar Falha", "Inject / Clear Fault"),

        ["section.scenario"] = ("CENÁRIO DE ESCALABILIDADE (DEMO)", "SCALABILITY SCENARIO (DEMO)"),
        ["section.rendermode"] = ("DIREÇÃO VISUAL / MODO DE RENDER", "VISUAL DIRECTION / RENDER MODE"),
        ["mode.air_inst"] = ("AIR Híbrido + MultiMesh (Padrão)", "AIR Hybrid + MultiMesh (Default)"),
        ["mode.air_nodes"] = ("AIR Híbrido LOD (Nodes)", "AIR Hybrid LOD (Nodes)"),
        ["mode.tech"] = ("M1 Proposta A — Técnico", "M1 Proposal A — Technical"),
        ["mode.diorama"] = ("M1 Proposta B — Diorama", "M1 Proposal B — Diorama"),

        ["section.graphics"] = ("QUALIDADE GRÁFICA GLOBAL", "GLOBAL GRAPHICS QUALITY"),
        ["quality.low"] = ("Low", "Low"),
        ["quality.medium"] = ("Medium", "Medium"),
        ["quality.high"] = ("High", "High"),

        ["section.navigation"] = ("CÂMERA E SETORES", "CAMERA & SECTORS"),
        ["cam.iso"] = ("Isométrica", "Isometric"),
        ["cam.closeup"] = ("Inspeção LOD0", "LOD0 Close-up"),
        ["cam.overview"] = ("Complexo Geral", "Complex Overview"),
        ["sector.prev"] = ("◀ Setor Ant.", "◀ Prev Sector"),
        ["sector.next"] = ("Próx. Setor ▶", "Next Sector ▶"),
        ["toggle.scale_figure"] = ("Escala Humana (1,75 m)", "Human Scale (1.75 m)"),
        ["toggle.anim"] = ("Animações LOD0", "LOD0 Animations"),
        ["toggle.diag"] = ("Diagnóstico LOD / Solver", "LOD / Solver Diagnostics"),
        ["toggle.lod_overlay"] = ("Overlay de Cores LOD 0–3", "LOD 0–3 Color Overlay"),
        ["toggle.state_stress"] = ("Atualização Simultânea Estados", "Simultaneous State Updates"),
        ["btn.step_core"] = ("Avançar Core M0 +10 Ticks", "Step M0 Core +10 Ticks"),
        ["btn.lang"] = ("Idioma: PT-BR", "Language: EN"),

        ["cam.controls_hint"] = ("Dir.: orbitar • Meio/WASD: mover • Roda: zoom • Esq.: selecionar • Espaço: pausar • D: diag • H: UI", "RMB: orbit • MMB/WASD: pan • Wheel: zoom • LMB: select • Space: pause • D: diag • H: UI"),

        ["section.inspector"] = ("INSPEÇÃO & MEDIÇÕES", "INSPECTOR & MEASUREMENTS"),
        ["inspector.none"] = ("Clique em qualquer equipamento (tanque, bomba, válvula, manômetro) para inspecionar e operar.", "Click any equipment (tank, pump, valve, gauge) to inspect and operate."),
        ["inspector.id"] = ("ID Persistente", "Persistent ID"),
        ["inspector.catalog"] = ("Catálogo", "Catalog"),
        ["inspector.sector"] = ("Setor / Unidade", "Sector / Unit"),
        ["inspector.state"] = ("Estado Operacional", "Operational State"),
        ["inspector.ports"] = ("Portas Conexão", "Connection Ports"),
        ["inspector.dims"] = ("Dimensões", "Dimensions"),

        ["section.physics"] = ("SOLVER HIDRÁULICO & CONSERVAÇÃO", "HYDRAULIC SOLVER & CONSERVATION"),
        ["section.history"] = ("HISTÓRICO TEMPORAL & ALARMES", "TIME HISTORY & ALARMS"),
        ["section.core"] = ("NÚCLEO ISC (M0 INTACTO)", "ISC CORE (M0 INTACT)"),
        ["section.perf"] = ("TELEMETRIA & ESCALA", "TELEMETRY & SCALE"),
        ["section.diag"] = ("DIAGNÓSTICO LOD & SOLVER", "LOD & SOLVER DIAGNOSTICS"),
    };

    public static string Tr(UiLanguage lang, string key)
    {
        if (Entries.TryGetValue(key, out (string Pt, string En) pair))
        {
            return lang == UiLanguage.PtBr ? pair.Pt : pair.En;
        }
        return key;
    }
}
