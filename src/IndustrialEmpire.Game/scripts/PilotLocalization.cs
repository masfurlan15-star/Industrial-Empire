using System.Collections.Generic;

namespace IndustrialEmpire.Game;

public enum UiLanguage
{
    PtBr = 0,
    En = 1
}

/// <summary>
/// Key-based PT-BR / EN localization dictionary for the M1 Pilot UI (no ad-hoc string concatenation).
/// </summary>
public static class PilotLocalization
{
    private static readonly Dictionary<string, (string Pt, string En)> Entries = new()
    {
        ["app.title"] = ("INDUSTRIAL EMPIRE", "INDUSTRIAL EMPIRE"),
        ["app.subtitle"] = ("PILOTO ARTÍSTICO E TECNOLÓGICO M1 (v0.2.0 — CANDIDATO)", "M1 ART & TECHNOLOGY PILOT (v0.2.0 — CANDIDATE)"),
        ["station.id"] = ("EST-VM-01 • Estação de Transferência de Água — Vale Meridian", "EST-VM-01 • Water Transfer Station — Vale Meridian"),
        ["notice.pilot"] = ("Aviso: Animações demonstrativas de piloto visual (não é solver hidráulico M2).", "Notice: Demonstrative visual pilot animations (not the M2 hydraulic solver)."),

        ["section.proposal"] = ("PROPOSTA ARTÍSTICA", "ART PROPOSAL"),
        ["proposal.a"] = ("Proposta A — Realismo Técnico", "Proposal A — Technical Realism"),
        ["proposal.b"] = ("Proposta B — Diorama Estilizado", "Proposal B — Stylized Diorama"),
        ["proposal.a.desc"] = ("Detalhamento mecânico completo, PBR CC0 calibrado, luz natural equilibrada.", "Full mechanical detail, calibrated CC0 PBR, natural balanced daylight."),
        ["proposal.b.desc"] = ("Silhuetas limpas para leitura isométrica, geometria otimizada, contraste autoral.", "Clean isometric readability, optimized geometry, authored material contrast."),

        ["section.graphics"] = ("QUALIDADE GRÁFICA", "GRAPHICS QUALITY"),
        ["quality.low"] = ("Baixo (Low)", "Low"),
        ["quality.medium"] = ("Médio (Medium)", "Medium"),
        ["quality.high"] = ("Alto (High)", "High"),

        ["section.camera"] = ("CÂMERA E VISUALIZAÇÃO", "CAMERA & VIEW"),
        ["cam.iso"] = ("Isométrica", "Isometric"),
        ["cam.pump"] = ("Detalhe Bomba", "Pump Close-up"),
        ["cam.panel"] = ("Painel / Medidores", "Panel / Gauges"),
        ["cam.overview"] = ("Vista Geral", "Overview"),
        ["cam.controls_hint"] = ("Botão Dir.: orbitar • Meio/WASD: mover • Roda: zoom • Clique Esq.: selecionar", "RMB: orbit • MMB/WASD: pan • Wheel: zoom • LMB: select"),
        ["toggle.scale_figure"] = ("Escala Humana (1,75 m)", "Human Scale Ref (1.75 m)"),
        ["toggle.anim"] = ("Operação Demonstrativa", "Demo Operation"),
        ["btn.step_core"] = ("Avançar Core +10 Ticks", "Step Core +10 Ticks"),
        ["btn.lang"] = ("Idioma: PT-BR", "Language: EN"),

        ["section.inspector"] = ("INSPEÇÃO DO EQUIPAMENTO", "EQUIPMENT INSPECTOR"),
        ["inspector.none"] = ("Clique em um equipamento 3D na estação para inspecionar seus metadados e estado.", "Click any 3D equipment in the station to inspect its metadata and status."),
        ["inspector.id"] = ("ID Estável", "Stable ID"),
        ["inspector.family"] = ("Família", "Family"),
        ["inspector.status"] = ("Estado", "Status"),
        ["inspector.dims"] = ("Dimensões", "Dimensions"),
        ["inspector.specs"] = ("Especificação", "Specification"),
        ["inspector.core_link"] = ("Vínculo Core M0", "M0 Core Link"),

        ["section.core"] = ("ESTADO DO NÚCLEO (ISC M0)", "SIMULATION CORE STATE (M0)"),
        ["section.perf"] = ("TELEMETRIA EM TEMPO REAL", "REALTIME TELEMETRY"),
        ["perf.fps"] = ("FPS", "FPS"),
        ["perf.frametime"] = ("Frame Time", "Frame Time"),
        ["perf.drawcalls"] = ("Draw Calls", "Draw Calls"),
        ["perf.primitives"] = ("Primitivas", "Primitives"),
        ["perf.ram"] = ("Memória Static", "Static Memory"),
        ["perf.renderer"] = ("Renderizador", "Renderer"),
        ["perf.resolution"] = ("Resolução", "Resolution"),

        ["status.running"] = ("EM OPERAÇÃO (DEMO)", "RUNNING (DEMO)"),
        ["status.standby"] = ("EM ESPERA", "STANDBY"),
        ["status.passive"] = ("ESTRUTURAL / PASSIVO", "STRUCTURAL / PASSIVE"),
        ["status.online"] = ("ENERGIZADO (400V)", "ENERGIZED (400V)"),

        // Equipment catalog strings
        ["eq.tk01.name"] = ("Tanque de Armazenamento TK-01", "Storage Tank TK-01"),
        ["eq.tk01.spec"] = ("Aço carbono pintado 20 m³ • Ø2,6 m × 4,2 m • Visor magnético de nível", "Painted carbon steel 20 m³ • Ø2.6 m × 4.2 m • Magnetic level sight-glass"),
        ["eq.tk02.name"] = ("Tanque Recebedor TK-02", "Receiving Tank TK-02"),
        ["eq.tk02.spec"] = ("Aço carbono pintado 20 m³ • Entrada superior DN150 • Saída inferior DN150", "Painted carbon steel 20 m³ • Top inlet DN150 • Bottom outlet DN150"),
        ["eq.p01.name"] = ("Conjunto Motobomba Centrífuga P-01", "Centrifugal Pump Skid P-01"),
        ["eq.p01.spec"] = ("Bomba centrífuga DN150 + Motor TEFC aletado 15 kW • Base metálica C-channel", "DN150 centrifugal pump + 15 kW finned TEFC motor • C-channel steel skid"),
        ["eq.v01.name"] = ("Válvula Gaveta de Sucção V-01", "Suction Gate Valve V-01"),
        ["eq.v01.spec"] = ("Flangeada DN150 • Volante manual • Isolamento de sucção TK-01", "Flanged DN150 • Manual handwheel • TK-01 suction isolation"),
        ["eq.v02.name"] = ("Válvula Gaveta de Recalque V-02", "Discharge Gate Valve V-02"),
        ["eq.v02.spec"] = ("Flangeada DN150 • Acesso pela plataforma • Controle de recalque", "Flanged DN150 • Catwalk accessible • Discharge isolation"),
        ["eq.cv01.name"] = ("Válvula de Retenção CV-01", "Swing Check Valve CV-01"),
        ["eq.cv01.spec"] = ("Retenção portinhola DN150 • Proteção contra refluxo na bomba", "DN150 swing check valve • Pump backflow protection"),
        ["eq.pi01.name"] = ("Manômetro de Sucção PI-01", "Suction Pressure Gauge PI-01"),
        ["eq.pi01.spec"] = ("Manômetro Bourdon 0–10 bar • Aço inox • Tomada de sucção", "Bourdon gauge 0–10 bar • Stainless steel • Suction tap"),
        ["eq.pi02.name"] = ("Manômetro de Recalque PI-02", "Discharge Pressure Gauge PI-02"),
        ["eq.pi02.spec"] = ("Manômetro Bourdon 0–10 bar • Aço inox • Coluna de recalque", "Bourdon gauge 0–10 bar • Stainless steel • Discharge riser"),
        ["eq.mcc01.name"] = ("Painel Elétrico MCC-01", "Electrical Panel MCC-01"),
        ["eq.mcc01.spec"] = ("Quadro IP65 400V 3F • Seccionadora rotativa • IHM local • Eletrodutos", "IP65 400V 3PH cabinet • Rotary disconnect • Local HMI • Conduits"),
        ["eq.catwalk.name"] = ("Plataforma Metálica de Acesso", "Steel Access Catwalk"),
        ["eq.catwalk.spec"] = ("Grade metálica galvanizada • Escada 8 degraus • Guarda-corpo NR-12", "Galvanized bar grating • 8-step stair • Guardrails & toe-boards"),
        ["eq.bund.name"] = ("Bacia de Contenção em Concreto", "Concrete Containment Bund"),
        ["eq.bund.spec"] = ("Laje armada 12 × 8 m • Mureta periférica • Canaleta de drenagem", "12 × 8 m reinforced slab • Perimeter bund wall • Sump drain grate"),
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
