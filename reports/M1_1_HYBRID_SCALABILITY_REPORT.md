# Relatório Final — M1.1 Hybrid Art & Scalability (`0.2.1`)

- **Projeto:** Industrial Empire
- **Marco / Versão:** M1.1 Hybrid Art & Scalability (`0.2.1`) — Direção **Adaptive Industrial Realism (AIR)**
- **Data:** 2026-11-27
- **Agente Principal / Modelo Efetivo:** Google Antigravity — Gemini 4 Neon (High)
- **Hardware de Referência Real:** Windows 11 Pro 64-bit (`10.0.26300`), Intel Core i5-1135G7 (4C/8T @ 2.40 GHz), ~7.74 GiB RAM utilizável, Intel Iris Xe Graphics (Vulkan `1.4.323`, driver `32.0.101.7088`, `1920×1080 @ 60 Hz`), `C:\` ~126 GB livres
- **Baseline Preservado:** M0 (`a106eca`), M1 (`9ecdffc`, tag `v0.2.0-m1-candidate`, backup `backups/IndustrialEmpire_M1_0.2.0_backup.zip` intactos)
- **Checkpoint M1.1:** `7abb46b` (`7abb46bb168c57e23761c9f7257d674aa69e4668`) / tag `v0.2.1-m1.1-candidate`
- **Backup Limpo M1.1:** `backups/IndustrialEmpire_M1_1_0.2.1_backup.zip` (`87.58 MB`, SHA-256 `a1e803c46bcde5a1b70f6526a17257a2c86820fd486b11c5b6470ea2447fb407`)

---

## 1. Resumo Executivo

O marco intermediário **M1.1 (`0.2.1`)** implementou e validou na engine real (`Godot 4.7.2-stable .NET` + C# + `.NET 8` Core puro) a direção artística híbrida aprovada conceitualmente pelo fundador — **Adaptive Industrial Realism (AIR)** (`DEC-014`, `ADR-004`) — combinando o detalhamento técnico próximo da Proposta A com a legibilidade operacional limpa da Proposta B e proxies procedurais leves (`LOD 2` e `LOD 3`), sob uma única paleta PBR calibrada e sem duplicação de ecossistema de assets.

Principais conquistas comprovadas com evidências reais no hardware de referência (`Intel Iris Xe` / `8 GB RAM`):
1. **Separação estrita entre Equipamento e Representação Visual:** Entidades identificáveis de equipamento (`EquipmentEntity`, IDs estáveis, portas, transformadas, estado operacional e revisão) vivem em `src/IndustrialEmpire.Core/EquipmentDomain.cs` (zero dependência de Godot), enquanto `HybridWorldRenderer.cs` gerencia LOD visual `0–3`, batching `MultiMeshInstance3D` por setor e seleção analítica em C# sem colliders físicos redundantes.
2. **Reuso integral do M1 + 36 proxies leves (`LOD 2`/`LOD 3`):** Os `36` GLBs e `18` `.blend` do M1 foram preservados intactos (`technical` -> `LOD 0`, `diorama` -> `LOD 1`), complementados por `36` proxies leves gerados via Blender `4.5.9 LTS` (`build_lod_proxies.py`), totalizando `83` assets validados em `assets/ASSET_REGISTRY.json`.
3. **Escalabilidade real de 25 a 2.500 equipamentos identificáveis (`S1`–`S5`):**
   - `S1 (25 eq)` @ `1600×900 Medium` (`3×60s`): **`30.7 FPS`** (`P95 35.6 ms`, `85` draws, `62 MB` RAM, `201 MB` VRAM).
   - `S3 (500 eq + 418 props)` @ `1280×720 Medium` (`3×60s`): **`31.0 FPS`** (`P95 34.7 ms`, `200` draws, `83 MB` RAM, `187 MB` VRAM) e **`30.0 FPS`** @ `1600×900 Low`.
   - `S4 (1.000 eq + props, 25% updates/tick)` @ `1280×720 Medium`: **`29.5 FPS`** (`mediana 30.0`, `P95 36.4 ms`, `354` draws, `0.75 ms` sync).
   - `S5 (2.500 eq + props, 25% updates/tick)` @ `1280×720 Low`: **`27.5 FPS`** (`mediana 28.0`, `P95 40.9 ms`, `511` draws, `1.57 ms` sync, `180 MB` VRAM).
4. **Atualizações simultâneas sem perda de FPS:** Atualizar **100% dos 500 equipamentos (`S3`) a cada tick** custou `0.267 ms` (driver de estado) + `0.800 ms` (`MultiMesh.SetInstanceColor`), mantendo **`31.5 FPS`** (custo zero de draw calls adicionais).
5. **Descoberta empírica de renderer em escala (`ADR-004` / `OL-009`):** Diferente do cenário pequeno do M1 (`10 eq`), em escala real (`500–2.500 eq`) o **Vulkan `forward_plus` vence o OpenGL `gl_compatibility`** com folga tanto em FPS médio quanto em estabilidade (`P95` 2× a 3,4× menor).
6. **Zero regressões M0/M1:** Todos os testes unitários e de integração (`23/23` xUnit), smoke headless Godot (`M0`), verificação M1 e preservação da tag/backup `0.2.0` passaram integralmente.

> **Aviso de Governança:** A direção conceitual AIR está aprovada (`DEC-014`), mas a **implementação concreta do M1.1 permanece `PENDING HUMAN APPROVAL`** (`m1_human_pilot_approved = false`). Nenhum trabalho do M2 (solver hidráulico, física térmica, automação definitiva, economia ou Workshop) foi iniciado, e os Export Templates do Godot continuam adiados conforme instrução do usuário.

---

## 2. Classificação dos Critérios de Aceitação (Quality Gates M1.1)

| Critério / Gate | Status | Evidência Verificável |
|---|---|---|
| Preservação integral M0 (`0.1.0`) e M1 (`0.2.0`) | **PASS** | Tag `v0.2.0-m1-candidate` (`9ecdffc`), `backups/IndustrialEmpire_M1_0.2.0_backup.zip` (SHA-256 verificado), `reports/visual_qa/` e `reports/benchmarks/` intactos |
| Regressão automatizada M0 + M1 + M1.1 | **PASS** | `verify-m1.1.ps1` -> `M1_1_VERIFY_ALL=PASS`; `23/23` testes xUnit (`11` Core + `12` Integration); build Godot/Core com `0` warnings e `0` errors |
| Arquitetura pura `.NET 8` (equipamento vs visual) | **PASS** | `EquipmentDomain.cs` (Core, zero refs Godot, validado por reflection test) + `ScalabilityScenarioGenerator.cs` (Application) + `HybridWorldRenderer.cs` (Game) |
| Direção artística única AIR + LOD visual `0–3` com histerese | **PASS** | `VisualProposal.AdaptiveHybrid` (17 slots PBR unificados), `AdaptiveLodEvaluator` (`±15%` histerese + boost de seleção), `HybridLodDomainTests.cs` |
| Reuso da biblioteca M1 + proxies LOD2/LOD3 rastreados | **PASS** | `36` GLBs M1 + `18` `.blend` intactos; `36` proxies novos (`lod2/`, `lod3/`); `assets/ASSET_REGISTRY.json` (`83` assets, schema `0.2.1-m1.1`, `VALIDATION PASS`) |
| Cenários determinísticos `S1`–`S5` (`25` a `2.500` eq) | **PASS** | `ScalabilityScenarioGenerator` determinístico com digest SHA-256 canônico validado em `M11ScalabilityTests.cs` |
| Atualizações simultâneas de estado operacional demonstrativo | **PASS** | `SimultaneousEquipmentStateDriver` + `SyncOperationalStatesToVisuals` (`MultiMesh.SetInstanceColor`), medido em `0%`, `25%` e `100%` |
| Capturas reais de Visual QA + vídeo contínuo de navegação | **PASS** | `13` PNGs `1600×900` + `air_scale_navigation.mp4` (`120` frames @ 30 FPS) em `reports/visual_qa_m1_1/`, inspecionados Pass 1 -> Pass 2 (`OL-008`) |
| Benchmarks progressivos reproduzíveis em hardware real | **PASS** | `28` execuções reais (incl. `3×60s` em `S1`/`S2`/`S3`, `S4`, `S5`, modos, renderers, resoluções, presets e estado simultâneo) em `reports/benchmarks_m1_1/` |
| UI localizada PT-BR/EN + diagnóstico + seletor de cenários/setores | **PASS** | `PilotUiController.cs`, `PilotLocalization.cs`, capturas `air_ui_s3_ptbr.png` e `air_ui_s3_en.png` |
| Distinção explícita LOD visual vs futuras camadas de simulação (`L0–L3`) | **PASS** | Documentada em `docs/architecture/HYBRID_LOD_AND_SCALABILITY.md`, `ADR-004` e neste relatório |
| Segurança operacional, higiene Git, checkpoint local e backup limpo | **PASS** | Sem remotos, sem alterações fora do workspace, sem gastos/IA local; tag `v0.2.1-m1.1-candidate` + `backups/IndustrialEmpire_M1_1_0.2.1_backup.zip` |
| Exportação executável Windows (`.exe`) | **BLOCKED** | Export Templates `4.7.2.stable.mono` (~1,15 GB) mantidos adiados conforme autorização do usuário |
| Aprovação humana final da implementação concreta AIR (`0.2.1`) | **PENDING HUMAN APPROVAL** | `m1_human_pilot_approved = false` até revisão visual e teste interativo do usuário na engine |

---

## 3. Decisões Implementadas e Comparação `0.2.0` → `0.2.1`

| Dimensão | M1 (`0.2.0`) | M1.1 (`0.2.1`) |
|---|---|---|
| Identidade Visual | Duas propostas concorrentes (`A: Technical` vs `B: Diorama`) | Identidade única adaptativa **AIR** (`VisualProposal.AdaptiveHybrid`) preservando comparadores isolados `Technical` e `Diorama` |
| Níveis de Detalhe (LOD) | Sem LOD dinâmico (perfil único por cena) | **4 níveis (`LOD 0–3`)** com distância + tamanho projetado + viés de qualidade + histerese `±15%` + boost no equipamento selecionado |
| Assets 3D | `36` GLBs (`18` `technical` + `18` `diorama`) + `18` `.blend` (`47` assets no registry) | Mesmos `36` GLBs + `18` `.blend` preservados + **`36` proxies leves** (`lod2/`, `lod3/`) -> **`83` assets** validados no registry |
| Modelo de Equipamento | `PilotStationBuilder` montava nós diretamente no Godot | `EquipmentEntity` puro em `.NET 8` (`Core`) + `ScalabilityScenarioGenerator` (`Application`) desacoplados de `HybridWorldRenderer` (`Game`) |
| Estratégia de Renderização | Nós individuais (`~51` draws para `10` equipamentos) | `LOD 0` em nós animados (teto `40`, selecionado priorizado) + **`MultiMeshInstance3D` agrupado por setor** para `LOD 1–3` e infraestrutura + seleção analítica C# |
| Escala Validada | `10` equipamentos (`EST-VM-01`) | `PilotM1 (10)`, `S1 (25)`, `S2 (100)`, `S3 (500)`, `S4 (1.000)`, `S5 (2.500)` equipamentos identificáveis + props de infraestrutura |
| Atualização de Estado | Animação demonstrativa simples na estação piloto | `SimultaneousEquipmentStateDriver` (`0%` / `25%` / `100%` por tick) sincronizado via `MultiMesh.SetInstanceColor` (zero draw calls extras) |
| Evidência de Renderer | `forward_plus` > `mobile` (`10 eq`); `gl_compatibility` era mais rápido em cena pequena | `forward_plus` comprovado superior a `gl_compatibility` em escala real (`S3–S5`) em FPS médio, `1% Low` e `P95` (`ADR-004` / `OL-009`) |

### Distinção Explícita: LOD Visual vs Futuras Camadas de Simulação (`L0–L3`)
- **LOD Visual (`EquipmentVisualLod` 0–3, implementado no M1.1):** Atua exclusivamente na apresentação 3D (malha, batching `MultiMesh`, sombras). Alterar LOD visual nunca altera IDs, conexões, estados ou regras do domínio.
- **Camadas de Simulação (`L0–L3` em `TECHNICAL_ARCHITECTURE.md`, futuras no M2+):** Governarão fidelidade física/econômica e agendamento de solvers (ex.: planta hidráulica ativa vs agregação regional). Os dois conceitos são ortogonais e permanecem desacoplados por arquitetura.

---

## 4. Cenários Determinísticos Gerados (`S1`–`S5`)

Gerados deterministicamente por `ScalabilityScenarioGenerator.Generate(scenarioId, seed: 20261127)` com contagem exata de equipamentos identificáveis separada de props de infraestrutura:

| Cenário | Equipamentos Identificáveis | Setores | Props de Infraestrutura | Total de Objetos 3D | Batches MultiMesh | Papel no Teste |
|---|---:|---:|---:|---:|---:|---|
| `PilotM1` | `10` | `1` | `35` | `45` | — | Compatibilidade retroativa da estação piloto `EST-VM-01` |
| `S1` | `25` | `1` | `43` | `68` | `8` | Unidade industrial única (2 baias completas + 1 booster) |
| `S2` | `100` | `2` | `106` | `206` | `20` | Planta pequena (comparação controlada entre modos de renderização) |
| `S3` | `500` | `6` | `418` | `918` | `62` | Complexo industrial médio (50 baias; referência principal de escala, QA e estado simultâneo) |
| `S4` | `1.000` | `12` | `836` | `1.836` | `91` | Grande complexo industrial (100 baias; teste de escalabilidade avançada) |
| `S5` | `2.500` | `25` | `2.063` | `4.563` | `151` | Estresse extremo (250 baias; mapeamento honesto de limites em GPU integrada) |

---

## 5. Benchmarks Progressivos em Hardware Real (`28` Execuções)

Fonte integral dos dados brutos: `reports/benchmarks_m1_1/raw/*.json` e `reports/benchmarks_m1_1/M1_1_BENCHMARK_SUMMARY.md`.
- **VSync:** Desabilitado (`--m11-bench`).
- **Sonda térmica:** Indisponível sem privilégios administrativos do Windows (`WMI MSAcpi_ThermalZoneTemperature requires elevation`, registrado em `reports/benchmarks_m1_1/thermal_probe.txt`); entretanto, as **3 repetições consecutivas de 60s** em `S1`, `S2` e `S3` exibiram variância `≤ 0.5 FPS` entre R1, R2 e R3, comprovando ausência de thermal throttling severo durante sessões sustentadas.

### 5.1 Comparação Controlada de Modos em `S2` (`100` Equipamentos, `1280×720`, Medium, `forward_plus`)

| Modo de Renderização | Avg FPS | Med FPS | 1% Low | P95 / P99 (ms) | Draws | Triângulos | Distribuição LOD 0/1/2/3 | RAM / VRAM | Load |
|---|---:|---:|---:|---:|---:|---:|---|---|---:|
| `TechnicalIsolated` (Proposta A isolada) | `32.9` | `32.1` | `24.8` | `34.72 / 37.27` | `205` | `129.500` | `100 / 0 / 0 / 0` | `62.9 / 185 MB` | `1855 ms` |
| `DioramaIsolated` (Proposta B isolada) | `48.0` | `46.7` | `38.9` | `23.33 / 25.00` | `186` | `88.232` | `0 / 100 / 0 / 0` | `62.6 / 185 MB` | `1221 ms` |
| `AirLodNodes` (AIR LOD em nós) | `36.0` | `36.0` | `30.4` | `31.67 / 31.98` | `179` | `58.110` | `0 / 37 / 55 / 8` | `62.7 / 185 MB` | `1084 ms` |
| `AirHybridInstanced` (AIR MultiMesh por setor) | `34.1` | `33.8` | `23.5` | `32.41 / 34.32` | `171` | `92.878` | `0 / 37 / 55 / 8` | `64.9 / 185 MB` | `1194 ms` |

*Análise honesta:* Em `S2` (`100 eq`), `DioramaIsolated` lidera em FPS porque usa shaders sem amostragem de mapas PBR fotográficos (menor banda de fragmento na Iris Xe), enquanto `AIR` mantém as texturas PBR calibradas da Proposta A para preservar identidade visual unificada. `AirHybridInstanced` já reduz draw calls para `171` em `S2` e se torna indispensável a partir de `S3` (`500`–`2.500 eq`), mantendo draw calls em apenas `184–511` para milhares de objetos.

### 5.2 Benchmarks Primários Sustentados (`3 × 60s`, `forward_plus`, `AirHybridInstanced`, Medium)

| Cenário | Resolução (`3×60s`) | R1 / R2 / R3 (Avg FPS) | Média Avg FPS | Mediana FPS | 1% Low | P95 / P99 (ms) | Draws | Triângulos | Pico RAM / VRAM |
|---|---|---|---:|---:|---:|---:|---:|---:|---|
| **S1 (`25 eq`)** | `1600×900` | `30.78 / 30.50 / 30.76` | **`30.7`** | `30.0` | `20.9` | `35.57 / 38.21` | `85` | `35.482` | `62.4 / 201 MB` |
| **S2 (`100 eq`)** | `1600×900` | `26.43 / 26.15 / 26.64` | **`26.4`** | `26.4` | `18.7` | `42.19 / 44.94` | `168` | `97.928` | `70.6 / 201 MB` |
| **S3 (`500 eq`)** | `1280×720` | `31.02 / 31.11 / 30.91` | **`31.0`** | `31.3` | `19.8` | `34.72 / 36.99` | `200` | `77.694` | `83.2 / 187 MB` |

### 5.3 Condições Separadas em `S3` (`500` Equipamentos, `1280×720`, Medium, `forward_plus`)

| Condição Testada | Câmera | Seleção | Taxa Estado | Avg FPS | 1% Low | P95 (ms) | State Driver (ms) | Visual Sync (ms) | Draws |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| Cena estática | `static` | Não | `0%` | `31.5` | `27.6` | `33.33` | `0.000` | `0.000` | `212` |
| Navegação contínua (`sweep`) | `sweep` | Não | `0%` | `30.0` | `14.5` | `35.92` | `0.000` | `0.000` | `226` |
| Navegação + equipamento selecionado | `sweep` | Sim | `0%` | `31.5` | `19.6` | `34.72` | `0.000` | `0.000` | `237` |
| Atualização simultânea (`25%` = `125 eq/tick`) | `sweep` | Não | `25%` | `30.9` | `16.6` | `34.72` | `0.118` | `0.415` | `222` |
| Atualização simultânea (`100%` = `500 eq/tick`) | `sweep` | Não | `100%` | `31.5` | `18.0` | `34.72` | `0.267` | `0.800` | `226` |

### 5.4 Escala `S3` / `S4` (`1.000 eq`) / `S5` (`2.500 eq`), Resoluções, Presets e `Forward+` vs `Compatibility`

| Execução | Renderer | Cenário (Eq) | Res / Preset | Avg FPS | Med FPS | 1% Low | P95 / P99 (ms) | Draws | Triângulos | RAM / VRAM |
|---|---|---|---|---:|---:|---:|---:|---:|---:|---|
| `rend_s3_forward_plus_720p_med` | `forward_plus` | `S3 (500)` | `1280×720 Med` | **`30.0`** | `30.0` | `14.5` | `35.92 / 43.68` | `226` | `76.186` | `68.7 / 185 MB` |
| `rend_s3_compat_gl_720p_med` | `gl_compatibility` | `S3 (500)` | `1280×720 Med` | `26.0` | `29.6` | `8.3` | `78.54 / 110.99` | `334` | `75.286` | `51.9 / 101 MB` |
| `res_s3_air_900p_low` | `forward_plus` | `S3 (500)` | `1600×900 Low` | **`30.0`** | `30.0` | `19.9` | `36.52 / 40.75` | `219` | `59.866` | `73.7 / 191 MB` |
| `res_s3_air_900p_med` | `forward_plus` | `S3 (500)` | `1600×900 Med` | `22.7` | `23.1` | `9.3` | `50.00 / 67.50` | `224` | `75.546` | `73.7 / 202 MB` |
| `res_s3_air_900p_high` | `forward_plus` | `S3 (500)` | `1600×900 High` | `11.9` | `12.0` | `9.4` | `88.12 / 93.42` | `262` | `145.946` | `69.4 / 264 MB` |
| `res_s3_air_1080p_med` | `forward_plus` | `S3 (500)` | `1920×1080 Med` | `17.8` | `17.4` | `13.3` | `61.14 / 66.28` | `233` | `76.810` | `75.5 / 218 MB` |
| `scale_s4_1000eq_fp_720p_med` | `forward_plus` | `S4 (1.000)` | `1280×720 Med` | **`29.5`** | `30.0` | `15.7` | `36.39 / 40.16` | `354` | `115.772` | `84.4 / 187 MB` |
| `scale_s4_1000eq_fp_900p_low` | `forward_plus` | `S4 (1.000)` | `1600×900 Low` | **`28.9`** | `30.0` | `12.8` | `41.67 / 51.37` | `327` | `99.372` | `75.7 / 191 MB` |
| `scale_s4_1000eq_compat_720p_med` | `gl_compatibility` | `S4 (1.000)` | `1280×720 Med` | `20.5` | `24.2` | `7.0` | `122.90 / 139.05` | `415` | `114.608` | `56.0 / 102 MB` |
| `scale_s5_2500eq_fp_720p_low` | `forward_plus` | `S5 (2.500)` | `1280×720 Low` | **`27.5`** | `28.0` | `12.2` | `40.93 / 46.16` | `511` | `206.134` | `70.5 / 180 MB` |
| `scale_s5_2500eq_compat_720p_low` | `gl_compatibility` | `S5 (2.500)` | `1280×720 Low` | `25.7` | `29.2` | `8.4` | `80.81 / 107.03` | `534` | `204.504` | `48.0 / 100 MB` |

---

## 6. Evidências Visuais Reais (Visual QA + Vídeo Contínuo)

Todas as capturas foram renderizadas diretamente no Godot `4.7.2-stable .NET` (`forward_plus`, sem pós-produção externa) em `reports/visual_qa_m1_1/`:
- **Inspeção técnica próxima (`LOD 0`):** `air_closeup_lod0.png`
- **Progressão de escala:** `air_s1_25eq_unit.png`, `air_s3_500eq_complex.png`, `air_s3_500eq_lod_overlay.png`, `air_s4_1000eq_complex.png`
- **Comparação controlada em `S2`:** `compare_s2_tech_isolated.png`, `compare_s2_diorama_isolated.png`, `compare_s2_air_hybrid.png`
- **Presets gráficos em `S2`:** `air_s2_quality_low.png`, `air_s2_quality_medium.png`, `air_s2_quality_high.png`
- **Interface PT-BR / EN + Diagnóstico em `S3`:** `air_ui_s3_ptbr.png`, `air_ui_s3_en.png`
- **Vídeo contínuo de navegação de escala (120 frames, `1280×720`, 30 FPS):** `reports/visual_qa_m1_1/air_scale_navigation.mp4` (`8,4 MB`, FFmpeg `9.0.2`).

### Otimização e Correção Visual Real (Pass 1 → Pass 2, `OL-008`)
Na inspeção visual da Pass 1, identificamos que os proxies `LOD 2`/`LOD 3` de `catwalk_platform_module` e `tank_vertical_20m3` usavam blocos sólidos amarelos para aproximar guarda-corpos (parecendo telhados/tampas amarelas em vista de complexo). Corrigimos `art-source/procedural/build_lod_proxies.py` substituindo volumes sólidos por guarda-corpos perimetrais vazados e calibramos os limiares (`Lod1=54 m`, `Lod2=112 m`), re-exportamos os 36 proxies, validamos o registry (`83` assets) e confirmamos na Pass 2 transições visuais limpas e coerentes.

### Avaliação Preliminar de Qualidade Artística (Sujeita a Aceite Humano)
- **Pontos fortes:** Coerência cromática e de rugosidade preservada entre `LOD 0` e `LOD 3`; silhuetas industriais legíveis até `1.000+` equipamentos; ausência de saturação artificial, bloom exagerado ou aparência genérica de IA; UI empresarial densa, limpa e bilíngue (`PT-BR`/`EN`).
- **Pontos para futura evolução (M2+):** Criar variantes leves de material para `LOD 2`/`LOD 3` (albedo/rugosidade constantes sem leitura de normal/AO map em distância longa) para recuperar `+20–30%` de taxa de preenchimento em `900p/1080p` na GPU integrada; adicionar variação arquitetural de galpões, pipe-racks principais e vias internas quando a arte definitiva for autorizada.

---

## 7. Limites Encontrados, Regressões e Testes Executados

### Limites Reais Encontrados (Sem Mascaramento)
1. **Largura de banda de pixel/sombra na Intel Iris Xe:** Em `S3` (`500 eq`), `1600×900 Medium` cai para `22.7 FPS`, `1920×1080 Medium` para `17.8 FPS` e `1600×900 High` (SSAO + MSAA 2×) para `11.9 FPS`. Portanto, na GPU integrada de referência, a zona confortável de `~30 FPS` é `1280×720 Medium` ou `1600×900 Low` até `S4 (1.000 eq)`, e `1280×720 Low` em `S5 (2.500 eq, 27.5 FPS)`. `1080p Medium/High` a `60 FPS` requer GPU dedicada.
2. **Estabilidade de `1% Low` em `sweep` de câmera:** Durante movimento rápido com re-batching de setores, o `1% Low` cai para `12–21 FPS` (`forward_plus`), vs `27.6 FPS` em câmera estática. Pool pré-alocado de buffers `MultiMesh` com dirty-flag por setor poderá suavizar ainda mais esse pico em M2+.
3. **Sonda térmica Windows:** Indisponível sem elevação de administrador (regra de segurança preservada; sem contornar permissões).
4. **Exportação `.exe` Windows:** Segue `BLOCKED` (templates adiados por decisão do usuário).

### Testes Executados e Regressões
- **Regressões M0/M1:** `0` regressões detectadas.
- **Suíte xUnit (`23/23 PASS`):**
  - `IndustrialEmpire.Core.Tests` (`11/11 PASS`): `7` testes M0 (incluindo isolamento de assembly via reflection e determinismo) + `4` novos testes M1.1 (`HybridLodDomainTests.cs`: isolamento de `EquipmentDomain`, histerese anti-oscilação, boost de seleção, preservação de ID/portas/estado durante transições de LOD).
  - `IndustrialEmpire.Integration.Tests` (`12/12 PASS`): `2` testes M0 + `2` testes M1 + `8` novos casos M1.1 (`M11ScalabilityTests.cs`: contagens exatas `PilotM1`/`S1`–`S5`, determinismo de layout SHA-256, driver de estado simultâneo, integridade dos `36+36` GLBs e registry de `83` assets).
- **Pipeline mestre `tools/automation/verify-m1.1.ps1`:** `M1_1_VERIFY_ALL=PASS` (executa `verify-m1.ps1` -> `verify-m0.ps1`, valida tag `v0.2.0-m1-candidate`, backup `0.2.0`, `83` assets e todas as capturas/vídeo M1.1).

---

## 8. Aprendizados Operacionais Registrados

Registrados em `docs/development/OPERATIONAL_LEARNING.md`:
- **`OL-008`:** Proxies LOD2/LOD3 com caixas sólidas de guarda-corpo criam artefatos de "telhado/tampa amarela" em vistas de complexo; sempre preservar espaço negativo com perfis perimetrais finos e validar via capturas reais.
- **`OL-009`:** O ranking de renderers inverte em escala industrial (`500–2.500 eq`): `forward_plus` supera `gl_compatibility` em FPS médio e frame pacing (`P95` até 3,4× menor), mantendo `gl_compatibility` apenas como fallback de baixa VRAM.

---

## 9. Checkpoint Git, Backup e Restauração

- **Branch local:** `main` (sem remotos configurados).
- **Tags preservadas:** `v0.2.0-m1-candidate` (`9ecdffc`) intacta + nova tag `v0.2.1-m1.1-candidate` (apontando para a finalização de `7abb46b`).
- **Backups limpos em `backups/` (excluem `.tools/`, `.godot/`, `bin/`, `obj/`, `backups/`):**
  - M1 (`0.2.0`, preservado): `backups/IndustrialEmpire_M1_0.2.0_backup.zip` (`49.6 MB`, `SHA-256: ac6bb13fd752e1740748e292370bb3184ad9a61e47b6895b7d9f103435dbc12a`)
  - M1.1 (`0.2.1`, novo): `backups/IndustrialEmpire_M1_1_0.2.1_backup.zip` (`87.58 MB`, `SHA-256: a1e803c46bcde5a1b70f6526a17257a2c86820fd486b11c5b6470ea2447fb407`)
- **Restauração segura:** Extrair o `.zip` em pasta limpa (ou usar `git checkout v0.2.1-m1.1-candidate`), garantir `.tools/godot-dotnet/` e `.tools/blender/` conforme `docs/development/SETUP.md`, e executar `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m1.1.ps1`.

---

## 10. Recomendações para M2 (Aguardando Autorização)

1. **Após revisão humana do M1.1:** Se o usuário aprovar a implementação concreta AIR (`0.2.1`), registrar `m1_human_pilot_approved = true` via decisão formal antes de iniciar expansão de catálogo em escala.
2. **M2 Industrial Simulation Core (`0.3.0`) — Somente após autorização explícita:** Implementar o solver hidráulico inicial determinístico em `IndustrialEmpire.Core` (conservação de massa, tanques, bombas, válvulas, sensores, energia e desgaste básico) acoplado diretamente às entidades `EquipmentEntity` e portas já estabelecidas no M1.1, sem reescrever o renderer.
3. **Recomendação de Modelo para o M2 (conforme `docs/development/MODEL_POLICY.md`):**
   - **Marco:** M2 Industrial Simulation Core (`0.3.0`)
   - **Modelo Preferencial:** `Gemini 4 Neon`
   - **Esforço:** `Extra` para modelagem/estabilidade numérica do solver hidráulico e conservação de massa; `High` nas demais tarefas de integração e UI mínima de inspeção
   - **Alternativa Econômica:** `Gemini 4 Hydrogen` (`High`) para suítes de testes bem especificadas e scripts auxiliares
   - **Motivo:** Solvers físicos determinísticos com tolerâncias `double`, conservação de massa e invariantes de rede exigem raciocínio matemático rigoroso para evitar instabilidade numérica e regressões silenciosas.
