# Industrial Empire — Relatório Técnico do Marco M3 Engineering Workspace (`0.4.0`)

- **Data:** 2026-11-27
- **Versão / Marco:** `0.4.0` — **M3 Engineering Workspace** (**Candidato a Revisão Humana**)
- **Agente / Configuração Efetiva:** Google Antigravity — Gemini 4 Neon (High)
- **Hardware de Referência:** Windows 11 Pro (`10.0.26300`), Intel Core i5-1135G7 (4C/8T), 7,74 GiB RAM, Intel Iris Xe Graphics (Vulkan `1.4.323`), Godot `4.7.2-stable .NET (Mono)`, `.NET SDK 10.0.401` (`net8.0`), Blender `4.5.9 LTS`, FFmpeg `9.0.2`
- **Checkpoint Git M3:** `c9da0ac` (`c9da0ac08af952b1af877125e41e73975a360e5c`) / tag `v0.4.0-m3-candidate`
- **Backup Limpo M3:** `backups/IndustrialEmpire_M3_0.4.0_backup.zip` (`127,91 MB`, SHA-256: `3cd161583e3f2d6136d248c287e4e26d2bf7f65ccb0be1ddd0bdede97b7ae16b`)

---

## 1. Aprovação Formal do M2 e Preservação de Marcos Históricos

Conforme autorizado, a aprovação humana do **M2 Industrial Simulation Core (`0.3.0`)** foi registrada formalmente sem modificar retroativamente relatórios, tags ou backups históricos:
- Registro de aprovação: [M2_HUMAN_APPROVAL.md](../docs/decisions/M2_HUMAN_APPROVAL.md) e decisão **`DEC-016`** em [DECISION_REGISTER.md](../docs/decisions/DECISION_REGISTER.md).
- Marcos e backups históricos integralmente preservados e verificados no `verify-m3.ps1`:
  - **M0 (`0.1.0`):** `a106eca` (`d51d17c`), [M0_FOUNDATION_REPORT.md](M0_FOUNDATION_REPORT.md)
  - **M1 (`0.2.0`):** `9ecdffc` / `v0.2.0-m1-candidate` / `backups/IndustrialEmpire_M1_0.2.0_backup.zip` (`ac6bb13fd752e1740748e292370bb3184ad9a61e47b6895b7d9f103435dbc12a`)
  - **M1.1 AIR (`0.2.1`, APROVADO `DEC-015`):** `cf442f6` / `v0.2.1-m1.1-candidate` / `backups/IndustrialEmpire_M1_1_0.2.1_backup.zip` (`a1e803c46bcde5a1b70f6526a17257a2c86820fd486b11c5b6470ea2447fb407`)
  - **M2 ISC (`0.3.0`, APROVADO `DEC-016`):** `d9b10ee` / `v0.3.0-m2-candidate` / `backups/IndustrialEmpire_M2_0.3.0_backup.zip` (`f608c8ed243695147a1ee61b0e5106822abda5be5527505e774a861eb954d06a`)

---

## 2. Arquitetura: Fonte Única de Verdade (`ADR-006`)

Toda a engenharia do M3 reside no núcleo puro `.NET 8` (`src/IndustrialEmpire.Core/Engineering/` — zero dependência de Godot ou banco de dados, garantido por teste de reflexão em `SimulationCoreTests`):

- **Catálogo Orientado a Dados (`content/equipment/industrial_catalog_v1.json`, `IndustrialCatalog.cs`):**
  - Schema `0.4.0-m3-catalog` com **26 itens** comerciais fictícios originais em 9 famílias (*Storage*, *RotatingEquipment*, *Electrical*, *Valves*, *Piping*, *Fittings*, *Instrumentation*, *Boundaries*, *Structures*).
  - Fabricantes fictícios originais (*Meridian Fluid Systems*, *HydroCore Drives*, *ValvTech Sul*, *AçoVale Tubulações*, *Vetor Instrumentação*, *Estruturas Vale Norte*), dimensões reais, DN, portas tipadas (`Water`, `Power`, `Signal`), influência no solver (PT-BR/EN), preços fictícios de referência, prazos e aviso explícito de não certificação para engenharia real.
- **Modelo Autoritativo de Projeto (`IndustrialProject.cs`):**
  - Unifica unidades (`FacilityUnit`), equipamentos posicionados (`ProjectEquipment` com `StableId`, `SpatialTransform`, `EquipmentParameterOverrides` e `FlowsheetPosition2D` desacoplado) e conexões roteadas (`ProjectConnection` com waypoints 3D, comprimento real, curvas 90°, reduções e $K_{\text{menor}}$).
  - Separa `TopologyRevision` de `VisualOnlyRevision` para evitar reconstruções 3D desnecessárias em edições puramente visuais/2D.
