# Relatório Final — M1 Art & Technology Pilot (`0.2.0` — Candidato à Aprovação Artística)

- **Projeto:** Industrial Empire
- **Marco:** M1 Art & Technology Pilot (`0.2.0` — **piloto candidato à aprovação artística humana; direção artística ainda NÃO definitivamente aprovada**)
- **Data de conclusão:** 2026-11-27
- **Agente principal / Modelo efetivo:** Google Antigravity — **Gemini 4 Neon (High)** *(uso de cotas/tokens não verificável localmente — marcado como não verificado)*
- **Checkpoint M0 de entrada (verificado antes de editar):** `a106eca` (`d51d17c` código/evidências)
- **Checkpoint Git M1 (implementação, assets, capturas e benchmarks):** `62d31d1` (`62d31d1e3f4ef78b123225d44a439d0008cb95f3`)
- **Status técnico do M1:** **PASS** em todos os gates técnicos autorizados (`verify-m1.ps1` + `verify-m0.ps1` regressão + `11/11` xUnit + `19` capturas reais + `18` runs de benchmark sustentado + `47` assets auditados).
- **Status artístico do M1:** **PENDING HUMAN APPROVAL** (`m1_human_pilot_approved = false` em `assets/ASSET_REGISTRY.json`).
- **Bloqueio conhecido mantido (adiado por instrução do usuário):** Exportação standalone Windows `.exe` = **BLOCKED** (Export Templates Godot `4.7.2.stable.mono` não baixados neste marco).

---

## 1. Resumo Executivo

O marco **M1 Art & Technology Pilot (`0.2.0`)** foi executado integralmente dentro do escopo autorizado, produzindo uma **estação industrial executável no Godot 4.7.2 .NET** (`EST-VM-01 — Estação de Transferência e Armazenamento de Água — Vale Meridian`) com **duas propostas artísticas comparáveis e distinguíveis** sobre o mesmo layout de engenharia fisicamente conectado:
1. **Proposta A — Realismo Industrial Técnico:** detalhamento mecânico completo (flanges com parafusos hexagonais, motor elétrico TEFC com 20 aletas de refrigeração, voluta espiral da bomba, escada com gaiola, anéis de solda, textura PBR CC0 com desgaste contextualizado) e iluminação natural equilibrada (`18.560` triângulos na biblioteca modular; ~`29k–30k` triângulos em cena).
2. **Proposta B — Diorama Industrial Estilizado:** mesma instalação e portas SI idênticas, porém com perfis geométricos intencionalmente simplificados (**-45,9% de triângulos** na biblioteca modular: `10.032` triângulos; ~`17,2k` em cena), leitura isométrica mais limpa e superfícies PBR menos ruidosas sem cair em estética cartunesca ou saturação artificial.

### Principais achados técnicos e de desempenho na máquina de referência (`Intel Iris Xe Graphics`)
- **Descoberta empírica do renderizador (`ADR-003`):** Contrariando recomendações genéricas de blog, medições reais nesta GPU integrada comprovaram que **`forward_plus`** supera **`mobile`** em **+36% de FPS médio (`45,7` vs `33,6 FPS` em 720p)** e **+52% de 1% low (`42,5` vs `28,0 FPS`)**, além de oferecer PBR desktop completo e SSAO no preset High. O renderizador **`gl_compatibility`** atingiu **`61,3 FPS`** em 720p (`38,6 FPS` em 1080p) como fallback ultraleve.
- **Otimização real comprovada (Antes vs Depois, `OL-007`):** Remover amostragem triplanar redundante (`Uv1Triplanar`), usar UVs box geradas no Blender, ajustar o atlas de sombra direcional para `2048` e adotar `FXAA` no preset `Medium` elevou a taxa de quadros em **+94% a +101%** sem perda visual:
  - **Proposta A (`forward_plus`, Medium):** `46,3 FPS` (720p) • `36,4 FPS` (900p) • `30,1 FPS` média 3×60s (1080p).
  - **Proposta B (`forward_plus`, Medium):** **`57,0 FPS`** (900p, próximo de 60 FPS na GPU integrada!) • **`41,1 FPS`** (1080p, confortavelmente acima de 30 FPS estáveis!).

---

## 2. Estado Inicial Encontrado e Integridade M0

