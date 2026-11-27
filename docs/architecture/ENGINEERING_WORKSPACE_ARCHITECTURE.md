# Industrial Empire — M3 Engineering Workspace Architecture (0.4.0)

## 1. Princípio Arquitetural Central: Fonte Única de Verdade

No marco **M3 Engineering Workspace (`0.4.0`)**, todo projeto editável é representado por uma única instância autoritativa em `IndustrialEmpire.Core.Engineering.IndustrialProject` (`schemaVersion = "0.4.0-m3-project"`).

Todas as visões e subsistemas derivam dela — nunca mantêm cópias paralelas divergentes:

| Visão / Subsistema | Classe Responsável | Tipo de Derivação |
|---|---|---|
| **Cena 3D AIR (LOD 0–3 + MultiMesh + Tubos 3D)** | `HybridWorldRenderer.BuildProjectWorld` | Visualização 3D somente-leitura + overlays e animações LOD0 |
| **Simulação Hidráulica ISC (M2)** | `ProjectToHydraulicCompiler.Compile` | Compilação determinística para `HydraulicSimulationEngine` (GGA/PDA) |
| **Fluxograma de Processo 2D (PFD)** | `ProcessFlowsheetDeriver.Derive` + `FlowsheetCanvasControl` | Grafo 2D interativo; arraste 2D altera apenas `FlowsheetPosition2D` |
| **Lista de Materiais (BOM + CSV)** | `BomGenerator.Generate` / `ExportCsv` | Contagem lógica exata (1× por equipamento, metros reais de tubo, curvas/flanges/reduções; zero duplicação por LOD) |
| **Assistente de Engenharia** | `EngineeringAssistant.Analyze` | Diagnósticos determinísticos separados em `TopologicalStatic` vs `LiveSimulationPhysics` |

## 2. Separação de Camadas e Controle de Revisão

- **Core Puro (`.NET 8`, zero referência a Godot ou banco de dados):**
  - `IndustrialCatalog.cs`: carrega e valida `content/equipment/industrial_catalog_v1.json` (`0.4.0-m3-catalog`, 26 itens comerciais fictícios com fabricantes originais *Meridian Fluid Systems*, *HydroCore Drives*, *ValvTech Sul*, *AçoVale Tubulações*, *Vetor Instrumentação*, *Estruturas Vale Norte* e aviso explícito de não certificação).
  - `IndustrialProject.cs`: entidades `FacilityUnit`, `ProjectEquipment` (ID estável, catálogo, transform 3D, `EquipmentParameterOverrides`, `FlowsheetPosition2D`), `ProjectConnection` (waypoints 3D, comprimento real, curvas 90°, reduções, $K_{\text{menor}}$) e `PortCompatibilityAndRouter`.
  - `TransactionalProjectEditor.cs`: padrão *Command* com validação atômica antes de mutar o estado e histórico multi-etapas **Undo/Redo** (200 passos), incluindo remoção em cascata de conexões dependentes e reroteamento automático ao mover/girar equipamentos.
  - `DerivedEngineeringArtifacts.cs`: compilador ISC, gerador BOM/CSV, derivador PFD 2D e Assistente determinístico.
- **Revisões Incrementais:** `IndustrialProject` distingue `TopologyRevision` (alteração estrutural/física que exige recompilação ISC ou atualização 3D) de `VisualOnlyRevision` (renomeação ou reorganização 2D no fluxograma, que nunca invalida a cena 3D nem reinicia a física).

## 3. Roteamento Ortogonal 3D e Integração Física sem Dupla Contagem

1. **Validação de Portas (`PortCompatibilityAndRouter.ValidateConnection`):**
   - Bloqueia autoconexão, incompatibilidade de rede (`Water` vs `Power` vs `Signal`), conflito de sentido (`Inlet→Inlet`, `Outlet→Outlet`) e reutilização de flange hidráulico ocupado (orientando o jogador a inserir um `TEE-150`).
   - Permite diferença de diâmetro nominal inserindo automaticamente redução concêntrica (`ReducerCount`, $K_{\text{red}} = 0{,}35$) contabilizada na física e na BOM.
2. **Roteamento Manhattan 3D (`ComputeOrthogonalRoute`):**
   - Gera trecho reto obrigatório de saída de flange (`0,45 m`), plano de deslocamento ortogonal (ou pipe-rack elevado) e simplificação de pontos colineares.
   - Comprimento total $L$ e coeficiente localizado $K_{\text{total}} = K_{\text{ent/saí}} + N_{\text{curvas}} K_{90^\circ} + N_{\text{red}} K_{\text{red}}$ alimentam diretamente `PipeSpec` do motor M2 (Darcy-Weisbach).
   - **Sem dupla contagem de elevação:** a altura estática $z$ é carregada exclusivamente nos nós hidráulicos (`ProjectEquipment.ElevationM`), enquanto a tubulação contribui apenas com perda por atrito e perdas localizadas ao longo de $L$.

## 4. Persistência Separada (Projeto Editável vs Snapshot de Execução)

- **Projeto Editável (`*.ieproj.json`, `schemaVersion = "0.4.0-m3-project"`):** persistido via `ProjectJsonStore` (escrita atômica via `.tmp` + rotação `.bak`). Salva geometria 3D, conexões roteadas, parâmetros de projeto e posições 2D do PFD — nunca polui o projeto com estado transitório de simulação.
- **Snapshot de Execução Física (`*.iesim.json`, `schemaVersion = "0.2.0-m2-experimental"`):** persistido separadamente via `HydraulicJsonStateStore` no Modo de Teste.
- **Compatibilidade Verificada:** `ProjectJsonStore.LoadAnyCompatible()` identifica e carrega artefatos M0 (`0.1.0`), M2 (`0.2.0`) e M3 (`0.4.0`) sem misturar papéis.

## 5. Prontidão Estrutural para M4 (CLP / Automação)

Sem implementar lógica de M4 antecipadamente, o M3 já preserva:
- IDs estáveis (`StableId`) em todos os equipamentos, sensores (`VPT-10B`, `VFM-150`, `VLT-05`) e atuadores (`HCP-*`, `VCV-150`, `VGV-150`).
- Rede tipada `PortNetworkType.Signal` distinta de `Water` e `Power`.
- `CompiledEquipmentBinding` mapeando cada equipamento do projeto para seus respectivos nós, links e instrumentos no motor ISC.