- **Validação de Portas e Roteamento Ortogonal 3D (`PortCompatibilityAndRouter`):**
  - Rejeita autoconexão, incompatibilidade de rede (`Water↔Power`), conflito de sentido (`Inlet↔Inlet`, `Outlet↔Outlet`) e reuso de flange ocupado (sugerindo `TEE-150`).
  - Insere reduções concêntricas automáticas quando o DN do tubo difere da porta ($K_{\text{red}}=0{,}35$).
  - Roteamento Manhattan 3D com trecho reto obrigatório de saída de flange (`0,45 m`), gerando comprimento geométrico real $L$ e perdas localizadas $K$ diretamente para o `PipeSpec` do motor M2 — **sem dupla contagem de elevação estática**.
- **Edição Transacional com Undo/Redo (`TransactionalProjectEditor.cs`):**
  - 10 comandos atômicos com validação prévia e histórico de 200 etapas (incluindo exclusão em cascata de conexões dependentes e reroteamento automático ao mover/rotacionar equipamentos).
- **Visões Derivadas (`DerivedEngineeringArtifacts.cs`):**
  - `ProjectToHydraulicCompiler`: compila qualquer projeto do jogador diretamente no motor M2 `HydraulicSimulationEngine` (componentes acoplados e unidades independentes concorrentes, zero física fake de editor).
  - `BomGenerator`: agrupa equipamentos simulados, estruturais, metros reais de tubulação por especificação e curvas/flanges/reduções derivados com **zero duplicação por LOD** e exportação CSV RFC-4180.
  - `ProcessFlowsheetDeriver` + `FlowsheetCanvasControl`: PFD 2D interativo (clique foca no 3D; arraste 2D jamais altera coordenadas 3D nem a física).
  - `EngineeringAssistant`: diagnósticos determinísticos separados em `TopologicalStatic` vs `LiveSimulationPhysics`, com navegação direta por `TargetEquipmentId`.

---

## 3. Persistência Separada e Desafios Abertos de Engenharia

- **Separação Estrita (`ProjectJsonStore.cs`):**
  - Projeto editável (`*.ieproj.json`, `schemaVersion = "0.4.0-m3-project"`) salvo de forma atômica (`.tmp` + `.bak`) **sem poluir o projeto com estado transitório de simulação**.
  - Snapshot de execução física (`*.iesim.json`, `schemaVersion = "0.2.0-m2-experimental"`) salvo/restaurado separadamente no Modo de Teste.
  - Compatibilidade verificada por teste de integração (`LoadAnyCompatible`) lendo artefatos **M0 (`0.1.0`), M2 (`0.2.0`) e M3 (`0.4.0`)**.
- **5 Desafios Abertos de Engenharia (`EngineeringChallenges.cs`):**
  - `C01` Transferência Tanque-a-Tanque (`≥ 2,0 m³`), `C02` Seleção de Bomba para Demanda (`≥ 45 m³/h`, `≥ 95%`), `C03` Distribuição Ramificada Multi-Consumidor (`≥ 1 Tê + ≥ 2 Consumidores`, `≥ 90%`), `C04` Otimização de Diâmetro (`DN100` → `DN150/DN200`, perda total `≤ 4,5 m` com `≥ 40 m³/h`), `C05` Bombas em Paralelo com Retenção (`≥ 2 bombas + ≥ 2 VCK-150`, `≥ 85 m³/h` sem retorno).
  - Todos os 5 desafios possuem base opcional e avaliação física real no motor ISC sem impor layout único.

---

## 4. Auditoria Quantitativa Complementar da Hidráulica M2 (`H01`–`H12`)

Atendendo ao complemento quantitativo solicitado sobre o M2 (`reports/benchmarks_m3/m2_complementary_physics_audit.json`, 120 ticks, `dt = 0,5 s`, `60 s` simulados):