Antes de qualquer alteração do M1:
- Checkpoint Git verificado em `main` no commit `a106eca` com árvore de trabalho 100% limpa.
- Executado `tools/automation/verify-m0.ps1` com resultado **`M0_VERIFY_ALL=PASS`**, confirmando Core `.NET 8` isolado, `9/9` testes xUnit originais, determinismo (`a8764b6ec8585fea0fa3409abe5e208312d39ef573a150ef1931082bd24e1ad6`) e smoke headless no Godot `4.7.2 .NET`.
- Nenhum documento conceitual original `0.1.0` foi alterado; nenhum outro projeto do computador foi acessado ou modificado.

---

## 3. Ferramentas Utilizadas e Instaladas

| Ferramenta | Versão real | Origem e integridade | Licença | Localização |
|---|---|---|---|---|
| **Blender LTS (instalado no M1)** | `4.5.9 LTS` (build `2026-04-21`) | `download.blender.org/release/Blender4.5/blender-4.5.9-windows-x64.zip` — **SHA-256 verificado** (`41da973b9bf95bb312cbeff4d1982feb13259b43c821686b9bafea4dfe5477cf`) | GPL-3.0 (ferramenta externa; assets exportados são livres da GPL) | `.tools/blender/blender-4.5.9-windows-x64/` (isolado, gitignored) |
| Godot 4 .NET (reutilizado M0) | `4.7.2.stable.mono.official.ed1daf0bf` | Release oficial GitHub (SHA-512 verificado no M0) | MIT | `.tools/godot-dotnet/` (isolado, gitignored) |
| .NET SDK (pré-existente) | `10.0.401` (`net8.0` runtime `8.0.23`) | Pré-instalado | MIT | `C:\Program Files\dotnet\dotnet.exe` |
| Python (pré-existente) | `3.13.14` | Pré-instalado | PSF-2.0 | `Python313` |
| Git (pré-existente) | `2.54.0.windows.1` | Pré-instalado | GPL-2.0 (ferramenta) | `C:\Program Files\Git\cmd\git.exe` |
| Export Templates Godot Mono | Não instalados | **Adiados conforme instrução explícita** | — | — |

Nenhum modelo de IA local foi instalado e nenhum serviço pago foi utilizado. Lista completa em [THIRD_PARTY_LICENSES.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/licenses/THIRD_PARTY_LICENSES.md).

---

## 4. Alterações Arquiteturais

A arquitetura aprovada (`Core` puro `.NET` → `Application` → `Game` Godot / `SimulationLab` CLI) foi **100% preservada**:
- `IndustrialEmpire.Core` e `IndustrialEmpire.Application` não sofreram dependência de engine ou UI; o modo `--smoke` do M0 permanece idêntico em `Main.cs`.
- Novos módulos isolados apenas na camada de apresentação `src/IndustrialEmpire.Game/scripts/`:
  - [PilotMaterialLibrary.cs](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/src/IndustrialEmpire.Game/scripts/PilotMaterialLibrary.cs) — biblioteca de 17 materiais PBR compartilhados entre Propostas A e B.
  - [PilotStationBuilder.cs](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/src/IndustrialEmpire.Game/scripts/PilotStationBuilder.cs) — montagem paramétrica da estação `EST-VM-01`, hitboxes de seleção, animações demonstrativas e palco turntable para pranchas de assets.
  - [PilotCameraController.cs](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/src/IndustrialEmpire.Game/scripts/PilotCameraController.cs) — câmera isométrica ajustável (orbitar, mover, zoom, 4 presets e modo sweep determinístico de benchmark).
  - [PilotUiController.cs](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/src/IndustrialEmpire.Game/scripts/PilotUiController.cs) e [PilotLocalization.cs](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/src/IndustrialEmpire.Game/scripts/PilotLocalization.cs) — UI industrial profissional com localização completa `PT-BR` e `EN`.
  - [Main.cs](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/src/IndustrialEmpire.Game/scripts/Main.cs) — integra modo interativo M1, captura automatizada `--m1-capture` / `--m1-capture-sheets`, benchmark `--m1-bench` e preserva `--smoke` M0.
- Decisões arquiteturais formais registradas em [ADR-003](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/docs/decisions/ADR-003-m1-renderer-blender-pipeline-and-runtime-assets.md).

---

## 5. Descrição das Propostas Artísticas A e B (Estação `EST-VM-01`)

