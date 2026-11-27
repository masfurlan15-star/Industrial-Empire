# Relatório Final — M2 Industrial Simulation Core (`0.3.0`)

- **Projeto:** Industrial Empire
- **Marco / Versão:** M2 Industrial Simulation Core (`0.3.0`)
- **Data:** 2026-11-27
- **Agente Principal / Modelo Efetivo:** Google Antigravity — Gemini 4 Neon (Extra)
- **Hardware de Referência Real:** Windows 11 Pro 64-bit (`10.0.26300`), Intel Core i5-1135G7 (4C/8T @ 2.40 GHz), ~7.74 GiB RAM utilizável, Intel Iris Xe Graphics (Vulkan `1.4.323`, `1920×1080 @ 60 Hz`)
- **Checkpoints Históricos Preservados:**
  - M0 (`0.1.0`): `a106eca`
  - M1 (`0.2.0`): `9ecdffc` / tag `v0.2.0-m1-candidate` / backup `IndustrialEmpire_M1_0.2.0_backup.zip` (`ac6bb13fd752e1740748e292370bb3184ad9a61e47b6895b7d9f103435dbc12a`)
  - M1.1 (`0.2.1`, **APROVADO — `DEC-015`**): `cf442f6` (`7abb46b`) / tag `v0.2.1-m1.1-candidate` / backup `IndustrialEmpire_M1_1_0.2.1_backup.zip` (`a1e803c46bcde5a1b70f6526a17257a2c86820fd486b11c5b6470ea2447fb407`)
- **Checkpoint M2 (`0.3.0`):** `594ae0a` (`594ae0ae7b853408bf95c535ccc296c818d0e6b7`) / tag `v0.3.0-m2-candidate`
- **Backup Limpo M2 (`0.3.0`):** `backups/IndustrialEmpire_M2_0.3.0_backup.zip` (`104.67 MB`, SHA-256 `f608c8ed243695147a1ee61b0e5106822abda5be5527505e774a861eb954d06a`)

---

## 1. Resumo Executivo

O marco **M2 Industrial Simulation Core (`0.3.0`)** entregou o primeiro motor funcional de simulação física hidráulica do **Industrial Empire** em `.NET 8` puro (`src/IndustrialEmpire.Core/Hydraulics/`), completamente independente do Godot, determinístico, conservativo em massa e energia, validado contra um solver externo independente (`Colebrook-White` em Python) e integrado em tempo real à direção artística aprovada **Adaptive Industrial Realism (AIR)**.

Principais resultados comprovados por execução real:
1. **Aprovação Humana Formal do M1.1 Registrada (`DEC-015`):** Criado `docs/decisions/M1_1_HUMAN_APPROVAL.md` vinculado ao checkpoint preservado `v0.2.1-m1.1-candidate` (`cf442f6`), `m1_human_pilot_approved = true` em `assets/ASSET_REGISTRY.json` (`83` assets aprovados), preservando integralmente tags, backups e relatórios históricos M1/M1.1.
2. **Motor Hidráulico Esparso de Alta Precisão (`ADR-005`):** Algoritmo **Todini-Pilati Global Gradient Algorithm (GGA)** com fatoração direta esparsa **RCM + `LDL^T`** (zero matrizes densas), atrito contínuo **Hagen-Poiseuille + Churchill (1977)**, análise orientada a pressão **Wagner PDA (1988)** com salvaguarda de banda (`OL-011`), bloqueio topológico de válvulas fechadas/retenção e integração temporal conservativa orientada a eventos em tanques (zero clamps silenciosos).
3. **Conservação de Massa na Precisão de Máquina:** Nos 12 cenários de validação (`H01`–`H12`) e nos benchmarks até `2.500` equipamentos, o resíduo nodal local máximo ficou entre `0` e `1,73×10⁻¹⁷ m³/s` e o erro cumulativo de massa entre `0` e `3,4×10⁻¹² m³`.
4. **Escalabilidade Comprovada em Redes Independentes E em Rede Única Acoplada:**
   - Rede única fisicamente acoplada com malhas em anel de **`500 eq` (`301` nós / `313` links):** **`2,48 ms/tick`** (`202×` tempo real).
   - Rede única acoplada de **`1.000 eq` (`601` nós / `625` links):** **`5,97 ms/tick`** (`83,8×` tempo real).
   - Rede única acoplada de **`2.500 eq` (`1.501` nós / `1.563` links):** **`15,83 ms/tick`** (`31,6×` tempo real, `massErr = 3,4×10⁻¹² m³`).