| Cenário | $Q_{\max}$ (m³/h) | $\sum \Delta H_{\text{tubo}}$ (m) | $P_{\text{hid}}$ (kW) | $P_{\text{eléc}}$ (kW) | $\eta_{\text{ef}}$ (%) | $E_{\text{eléc}}$ (kWh) | $E_{\text{hid}}$ (kWh) | Resíduo Máx. (m³/s) | Erro Massa (m³) | Status |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `H01` | 163,8 | 22,73 | 0,00 | 0,00 | — | 0,0000 | 0,0000 | `0,0E+00` | `3,1E-15` | **PASS** |
| `H02` | 214,9 | 3,08 | 0,00 | 0,00 | — | 0,0000 | 0,0000 | `0,0E+00` | `7,1E-15` | **PASS** |
| `H03` | 322,4 | 20,00 | 0,00 | 0,00 | — | 0,0000 | 0,0000 | `0,0E+00` | `0,0E+00` | **PASS** |
| `H04` | 138,0 | 2,56 | 5,17 | 8,54 | 60,5% | 0,1404 | 0,0843 | `6,9E-18` | `7,1E-15` | **PASS** |
| `H05` | 201,5 | 6,95 | 14,77 | 20,75 | 71,2% | 0,3458 | 0,2462 | `0,0E+00` | `0,0E+00` | **PASS** |
| `H06` | 72,0 | 0,47 | 6,72 | 9,57 | 70,2% | 0,1596 | 0,1120 | `6,9E-18` | `2,6E-14` | **PASS** |
| `H07` | 100,8 | 1,85 | 0,00 | 0,00 | — | 0,0000 | 0,0000 | `3,5E-18` | `0,0E+00` | **PASS** |
| `H08` | 122,8 | 6,05 | 6,56 | 9,87 | 66,5% | 0,1645 | 0,1094 | `3,5E-18` | `5,3E-14` | **PASS** |
| `H09` | 0,0 | 0,00 | 0,00 | 4,38 | 0,0% (shutoff) | 0,0737 | 0,0113 | `6,9E-18` | `4,4E-16` | **PASS** |
| `H10` | 36,0 | 0,09 | 0,00 | 0,00 | — | 0,0000 | 0,0000 | `0,0E+00` | `0,0E+00` | **PASS** |
| `H11` | 171,6 | 5,51 | 6,80 | 13,89 | 48,9% | 0,2250 | 0,1058 | `6,9E-18` | `2,0E-14` | **PASS** |
| `H12` | 149,4 | 2,51 | 12,77 | 20,40 | 62,6% | 0,3362 | 0,2105 | `1,7E-17` | `7,3E-14` | **PASS** |

O teste automatizado `ComplementaryM2PhysicsAudit_ValidatesPumpPowerEfficiencyAndEnergyIntegrationQuantitatively` comprova ainda $P_h = \rho g Q \Delta H$ dentro de `1e-3 W`, $P_e > P_h$ e integração temporal exata $\int P dt$ dentro de `1e-2 J`.

---

## 5. Benchmarks Progressivos M3 (Headless e Integrado em Godot)

### 5.1 Headless M3 (Edição + Roteamento + BOM + PFD + Save/Load + Compilação + Física ISC, Release, i5-1135G7)
Dados de referência coletados em `SimulationLab --m3-bench` (`reports/benchmarks_m3/m3_headless_benchmarks.json` e `.csv`):

| Escala | Equip. | Conexões | Colocar (ms) | Rotear (ms) | Undo/Redo (ms) | BOM (ms) | PFD (ms) | Save / Load (ms) | Compilar ISC (ms) | Física Méd. / P95 (ms) | Massa OK |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `M3_0025eq` | 25 | 20 | 0,015 | 0,024 | 0,095 | 0,16 | 0,10 | 3,9 / 20,2 | 0,5 | **0,258** / 0,405 | **True** |
| `M3_0100eq` | 100 | 80 | 0,027 | 0,080 | 0,305 | 0,14 | 0,16 | 5,6 / 25,5 | 2,2 | **1,145** / 2,288 | **True** |
| `M3_0500eq` | 500 | 400 | 0,116 | 0,296 | 0,966 | 0,44 | 0,78 | 27,3 / 55,1 | 35,8 | **6,388** / 10,264 | **True** |
| `M3_1000eq` | 1.000 | 800 | 0,150 | 0,251 | 1,683 | 0,95 | 2,66 | 45,8 / 90,8 | 26,4 | **13,970** / 20,299 | **True** |
| `M3_2500eq` | 2.500 | 2.000 | 0,174 | 0,484 | 1,854 | 1,84 | 2,77 | 48,7 / 90,5 | 94,0 | **12,427** / 16,621 | **True** |

### 5.2 Integrado em Godot 4.7.2 .NET (`forward_plus`, Intel Iris Xe — Projetos Editáveis M3 em Modo de Teste)
Dados em `reports/benchmarks_m3/integrated_raw/`:

| Cenário M3 | Resolução / Preset | Redes ISC | FPS Médio | 1% Low FPS | P95 Frame (ms) | Draw Calls | Compilar (ms) | Tick ISC (ms) | Sync Visual (ms) | RAM / VRAM (MB) | Referência M2 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `M3_Project_25eq` | `1600×900` Med | 5 | **39,68** | 25,70 | 29,17 | 83 | 26,0 | 0,72 | 0,56 | 70,1 / 215,4 | M2 S1: `31,74 FPS` |
| `M3_Project_100eq` | `1280×720` Med | 20 | **38,89** | 20,75 | 29,17 | 222 | 32,2 | 1,51 | 2,17 | 73,2 / 200,1 | M2 S2: `36,45 FPS` |
| `M3_Project_500eq` | `1280×720` Med | 100 | **31,43** | 10,44 | 76,67 | 335 | 57,8 | 10,31 | 6,71 | 74,2 / 199,4 | M2 S3: `32,86 FPS` |