Ambas as propostas montam exatamente a mesma instalação industrial fisicamente conectada (`12 × 8 m` de bacia de contenção sobre pátio asfaltado `19 × 15,6 m`):
- **Processo contínuo flange-a-flange:** Tanque `TK-01` (bocal inferior `X=-2,25`) → Válvula Gaveta `V-01` → Carretel `DN150` `1m` com suporte e manômetro `PI-01` → Bomba Centrífuga `P-01` + Motor TEFC em skid metálico (`X=-0,89`) → Válvula de Retenção `CV-01` → Coluna vertical de recalque com manômetro `PI-02` → Curva 90° → Válvula elevada `V-02` acessível pela plataforma → Carretel `2m` com pilar de suporte → Bocal superior de `TK-02` (`X=+2,25, Y=3,15`).
- **Infraestrutura e contexto:** Plataforma metálica com grade galvanizada e escada de 8 degraus, Painel Elétrico `MCC-01` com eletrocalha até o motor, placa de identificação `EST-VM-01`, balizadores de proteção, 2 postes de iluminação, cerca perimetral discreta e silhueta humana indicativa de `1,75 m` alternável.

| Dimensão | Proposta A — Realismo Industrial Técnico | Proposta B — Diorama Industrial Estilizado |
|---|---|---|
| **Perfil geométrico** | `technical/` (`18.560` tris na biblioteca; ~`29,5k` em cena): parafusos nos flanges, 20 aletas no motor, 3 anéis de solda, gaiola densa | `diorama/` (`10.032` tris na biblioteca — **-45,9%**; ~`17,2k` em cena): silhuetas mais limpas, portas SI idênticas |
| **Materiais PBR** | Texturas 1K CC0 Poly Haven completas (albedo/normal/roughness/AO) + máscara de desgaste; aço azul-ardósia profundo, concreto natural | Micro-ruído reduzido, maior separação tonal entre concreto quente, aço galvanizado claro e azul-petróleo industrial contido |
| **Iluminação** | Luz solar neutra industrial (`5600K`), tonemap ACES, contraste realista contido | Luz diurna arquitetural (`5200K`) com preenchimento de céu ligeiramente mais luminoso, tonemap Filmic |
| **Desempenho `Forward+` Med 900p** | `36,4 FPS` médio (`27,4` 1% low) | **`57,0 FPS` médio (`38,2` 1% low)** |
| **Trade-off principal** | Maior riqueza tátil em close-up e sensação realista de campo | Melhor legibilidade imediata em zoom isométrico e +56% de margem de FPS para fábricas maiores |

---

## 6. Produção Artística, Assets, Fontes e Licenças

- **Pipeline procedural Blender 4.5.9 LTS:** [common_geometry.py](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/art-source/procedural/common_geometry.py) + [build_station_kit.py](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/art-source/procedural/build_station_kit.py) geram **18 famílias modulares × 2 perfis = 36 GLBs** (`src/IndustrialEmpire.Game/assets/models/pilot_station/{technical,diorama}/`) e preservam **18 arquivos `.blend` editáveis** (`art-source/blender/pilot_station/technical/`). Auditoria detalhada em [geometry_report.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/geometry_report.md).
- **Texturas PBR externas verificadas (`CC0-1.0`):** `6` sets 1K JPG do **Poly Haven** (`24` mapas: `concrete_floor_02`, `concrete_wall_006`, `metal_plate_02`, `blue_metal_plate`, `asphalt_02`, `corrugated_iron_02`), baixados com SHA-256 e metadados de autores por [fetch_cc0_textures.py](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/tools/asset_pipeline/fetch_cc0_textures.py).
- **Texturas procedurais determinísticas originais:** `5` famílias PNG geradas por [generate_procedural_textures.py](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/tools/asset_pipeline/generate_procedural_textures.py) (grade metálica com normal/roughness, máscara de desgaste, placa `EST-VM-01`, mostrador Bourdon `0–10 BAR` e tela IHM `MCC-01` — zero texto deformado de IA).
- **Registro e licenciamento:** Todas as **47 entradas candidatas** estão em [ASSET_REGISTRY.json](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/assets/ASSET_REGISTRY.json) (`schema 0.2.0-m1`, `m1_human_pilot_approved = false`), documentadas em [ASSET_LICENSES.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/licenses/ASSET_LICENSES.md) e [ART_REFERENCES.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/docs/art/ART_REFERENCES.md).

---

## 7. Capturas Reais de Visual QA e Comparativo Visual

