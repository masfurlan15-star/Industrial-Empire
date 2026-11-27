using System.Collections.Generic;

namespace IndustrialEmpire.Game;

public enum UiLanguage
{
    PtBr = 0,
    En = 1
}

/// <summary>
/// Key-based PT-BR / EN localization dictionary for M1 / M1.1 Adaptive Industrial Realism Pilot UI.
/// </summary>
public static class PilotLocalization
{
    private static readonly Dictionary<string, (string Pt, string En)> Entries = new()
    {
        ["app.title"] = ("INDUSTRIAL EMPIRE", "INDUSTRIAL EMPIRE"),
        ["app.subtitle"] = ("M1.1 ADAPTIVE INDUSTRIAL REALISM (v0.2.1 — PILOTO ESCALÁVEL)", "M1.1 ADAPTIVE INDUSTRIAL REALISM (v0.2.1 — SCALABLE PILOT)"),
        ["notice.pilot"] = ("Estados demonstrativos de escala/LOD (solver hidráulico pertence ao M2).", "Demonstrative scale/LOD states (hydraulic solver belongs to M2)."),

        ["section.scenario"] = ("CENÁRIO DE ESCALABILIDADE", "SCALABILITY SCENARIO"),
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
        ["toggle.diag"] = ("Diagnóstico LOD / Estados", "LOD / State Diagnostics"),
        ["toggle.lod_overlay"] = ("Overlay de Cores LOD 0–3", "LOD 0–3 Color Overlay"),
        ["toggle.state_stress"] = ("Atualização Simultânea Estados", "Simultaneous State Updates"),
        ["btn.step_core"] = ("Avançar Core M0 +10 Ticks", "Step M0 Core +10 Ticks"),
        ["btn.lang"] = ("Idioma: PT-BR", "Language: EN"),

        ["cam.controls_hint"] = ("Dir.: orbitar • Meio/WASD: mover • Roda: zoom • Esq.: selecionar • D: diagnósticos • H: UI", "RMB: orbit • MMB/WASD: pan • Wheel: zoom • LMB: select • D: diagnostics • H: UI"),

        ["section.inspector"] = ("INSPEÇÃO DO EQUIPAMENTO", "EQUIPMENT INSPECTOR"),
        ["inspector.none"] = ("Clique em qualquer equipamento (LOD 0–3) para inspecionar sua identidade persistente e ativar detalhe próximo.", "Click any equipment (LOD 0–3) to inspect its persistent identity and promote near detail."),
        ["inspector.id"] = ("ID Persistente", "Persistent ID"),
        ["inspector.catalog"] = ("Catálogo", "Catalog"),
        ["inspector.sector"] = ("Setor / Unidade", "Sector / Unit"),
        ["inspector.state"] = ("Estado Operacional", "Operational State"),
        ["inspector.ports"] = ("Portas Conexão", "Connection Ports"),
        ["inspector.dims"] = ("Dimensões", "Dimensions"),

        ["section.core"] = ("NÚCLEO ISC (M0 INTACTO)", "ISC CORE (M0 INTACT)"),
        ["section.perf"] = ("TELEMETRIA & ESCALA", "TELEMETRY & SCALE"),
        ["section.diag"] = ("DIAGNÓSTICO LOD & ESTADOS", "LOD & STATE DIAGNOSTICS"),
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