> **Observação Honesta de Gargalo (500 eq):** o FPS médio em `500` equipamentos (`31,43 FPS`, `100` redes ISC ao vivo + `400` tubos roteados em MultiMesh) manteve paridade com o M2 (`32,86 FPS`), porém o `1% low` caiu para `10,44 FPS` nos frames em que o tick físico (`10,3 ms`) coincide com o redesenho completo das abas derivadas (`BOM` + `PFD` + `Assistente`) na UI. Otimização recomendada para o M4: atualizar BOM/PFD/Assistente sob demanda (apenas na aba ativa ou com *throttle* de 2–4 Hz em plantas `≥ 250` eq).

---

## 6. Visual QA M3 (Pass 1 → Pass 2) e Vídeo Construção-a-Operação

Foram geradas **12 capturas reais `1600×900`** (`reports/visual_qa_m3/m3_01_*.png` a `m3_12_*.png`) e o vídeo **`reports/visual_qa_m3/m3_build_to_simulate.mp4`** (`1280×720`, H.264, `110` frames, `5,5 s`, demonstrando construção a partir do projeto vazio até simulação hidráulica ao vivo com overlay de vazão).

A inspeção visual real das imagens do Pass 1 detectou e permitiu corrigir **2 defeitos críticos** antes do Pass 2 (registrados em `OL-013` e [VISUAL_QA.md](../docs/art/VISUAL_QA.md)):
1. Instâncias `MultiMesh` (LOD 1–3) invisíveis em `BuildProjectWorld` devido à inversão dos argumentos `sectorId`/`displayName` em `EquipmentEntity` — corrigido em `HybridWorldRenderer.cs`.
2. Quebra vertical letra-a-letra em rótulos inline de `HBoxContainer` na UI — corrigido com `AutowrapMode.Off` em `WorkspaceUiController.cs`.

---

## 7. Resumo de Quality Gates (M3 `0.4.0`)

| Gate | Status | Evidência Verificada |
|---|---|---|
| Aprovação formal M2 + preservação histórica | **PASS** | `DEC-016`, `M2_HUMAN_APPROVAL.md`, 3 tags e 3 backups intactos |
| Isolamento Core `.NET 8` + testes unitários/integração | **PASS** | **`68/68` xUnit PASS** (`56` preservados M0–M2 + `12` M3), `0` avisos/erros |
| Catálogo orientado a dados (`26` itens) + disclaimer | **PASS** | `content/equipment/industrial_catalog_v1.json` validado |
| Edição 3D, portas, roteamento 3D, Undo/Redo, PFD, BOM, Assistente | **PASS** | Testes unitários + integração + 12 PNGs + MP4 verificados |
| Desafios Abertos (`C01`–`C05`) + Auditoria M2 complementar | **PASS** | Todos os 5 desafios aprovados no ISC; `H01`–`H12` conservam massa e energia |
| Persistência separada (`0.4.0-m3-project` vs `0.2.0-m2-experimental`) | **PASS** | Round-trip atômico `.bak` + leitura compatível M0/M2/M3 |
| Pipeline automatizado `verify-m3.ps1` | **PASS** | `M3_VERIFY_ALL=PASS (188,95 s)` (inclui `verify-m0/m1/m1.1/m2`) |
| Exportação binário Windows `.exe` | **BLOCKED** | Templates Godot `4.7.2.stable.mono` (~1,15 GB) mantidos adiados conforme política |
| Aprovação Humana do M3 antes do M4 | **PENDING HUMAN APPROVAL** | Aguardando teste interativo e autorização expressa do fundador |

---

## 8. Recomendação de Modelo para o Próximo Marco (M4 — CLP Virtual / Automação)

Seguindo [MODEL_POLICY.md](../docs/development/MODEL_POLICY.md):
- **Recomendação Principal:** **Gemini 4 Neon com esforço `High`** para arquitetura, blocos de CLP virtual (FBD/temporizadores/intertravamentos), HMI básico e integração UI/Godot — escalando para **`Extra`** apenas se surgirem problemas críticos de determinismo em malhas fechadas de controle (PID/oscilação entre solver hidráulico e varredura do CLP).
- **Alternativa Econômica para Tarefas Simples/Rotineiras:** **Gemini 4 Hydrogen (`High`)** para ajustes pontuais de UI, documentação ou testes adicionais.