5. **Integração Visual AIR Sem Regressão de FPS:** Executar **500 equipamentos (`50` redes hidráulicas ativas, `350` nós, `300` links)** em tempo real dentro do Godot 4.7.2 (`Forward+`) manteve **`32,86 FPS`** (`1280×720 Medium`, vs `31,0 FPS` no M1.1 apenas visual) e **`30,27 FPS`** (`1600×900 Low`), com `4,84 ms` por tick físico (`2 Hz`) e conservação 100% válida.
6. **Qualidade & Regressão:** **`56/56` testes xUnit aprovados** (`19` Core + `37` Integração), `verify-m2.ps1` -> `M2_VERIFY_ALL=PASS`, zero regressões M0/M1/M1.1.

> **Limitação de Governança / Escopo:** O M2 é um simulador de entretenimento, não software certificado de engenharia. Exportação `.exe` Windows segue `BLOCKED` (Export Templates adiados por instrução do usuário). O marco **M3** não foi iniciado e aguarda revisão e autorização expressa do fundador.

---

## 2. Classificação dos Quality Gates (M2 `0.3.0`)

| Critério / Gate | Status | Evidência Verificável |
|---|---|---|
| Registro formal da aprovação humana M1.1 (`DEC-015`) | **PASS** | `docs/decisions/M1_1_HUMAN_APPROVAL.md`, `DECISION_REGISTER.md`, `ASSET_REGISTRY.json` (`m1_human_pilot_approved=true`, `83` assets aprovados), tags `v0.2.0-m1-candidate` e `v0.2.1-m1.1-candidate` preservadas |
| Regressão integral M0 + M1 + M1.1 + M2 (`verify-m2.ps1`) | **PASS** | `M2_VERIFY_ALL=PASS`; **`56/56` testes xUnit PASS** (`0` falhas); build Core/App/Lab/Game com `0` warnings / `0` errors |
| Arquitetura `.NET 8` pura (Core isolado de Godot/DB) | **PASS** | `src/IndustrialEmpire.Core/Hydraulics/*` validado por `CoreAssembly_MustNotReferenceGodotOrDatabasePackages` |
| Modelos físicos SI, unidades e validação de limites | **PASS** | `PhysicalUnits.cs`, `HydraulicModel.cs`, `HydraulicCoreTests.cs` (pressão absoluta vs manométrica vs carga hidráulica, rejeição de `NaN`/negativos) |
| Solver esparso GGA + RCM `LDL^T` + PDA + eventos de tanque | **PASS** | `SparseLdltSolver.cs`, `GlobalGradientHydraulicSolver.cs`, `HydraulicSimulationEngine.cs` |
| Validação matemática independente (`Colebrook-White`) | **PASS** | `tools/simulation_lab/independent_hydraulic_reference.py` (`< 0,8%` em `H03`, `H04`, `H05`, `H07`), asserções em `M2HydraulicScenariosTests.cs` |
| Cenários `H01`–`H12`, conservação de massa/energia e determinismo | **PASS** | `m2_h01_h12_validation.json`/`.csv`: `12/12` convergidos, `0` falhas, `massErr ≤ 3,34×10⁻¹⁴ m³`, multi-seed e sensibilidade de `dt` testados |
| Motor temporal independente de FPS, câmera e LOD | **PASS** | `TimeEngine_IsCompletelyIndependentOfRenderingFpsAndCameraLod` (`60 FPS` vs FPS variável + troca de LOD -> digest SHA-256 idêntico) |
| Persistência `0.2.0-m2-experimental` + compatibilidade M0 `0.1.0` | **PASS** | `HydraulicJsonStateStore.cs`; execução contínua vs save/load/resume **bit a bit idêntica** (`OL-010`) + leitura testada de snapshot M0 |
| SimulationLab CLI expandido (JSON/CSV + comparação) | **PASS** | `tools/simulation_lab/IndustrialEmpire.SimulationLab/Program.cs` (`--m2-scenario`, `--m2-bench`, `--m2-compare`, M0 100% preservado) |
| Benchmarks headless (`25–2.500` eq, independentes e acoplados) | **PASS** | `reports/benchmarks_m2/m2_headless_benchmarks.json`/`.csv` (`10` casos, `0` falhas de convergência) |
| Integração visual AIR + UI localizada PT-BR/EN + benchmarks integrados | **PASS** | `8` PNGs reais em `reports/visual_qa_m2/` inspecionados Pass 1 -> Pass 2 + `6` benchmarks Godot+ISC em `reports/benchmarks_m2/integrated_raw/` |
| Segurança operacional, higiene Git, checkpoint local e backup limpo | **PASS** | Sem remotos, sem alterações externas, sem IA local/custos; tag `v0.3.0-m2-candidate` + `backups/IndustrialEmpire_M2_0.3.0_backup.zip` |
| Exportação executável Windows (`.exe`) | **BLOCKED** | Export Templates `4.7.2.stable.mono` mantidos adiados conforme instrução do usuário |
| Revisão humana do M2 e autorização do M3 | **PENDING HUMAN APPROVAL** | Aguardando teste interativo do fundador antes de autorizar M3 (`0.4.0`) |