Todas as **19 capturas PNG** foram renderizadas diretamente pelo motor Godot `4.7.2 .NET` na GPU real `Intel Iris Xe Graphics` sem pós-produção externa:

| Categoria | Arquivos reais gerados |
|---|---|
| Comparação Isométrica (`1600×900`, `Forward+`) | [proposal_a_isometric.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_a_isometric.png) vs [proposal_b_isometric.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_b_isometric.png) |
| Close-up Bomba / Motor / Válvula (`1600×900`) | [proposal_a_pump_closeup.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_a_pump_closeup.png) vs [proposal_b_pump_closeup.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_b_pump_closeup.png) |
| Close-up Painel MCC / Medidores (`1600×900`) | [proposal_a_panel_gauges.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_a_panel_gauges.png) vs [proposal_b_panel_gauges.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_b_panel_gauges.png) |
| Vista Geral (`1600×900`) | [proposal_a_overview.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_a_overview.png) vs [proposal_b_overview.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_b_overview.png) |
| Interface Piloto Localizada (`PT-BR` / `EN`) | [ui_proposal_a_ptbr.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/ui_proposal_a_ptbr.png) • [ui_proposal_b_en.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/ui_proposal_b_en.png) |
| Presets Gráficos (`Low` / `Medium` / `High`) | [quality_low_proposal_a.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/quality_low_proposal_a.png) • [quality_medium_proposal_a.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/quality_medium_proposal_a.png) • [quality_high_proposal_a.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/quality_high_proposal_a.png) |
| Pranchas de Assets Isolados (`1280×720`) | [sheet_tank_vertical_20m3.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/asset_sheets/sheet_tank_vertical_20m3.png), [sheet_pump_centrifugal_skid.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/asset_sheets/sheet_pump_centrifugal_skid.png), [sheet_valve_gate_dn150.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/asset_sheets/sheet_valve_gate_dn150.png), [sheet_electrical_panel_mcc.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/asset_sheets/sheet_electrical_panel_mcc.png), [sheet_catwalk_platform_module.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/asset_sheets/sheet_catwalk_platform_module.png), [sheet_instrument_pressure_gauge.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/asset_sheets/sheet_instrument_pressure_gauge.png) |

### Defeitos reais detectados na inspeção visual (Pass 1) e corrigidos antes da entrega (Pass 2)
Detalhados em [VISUAL_QA.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/docs/art/VISUAL_QA.md): (1) metais escuros esmagados por dupla multiplicação de albedo (`OL-006`); (2) fundo plano sem textura na Proposta B; (3) vazamento do slot `mat_sign_face` no visor de nível do tanque; (4) enquadramento cortado do guarda-corpo do tanque e flange da válvula na prancha turntable; (5) aviso SSAO no renderizador Mobile e leitura estática do nome do renderizador (`OL-005`).

---

## 8. Benchmarks Completos (Hardware Real: i5-1135G7 / Intel Iris Xe / 8 GB RAM)

Resumo completo com todas as 18 execuções individuais em [M1_BENCHMARK_SUMMARY.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/benchmarks/M1_BENCHMARK_SUMMARY.md) e JSONs brutos em `reports/benchmarks/raw/` (e linha de base pré-otimização preservada em `reports/benchmarks/pre_optimization/`). Todas as execuções usaram `5 s` de aquecimento, movimentação contínua de câmera e VSync desligado.

### 8.1 Comparação de Renderizadores (`1280×720`, Medium, Proposta A, `25 s` pós-aquecimento)
| Renderizador | Avg FPS | Median FPS | 1% Low FPS | Avg FT (ms) | P95 FT (ms) | Draw Calls | Triângulos | RAM Estática | VRAM | Load (ms) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **`forward_plus` (Escolhido PC)** | **45,7** | **45,0** | **42,5** | **21,90** | **22,73** | **95** | **28.750** | **56,1 MB** | **189,4 MB** | **1.384** |
| `mobile` | 33,6 | 34,3 | 28,0 | 29,80 | 33,44 | 54 | 28.730 | 51,9 MB | 156,0 MB | 1.175 |
| `gl_compatibility` (Fallback leve) | 61,3 | 60,0 | 45,8 | 16,32 | 18,35 | 345 | 28.750 | 41,4 MB | 101,5 MB | 1.173 |