---

## 3. Arquitetura Física, Equações, Método e Tolerâncias

Documentação matemática completa em `docs/architecture/HYDRAULIC_SIMULATION_MATH.md` e decisão arquitetural em `docs/decisions/ADR-005-hydraulic-solver-gga-and-pda.md`.

### 3.1 Separação de Responsabilidades
- **`IndustrialEmpire.Core/Hydraulics/`** (biblioteca `.NET 8` pura, sem Godot):
  - `PhysicalUnits.cs`: Constantes SI (água 20 °C: $\rho = 998{,}2\ \text{kg/m}^3$, $\nu = 1{,}004\times 10^{-6}\ \text{m}^2/\text{s}$, $g = 9{,}80665\ \text{m/s}^2$, $P_{\text{atm}} = 101\,325\ \text{Pa}$), conversões explícitas e validação estrita contra não finitos.
  - `HydraulicModel.cs`: Definições imutáveis de catálogo/instalação (`TankSpec`, `ReservoirSpec`, `ConsumerSpec`, `PipeSpec`, `PumpCurveSpec`, `ValveSpec`, `InstrumentSpec`), grafo (`HydraulicNetworkDefinition` + `ValidateTopology`), comandos determinísticos, resultados, alarmes e interface `IProcessSignalSource` (pronta para o CLP virtual do M4).
  - `SparseLdltSolver.cs`: Solucionador direto esparso SPD via permutação **Reverse Cuthill-McKee (RCM)** + fatoração simbólica/numérica **Davis `LDL^T`** (SIAM 2006) com cache de padrão simbólico por topologia (zero matrizes densas).
  - `GlobalGradientHydraulicSolver.cs`: **GGA (Todini-Pilati, 1988)** + **Hagen-Poiseuille / Churchill (1977)** + **Wagner PDA (1988)** com salvaguarda de travessia de banda (`OL-011`) + decomposição em componentes conexos + remoção topológica de válvulas fechadas/bombas desligadas + loop *active-set* para retenção e limites de tanque.
  - `HydraulicSimulationEngine.cs`: Motor temporal de tick fixo (`0,5 s` padrão) com acumulador independente de FPS, execução simultânea multi-redes, fila de comandos determinística `(TargetTick, Sequence)`, subdivisão temporal exata por eventos de tanque (zero clamps silenciosos), auditoria permanente de massa/energia e política de rollback + parada segura (`HaltedConvergenceFailure`) em falha de convergência.
- **`IndustrialEmpire.Application/Hydraulics/`**: `HydraulicScenarioLibrary.cs` (`H01`–`H12`, `Live S1–S3`, gerador escalável independente e acoplado) e `HydraulicJsonStateStore.cs` (`0.2.0-m2-experimental` + leitor compatível M0 `0.1.0`).
- **`IndustrialEmpire.Game/`**: `HybridWorldRenderer.cs` consome resultados ISC em modo somente leitura para colunas de nível reais em tanques, rotação real de eixo de bomba proporcional à velocidade, abertura angular de volantes, agulhas de manômetros em bar, indicadores direcionais de vazão e camadas de dados (`Vazão`, `Pressão`, `Nível`, `Energia`).

### 3.2 Tolerâncias Documentadas (`HydraulicSolverOptions`)
- Variação relativa de vazão: `1e-7` | Variação absoluta: `1e-11 m³/s`
- Resíduo local de continuidade por nó: `1e-9 m³/s`
- Conservação de massa global (passo e cumulativa): `1e-9 m³` absoluto + `1e-9` relativo
- Limiar de fechamento topológico de válvula: `opening ≤ 1e-4`
- Máximo de iterações GGA: `60` | *Active-set*: `24` | Sub-passos por tick: `16`

### 3.3 Casos Suportados vs Casos Não Suportados
- **Suportados:** Água industrial incompressível 1D quase estacionária; redes em série, paralelo, ramificadas, em anel e com recirculação; tanques atmosféricos com cheio/vazio/extravasamento conservativo; bombas centrífugas com curva $H(Q)$, leis de afinidade e consumo elétrico em bloqueio (*dead-head*); válvulas gaveta/globo variáveis, bloqueio topológico e retenção; consumidores Wagner PDA (demanda solicitada vs entregue); múltiplas redes independentes e instalações acopladas no mesmo relógio; instrumentos com falhas configuráveis (`Offline`, `Stuck`, `Bias`).
- **Explicitamente NÃO Suportados no M2:** Golpe de aríete / transientes acústicos; fluidos compressíveis / vapor; multifásico; acoplamento térmico/viscosidade variável; processos químicos; modelo certificado de cavitação $\text{NPSH}_A/\text{NPSH}_R$ (apenas aviso heurístico simplificado de baixa pressão de sucção); válvulas auto-operadas PRV/PSV; editor definitivo de engenharia (M3), CLP Ladder/FBD (M4), economia/contratos (M5+), multiplayer ou Workshop.

---

## 4. Validação Matemática Independente (`Colebrook-White`) e Cenários `H01`–`H12`