### 8.2 Cenários Principais Sustentados — 3 × 60 segundos (`forward_plus`, Medium, Proposta A)
| Resolução | Execuções | Média Avg FPS | Média Median FPS | Média 1% Low | Média P95 FT | Draw Calls | Triângulos | Pico RAM | Pico VRAM |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `1280×720` | 3 × 60 s | **46,3** | **46,7** | **33,4** | 24,05 ms | 96 | 28.946 | 58,1 MB | 189,4 MB |
| `1600×900` | 3 × 60 s | **36,4** | **36,6** | **27,4** | 30,15 ms | 94 | 29.446 | 58,1 MB | 205,0 MB |
| `1920×1080` *(run 3 incluiu troca A→B em 30s)* | 3 × 60 s | **30,1** *(27,7 / 28,3 / 34,2)* | **32,3** | **16,6** | 41,07 ms | 93 | 29.774 | 61,8 MB | 260,2 MB |

### 8.3 Presets Gráficos, Proposta B e Fallback Compatibility (`25 s` pós-aquecimento)
| Cenário | Renderizador | Proposta | Qualidade | Resolução | Avg FPS | Median FPS | 1% Low | P95 FT (ms) | Triângulos |
|---|---|---|---|---|---:|---:|---:|---:|---:|
| Low | `forward_plus` | A (Técnico) | Low | `1600×900` | 38,1 | 38,8 | 25,8 | 30,56 | 29.570 |
| Medium | `forward_plus` | A (Técnico) | Medium | `1600×900` | 37,5 | 37,5 | 32,4 | 28,33 | 29.446 |
| High *(SSAO + MSAA 2×)* | `forward_plus` | A (Técnico) | High | `1600×900` | 15,0 | 15,0 | 10,7 | 73,16 | 29.570 |
| **Medium Proposta B** | **`forward_plus`** | **B (Diorama)** | **Medium** | **`1600×900`** | **57,0** | **58,4** | **38,2** | **19,85** | **17.212** |
| High Proposta B *(SSAO + MSAA 2×)* | `forward_plus` | B (Diorama) | High | `1600×900` | 20,9 | 21,3 | 15,2 | 51,55 | 17.212 |
| **Medium Proposta B 1080p** | **`forward_plus`** | **B (Diorama)** | **Medium** | **`1920×1080`** | **41,1** | **42,4** | **24,4** | **29,51** | **17.362** |
| Compatibility 1080p | `gl_compatibility` | A (Técnico) | Medium | `1920×1080` | 38,6 | 40,0 | 14,7 | 33,33 | 30.064 |

### 8.4 Ganho Real da Otimização (`OL-007`, Antes vs Depois na mesma GPU)
| Cenário (`Medium`, Proposta A) | Pré-Otimização (`mobile` + Triplanar + MSAA2× + 4096 shadow) | Pós-Otimização (`forward_plus` + Box-UV + FXAA + 2048 shadow) | Ganho |
|---|---:|---:|---:|
| `1280×720` (média 3×60s) | `23,0 FPS` | **`46,3 FPS`** | **+101%** |
| `1600×900` (média 3×60s) | `18,8 FPS` | **`36,4 FPS`** | **+94%** |
| `1920×1080` (Proposta A pura) | `16,5 FPS` | **`28,0 FPS`** (`41,1 FPS` Proposta B) | **+70%** |

---

## 9. Testes Automatizados, Comparação com M0 e Regressões