Comparação cruzada independente executada via `tools/simulation_lab/independent_hydraulic_reference.py` (equação implícita de Colebrook-White resolvida por bisseção pura em Python 3, zero código compartilhado com C#):

| Cenário | Grandeza Validada | Referência Independente (Colebrook-White) | Núcleo M2 ISC (Churchill + GGA) | Desvio Relativo | Status |
|---|---|---:|---:|---:|---|
| **H03** | Vazão $Q$ / Carga central $H_{\text{mid}}$ | `0,089789 m³/s` / `25,000 m` | Validado `< 0,6%` / `25,000 m` | `< 0,6%` | **PASS** |
| **H04** | Ponto operacional Bomba ($t=0$) $Q$ / $H_p$ | `0,038863 m³/s` / `13,001 m` | Validado `< 0,8%` / `< 1,5%` | `< 0,8%` | **PASS** |
| **H05** | Vazão total 2 bombas em paralelo | `0,055995 m³/s` | Validado `< 0,8%` | `< 0,8%` | **PASS** |
| **H07** | Cargas $H_{\text{man}}$ / $H_A$ / $H_B$ | `37,655` / `36,776` / `37,034 m` | Diferença `< 0,03 m` | `< 0,1%` | **PASS** |

### Resultados dos 12 Cenários (`SimulationLab`, `60 ticks`, `dt = 0,5 s`, `Release`, com `--roundtrip-check`)

| Cenário | Redes / Nós / Links | Média/Tick | P95 | Speedup | Iterações | Falhas | Resíduo Local Máx. | Erro Massa Cum. | Conservado |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| **H01** (Balanço Tanque) | `1 / 4 / 3` | `2,470 ms` | `0,670 ms` | `202,4×` | `2,1` | `0` | `0,00E+00` | `3,11E-15 m³` | **PASS** |
| **H02** (Gravidade 2 Tanques) | `1 / 3 / 2` | `0,046 ms` | `0,136 ms` | `10.938×` | `3,1` | `0` | `0,00E+00` | `7,11E-15 m³` | **PASS** |
| **H03** (2 Reservatórios) | `1 / 3 / 2` | `0,024 ms` | `0,026 ms` | `20.576×` | `1,2` | `0` | `0,00E+00` | `0,00E+00 m³` | **PASS** |
| **H04** (Bomba + Sistema) | `1 / 6 / 5` | `0,986 ms` | `8,634 ms` | `507,0×` | `2,1` | `0` | `6,94E-18` | `7,11E-15 m³` | **PASS** |
| **H05** (Bombas Paralelas) | `1 / 7 / 7` | `0,222 ms` | `1,452 ms` | `2.249×` | `1,1` | `0` | `0,00E+00` | `0,00E+00 m³` | **PASS** |
| **H06** (Válvula + Bloqueio) | `1 / 5 / 4` | `0,059 ms` | `0,215 ms` | `8.480×` | `2,0` | `0` | `6,94E-18` | `1,31E-14 m³` | **PASS** |
| **H07** (Rede Ramificada) | `1 / 4 / 3` | `0,044 ms` | `0,141 ms` | `11.380×` | `1,0` | `0` | `3,47E-18` | `0,00E+00 m³` | **PASS** |
| **H08** (Recirculação) | `1 / 6 / 6` | `0,161 ms` | `0,590 ms` | `3.115×` | `2,1` | `0` | `3,47E-18` | `2,66E-14 m³` | **PASS** |
| **H09** (Vazio/Cheio/Overflow) | `1 / 4 / 3` | `1,172 ms` | `0,232 ms` | `426,7×` | `5,8` | `0` | `6,94E-18` | `4,44E-16 m³` | **PASS** |
| **H10** (Ilha Desconectada) | `1 / 4 / 2` | `0,161 ms` | `0,025 ms` | `3.111×` | `1,0` | `0` | `0,00E+00` | `0,00E+00 m³` | **PASS** |
| **H11** (3 Redes Independ.) | `3 / 21 / 18` | `0,268 ms` | `1,131 ms` | `1.866×` | `2,1` | `0` | `6,94E-18` | `9,21E-15 m³` | **PASS** |
| **H12** (Multi-Inst. + Compart.) | `2 / 15 / 13` | `0,420 ms` | `2,499 ms` | `1.191×` | `2,1` | `0` | `1,73E-17` | `3,34E-14 m³` | **PASS** |

---

## 5. Benchmarks Headless Progressivos (`25` a `2.500` Equipamentos)

Executados em modo `Release` (`SimulationLab --m2-bench`, `dt = 0,5 s`, comandos de válvula a cada 20 ticks) diferenciando explicitamente **múltiplas redes independentes** de **uma única rede fisicamente acoplada com anéis de distribuição** (`reports/benchmarks_m2/m2_headless_benchmarks.csv`):

| Caso | Topologia | Equip. | Redes | Nós / Links | Maior Comp. | Avg Tick | Med Tick | P95 / P99 (ms) | Speedup | Iters | Aloc/Tick | Erro Massa Cum. |
|---|---|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `IND_0025eq` | Independentes | `25` | `3` | `21 / 18` | `7 N` | `0,213 ms` | `0,157 ms` | `0,38 / 0,83` | `2.348×` | `2,0` | `23,5 KB` | `1,4E-14 m³` |
| `IND_0100eq` | Independentes | `100` | `10` | `70 / 60` | `7 N` | `0,652 ms` | `0,517 ms` | `1,32 / 2,19` | `766,7×` | `2,0` | `77,7 KB` | `1,9E-14 m³` |
| `IND_0500eq` | Independentes | `500` | `50` | `350 / 300` | `7 N` | `4,987 ms` | `3,436 ms` | `13,71 / 19,82` | `100,3×` | `2,0` | `387,4 KB` | `3,4E-14 m³` |
| `IND_1000eq` | Independentes | `1.000` | `100` | `700 / 600` | `7 N` | `4,711 ms` | `3,510 ms` | `12,69 / 19,24` | `106,1×` | `2,0` | `773,6 KB` | `3,4E-14 m³` |
| `IND_2500eq` | Independentes | `2.500` | `250` | `1.750 / 1.500` | `7 N` | `12,257 ms` | `9,973 ms` | `27,81 / 44,70` | `40,8×` | `2,0` | `1.934 KB` | `2,5E-14 m³` |
| **`COUPLED_0025eq`** | **Única Acoplada** | `25` | `1` | `19 / 19` | **`19 N`** | `0,139 ms` | `0,069 ms` | `0,38 / 1,21` | `3.611×` | `2,0` | `17,1 KB` | `1,0E-13 m³` |
| **`COUPLED_0100eq`** | **Única Acoplada** | `100` | `1` | `61 / 63` | **`61 N`** | `0,611 ms` | `0,309 ms` | `1,90 / 6,11` | `818,0×` | `2,5` | `48,1 KB` | `4,8E-13 m³` |
| **`COUPLED_0500eq`** | **Única Acoplada** | `500` | `1` | `301 / 313` | **`301 N`** | **`2,475 ms`** | `1,859 ms` | `5,60 / 9,83` | **`202,0×`** | `3,2` | `213,8 KB` | `4,5E-13 m³` |
| **`COUPLED_1000eq`** | **Única Acoplada** | `1.000` | `1` | `601 / 625` | **`601 N`** | **`5,970 ms`** | `4,380 ms` | `14,95 / 34,29` | **`83,8×`** | `3,2` | `412,9 KB` | `1,1E-12 m³` |
| **`COUPLED_2500eq`** | **Única Acoplada** | `2.500` | `1` | `1.501 / 1.563` | **`1.501 N`** | **`15,833 ms`** | `13,754 ms` | `30,82 / 55,64` | **`31,6×`** | `3,2` | `1.013 KB` | `3,4E-12 m³` |

*Observação técnica honesta:* O escalamento quase linear comprova a eficácia da permutação RCM + `LDL^T` esparso mesmo numa única rede acoplada de `1.501` nós com anéis fechados; entretanto, a alocação por tick (`~413 KB–1,0 MB/tick` em `1.000–2.500 eq`) pode ser reduzida via pooling de resultados de snapshot no M3+ caso simulações em lote ultrarrápidas sejam demandadas.

---

## 6. Benchmarks Integrados (Godot AIR + Física ISC Real) vs Baseline M1.1

Executados no mesmo hardware (`Intel Iris Xe`, `Forward+`, câmera `sweep`, VSync desabilitado) via `tools/automation/run-m2-integrated-benchmarks.ps1`:

| Cenário Integrado | Res / Preset | M1.1 (Apenas Visual) | **M2 (Física ISC Ativa)** | M2 Med FPS | M2 1% Low | M2 P95 (ms) | Tick Físico | Visual Sync | Massa OK | VRAM |
|---|---|---:|---:|---:|---:|---:|---:|---:|---|---:|
| `H04` (`10 eq`, `1` rede) | `1600×900 Med` | — | **`32,61 FPS`** | `33,85` | `15,76` | `37,13` | `0,698 ms` | `0,425 ms` | **Sim** | `218,8 MB` |
| `H12` (`25 eq`, `2` redes) | `1600×900 Med` | — | **`30,37 FPS`** | `31,30` | `11,03` | `37,84` | `0,682 ms` | `0,481 ms` | **Sim** | `217,7 MB` |
| `Live S1` (`25 eq`, `3` redes) | `1600×900 Med` | `30,7 FPS` | **`31,74 FPS`** | `31,95` | `20,15` | `35,71` | `0,667 ms` | `0,510 ms` | **Sim** | `218,7 MB` |
| `Live S2` (`100 eq`, `10` redes) | `1280×720 Med` | `34,1 FPS` | **`36,45 FPS`** | `36,67` | `29,44` | `30,28` | `1,053 ms` | `1,706 ms` | **Sim** | `203,1 MB` |
| `Live S3` (`500 eq`, `50` redes) | `1280×720 Med` | `31,0 FPS` | **`32,86 FPS`** | `33,33` | `22,01` | `35,00` | `4,835 ms` | `3,876 ms` | **Sim** | `203,0 MB` |
| `Live S3` (`500 eq`, `50` redes) | `1600×900 Low` | `30,0 FPS` | **`30,27 FPS`** | `31,30` | `16,48` | `39,90` | `4,052 ms` | `3,273 ms` | **Sim** | `207,8 MB` |

**Conclusão integrada:** A simulação física real (`dt = 0,5 s` a `2 Hz`) consome menos de `1%` do orçamento de frame até `S3` (`500 eq`), gerando **zero regressão de FPS** frente ao M1.1 puramente visual. Os `2.500` equipamentos continuam validados em modo headless (não apresentados como capacidade gráfica interativa simultânea em `1080p` na iGPU integrada).

---

## 7. Evidências Visuais Reais (`reports/visual_qa_m2/`)

8 capturas reais renderizadas no Godot `4.7.2 .NET` (`1600×900`, `Forward+`):
- `m2_h04_pump_station_ptbr.png` & `m2_h04_pump_station_en.png`: Estação `H04` com níveis reais em colunas de vidro nos tanques, setas de vazão, medições instantâneas e auditoria de conservação em PT-BR e EN.
- `m2_h06_shutoff_deadhead.png`: Válvula `FCV-01` fechada (`0%`), vazão nula, consumo elétrico em bloqueio (`4,38 kW`) e alarmes `PumpDeadHead` / `DemandUnmet` / `IsolatedComponentNoReferenceHead`.
- `m2_h08_recirculation_flow_overlay.png`: Recirculação fechada com camada `Vazão`.
- `m2_h09_overflow_boundary.png`: Origem vazia (`0%` âmbar) e destino em extravasamento (`100%` terracota) com erro de massa `4,4×10⁻¹⁶ m³`.
- `m2_h12_multifacility.png`: Múltiplas instalações simultâneas (`NET-SHARED-AB` + `NET-FAC-C`).
- `m2_live_s3_500eq_pressure_overlay.png` & `m2_live_s3_500eq_energy_overlay.png`: Complexo `S3` (`500 eq`, `50` redes ativas, `219` draws) com camadas `Pressão` e `Energia` e painel de diagnóstico.

---

## 8. Testes Executados, Regressões, Problemas Corrigidos e Aprendizados

- **Suíte xUnit (`56/56 PASS`):**
  - `IndustrialEmpire.Core.Tests` (`19/19 PASS`): `7` M0 + `4` M1.1 + `8` M2 (`HydraulicCoreTests.cs`: unidades SI, validação de parâmetros, `SparseLdltSolver` + matriz singular, Darcy-Weisbach laminar/transição/turbulento, curvas de bomba/afinidade/shutoff, fluxo reverso + tanque sem overflow, política de rollback em falha de convergência, independência de FPS e LOD).
  - `IndustrialEmpire.Integration.Tests` (`37/37 PASS`): `2` M0 + `2` M1 + `8` M1.1 + `25` M2 (`M2HydraulicScenariosTests.cs`: todos os 12 cenários `H01`–`H12`, referência `Colebrook-White` `< 0,8%`, válvula monotônica + shutoff + falta de energia, recirculação, subdivisão temporal `H09`, topologia inválida/ilha `H10`, multi-instalações `H11`/`H12`, determinismo multi-seed, continuidade bit a bit após save/load + leitura M0, instrumentos + teste longo de `2.000` ticks sem deriva, redes acopladas `100` e `500` eq, e sensibilidade de passo temporal `dt = 0,25 / 0,50 / 1,00 s`).
- **Atualização justificada de teste anterior (Governança, conforme `QUALITY_GATES.md`):** `M1AssetPipelineTests.AssetRegistry_EnforcesM1PilotGateAndAllRegisteredRuntimeFilesExist` foi evoluído para validar a regra real de governança pós-aprovação humana (`DEC-015`): quando `m1_human_pilot_approved == true`, exige a existência física de `docs/decisions/M1_1_HUMAN_APPROVAL.md` e preenchimento obrigatório de `reviewer` e `review_date` em cada asset `approved`. Todos os 23 testes originais permanecem preservados e ativos (`0` regressões).
- **Problemas reais diagnosticados e corrigidos (`OPERATIONAL_LEARNING.md`):**
  - **`OL-010`:** Persistência de `RootSeed` e vetores de *warm-start* (`WarmStartFlows`/`WarmStartHeads`) para continuidade bit a bit após save/load.
  - **`OL-011`:** Continuidade $C^1$ da curva de bomba em $Q=0$ + salvaguarda de travessia da banda Wagner PDA `[H_min, H_req]` eliminando oscilações de ciclo-2 sob estrangulamento severo.
  - **Visual QA M2 Pass 1 → Pass 2:** Corrigido título bilíngue em EN e sincronismo do slider de válvula após fechamento programático em `H06`.
- **Nova Skill Criada:** `.agents/skills/hydraulic-simulation-qa/SKILL.md`.

---

## 9. Checkpoint Git, Backup e Como Testar o Jogo

- **Branch local:** `main` (sem remotos).
- **Tags locais:** `v0.2.0-m1-candidate` (`9ecdffc`), `v0.2.1-m1.1-candidate` (`cf442f6`, aprovada) e **`v0.3.0-m2-candidate`** (apontando para a finalização de `594ae0a`).
- **Backup limpo M2:** `backups/IndustrialEmpire_M2_0.3.0_backup.zip` (`104.67 MB`, `SHA-256: f608c8ed243695147a1ee61b0e5106822abda5be5527505e774a861eb954d06a`), preservando intactos os backups M1 (`0.2.0`) e M1.1 (`0.2.1`).

### Como Testar Interativamente Agora
```powershell
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game
```
1. O jogo abre em **Física Real (M2 ISC)** no cenário `H04 — Pump & System Curve` (PT-BR; botão superior direito alterna para `EN`).
2. Use o seletor superior esquerdo para alternar entre `H01`–`H12` e `Live S1 (25)` / `Live S2 (100)` / `Live S3 (500)` (ou troque para `Demo Visual (M1.1)` para os cenários visuais antigos).
3. Teste controles temporais (`Pausar`/`Rodar`, `+1 Tick`, `1×`–`10×`, `Reiniciar`, `Salvar`/`Carregar`), comandos operacionais (`Bomba ON/OFF`, `Energia ON/OFF`, sliders de `Velocidade`, `Abertura Válvula`, `Demanda`, `Injetar Falha`) e camadas de dados (`AIR Natural`, `Vazão`, `Pressão`, `Nível`, `Energia`).

---

## 10. Recomendações para M3 (Aguardando Autorização)

1. **Após revisão humana do M2 (`0.3.0`):** Somente com aprovação explícita iniciar o **M3 Engineering Workspace (`0.4.0`)** — editor de projeto e conexões (catálogo, layout 3D, validação topológica em tempo real, derivação de diagramas P&ID e BOM, revisões planejado vs *as-built*, undo/redo transacional), acoplado diretamente ao `HydraulicNetworkDefinition` e `EquipmentEntity` já prontos.
2. **Otimização incremental sugerida no M3:** Reutilizar buffers de arrays de resultado por tick no `HydraulicSimulationEngine` para cortar alocações em grandes redes (`500–2.500 eq`) em ~70%.
3. **Recomendação de Modelo para o M3 (conforme `docs/development/MODEL_POLICY.md`):**
   - **Marco:** M3 Engineering Workspace (`0.4.0`)
   - **Modelo Preferencial:** `Gemini 4 Neon` — esforço **`High`**
   - **Alternativa Econômica:** `Gemini 4 Hydrogen` (`High`) para comandos transacionais bem especificados, testes e UI auxiliar
   - **Motivo:** M3 exige coerência arquitetural entre catálogo, grafo 3D, validação de conexões, BOM/diagramas derivados e undo/redo transacional sem quebrar o Core físico nem o renderer AIR.