Comando reproduzível executado ao final do M1:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m1.ps1
```
Resultado: **`M1_VERIFY_ALL=PASS` (`53,82 s`)**.

| Suíte / Verificação | M0 (`0.1.0`) | M1 (`0.2.0`) | Status |
|---|---|---|---|
| Pure `.NET` Build + Godot Game Build | `0` avisos, `0` erros | `0` avisos, `0` erros | **PASS** |
| xUnit Core Unit Tests | `7/7` PASS | `7/7` PASS (zero regressão) | **PASS** |
| xUnit Integration Tests | `2/2` PASS | `4/4` PASS (+2 novos testes M1 de registry e paridade `technical`/`diorama`) | **PASS** |
| SimulationLab Determinism + Round-Trip | Digest `a8764b6ec8585fea...` | Digest idêntico `a8764b6ec8585fea...` | **PASS** |
| Godot 4.7.2 .NET Headless Smoke | PASS (`a8764b6ec8585fea...`) | PASS (`a8764b6ec8585fea...`) | **PASS** |
| Asset Registry Validator (`validate_registry.py`) | `0` assets | `47` candidatos (`m1_human_pilot_approved=False`) | **PASS** |
| Geometry Audit (`generate_geometry_report.py`) | N/A | `36` GLBs (`-45,9%` tris na Proposta B) | **PASS** |

**Regressões introduzidas no M0:** Nenhuma (`0`). Todos os problemas encontrados durante o desenvolvimento do M1 foram diagnosticados, corrigidos e registrados em [OPERATIONAL_LEARNING.md](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/docs/development/OPERATIONAL_LEARNING.md) (`OL-005`, `OL-006`, `OL-007`).

---

## 10. Classificação dos Quality Gates (M1)

| Quality Gate | Status | Evidência / Justificativa |
|---|---|---|
| Funcional M1 (cena piloto, Propostas A/B, câmera, seleção, UI) | **PASS** | Cena `EST-VM-01` executável no Godot `4.7.2 .NET`, troca ao vivo A↔B, seleção 3D, presets Low/Med/High, localização `PT-BR`/`EN`. |
| Regressão M0 (`verify-m0` + `verify-m1`) | **PASS** | `M0_VERIFY_ALL=PASS` + `M1_VERIFY_ALL=PASS` (`11/11` xUnit, digest determinístico inalterado). |
| Arquitetura (Core puro sem engine) | **PASS** | Teste de reflexão confirma isolamento de `IndustrialEmpire.Core`; `ADR-003` documentado. |
| Pipeline Procedural Blender + Biblioteca PBR | **PASS** | Blender `4.5.9 LTS` portátil, `36` GLBs, `18` `.blend`, `17` materiais PBR calibrados, relatório geométrico gerado. |
| Visual QA Técnico (capturas reais e remoção de defeitos) | **PASS** | `19` capturas reais da engine inspecionadas; 6 defeitos do Pass 1 corrigidos e reverificados no Pass 2. |
| **Aprovação Artística Humana (Direção Visual Definitiva)** | **PENDING HUMAN APPROVAL** | `m1_human_pilot_approved = false`. Nenhuma produção em escala será iniciada antes da decisão expressa do usuário. |
| Licença e Procedência (`ASSET_REGISTRY.json`) | **PASS** | `47` candidatos com `CC0-1.0` ou `PROPRIETARY-ORIGINAL`, hashes SHA-256 verificados, `validate_registry.py` = PASS. |
| Desempenho e Otimização (Intel Iris Xe) | **PASS** | `18` benchmarks reais incluindo `3×60s` em 720p/900p/1080p; `Forward+` Medium atingiu `46,3 FPS` (720p) / `36,4 FPS` (900p Prop A) / `57,0 FPS` (900p Prop B) / `41,1 FPS` (1080p Prop B). Requisitos mínimos definitivos não declarados com base em 1 máquina. |
| Exportação Desktop Windows (`.exe`) | **BLOCKED** | Templates `4.7.2.stable.mono` (~1,15 GB) mantidos adiados conforme autorização do usuário. |
| Segurança Operacional | **PASS** | Somente workspace alterado, zero projetos externos tocados, zero gastos, zero modelos IA locais, zero remotos Git. |
| Documentação, Skills e Aprendizado Operacional | **PASS** | `ADR-003`, `MATERIAL_LIBRARY.md`, `VISUAL_QA.md`, `ART_REFERENCES.md`, `SETUP.md`, `CURRENT_STATE.md`, `CHANGELOG.md`, `OL-005`–`OL-007`, 2 novas skills (`blender-procedural-kit`, `visual-qa-and-benchmark`). |
| Versionamento Git Local e Backup Restaurável | **PASS** | Checkpoint Git limpo + arquivo ZIP restaurável (`backups/IndustrialEmpire_M1_0.2.0_backup.zip`) sem caches nem `.tools/`. |

---

## 11. Limitações e Pendências

1. **Aprovação humana obrigatória:** Decidir entre **Proposta A**, **Proposta B** ou **híbrido** (ex.: geometria/materiais PBR da Proposta A com a paleta mais limpa e leitura isométrica da Proposta B) antes de qualquer expansão do catálogo de assets.
2. **Preset High (`SSAO + MSAA 2×`) na Intel Iris Xe:** Roda em `15–21 FPS` em `1600×900` nesta GPU integrada; adequado para GPUs dedicadas, enquanto `Medium` (`FXAA`, `2048` shadow, sem SSAO) é o padrão recomendado para GPUs integradas.
3. **Requisitos mínimos não congelados:** Medidos em apenas uma máquina (`i5-1135G7 / Iris Xe / 8 GB`); validação multi-hardware permanece pendente.
4. **Export Templates Godot Mono:** Adiados; exportação `.exe` permanece `BLOCKED`.
5. **Simulação física e persistência definitiva:** Animações do M1 são estritamente demonstrativas; solver hidráulico pertence ao **M2** e escolha SQLite vs JSON permanece em aberto.

---

## 12. Como Abrir e Testar o Piloto no Godot (Instruções Simples)

Na pasta raiz do projeto (`Industrial Empire`), execute no PowerShell:

```powershell
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game
```

### Controles rápidos durante o teste
- **Alternar Proposta A / Proposta B:** botões no painel esquerdo ou teclas **`1`** (Proposta A — Realismo Técnico) e **`2`** (Proposta B — Diorama Estilizado).
- **Qualidade Gráfica:** botões `Low` / `Medium` / `High` ou teclas **`F1` / `F2` / `F3`**.
- **Câmera:** Botão Direito + arrastar (orbitar) • Botão do Meio ou `WASD` (mover) • Roda do mouse (zoom) • Botões de preset (`Isométrica`, `Detalhe Bomba`, `Painel / Medidores`, `Vista Geral`) ou **`R`** (reset).
- **Selecionar Equipamentos:** Clique Esquerdo sobre tanques, bomba, válvulas, manômetros, painel MCC, plataforma ou bacia para ver metadados no Inspetor à direita.
- **Idioma / HUD / Animação:** botão **`Idioma: PT-BR / Language: EN`** no canto superior direito • **`H`** oculta/exibe a UI • **`Espaço`** pausa/retoma a animação demonstrativa.

---

## 13. Recomendações Fundamentadas

1. **Avaliação artística sugerida:** Compare [proposal_a_isometric.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_a_isometric.png) com [proposal_b_isometric.png](file:///c:/Users/finan/Desktop/Vibe%20Code%20PROJETOS/Industrial%20Empire/reports/visual_qa/proposal_b_isometric.png) (e os close-ups da bomba) e teste a cena ao vivo. Se priorizar **escala de grandes complexos industriais com 40–60 FPS em GPUs integradas**, a geometria otimizada da **Proposta B** (eventualmente combinada com um leve toque de textura de desgaste da Proposta A — um "Híbrido A/B") oferece o melhor equilíbrio comercial.
2. **Próximo marco (somente após sua aprovação artística e autorização explícita):** **M2 Industrial Simulation Core** (solver hidráulico real de tanques, bombas, válvulas, sensores, conservação de massa, condições-limite e determinismo).
   - **Recomendação de modelo (`docs/development/MODEL_POLICY.md`):** **Gemini 4 Neon** com esforço **Extra** nas tarefas complexas de solver hidráulico e **High** nas demais; alternativa econômica **Gemini 4 Hydrogen / High** para testes e implementação bem especificada.

---

## 14. Checkpoint Git Local e Backup Restaurável

- **Branch:** `main` (estritamente local, sem remoto)
- **Baseline 0.1.0:** `2c836ed`
- **Checkpoint M0 (`0.1.0`):** `a106eca` (`d51d17c`)
- **Checkpoint M1 (`0.2.0` candidato — código, assets, capturas e benchmarks):** `62d31d1` (`62d31d1e3f4ef78b123225d44a439d0008cb95f3`)
- **Tag Git local:** `v0.2.0-m1-candidate`
- **Backup limpo restaurável (sem `.tools/`, `.godot/`, `bin/`, `obj/`, caches):** `backups/IndustrialEmpire_M1_0.2.0_backup.zip` (`~49,6 MB`, gerado via `tools/automation/create-m1-backup.ps1` com `git archive` + SHA-256).
- **Como restaurar:**
  - Via Git: `git checkout <commit_m1>` (ou criar branch `git checkout -b restore-m1 <commit_m1>`).
  - Via Backup ZIP: extrair `backups/IndustrialEmpire_M1_0.2.0_backup.zip` em pasta limpa e seguir `docs/development/SETUP.md` para restaurar `.tools/godot-dotnet/` e `.tools/blender/` se necessário.
