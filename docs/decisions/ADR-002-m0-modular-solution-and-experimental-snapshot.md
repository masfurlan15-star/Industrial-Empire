# ADR-002 — Estrutura Modular M0 e Formato Experimental de Snapshot

- **Status:** Aceita (escopo M0; escolha definitiva de persistência adiada para ADR futuro com benchmarks)
- **Data:** 2026-11-27
- **Autor:** Google Antigravity (M0 Foundation)

## Contexto
O marco M0 exige validar a separação arquitetural de `TECHNICAL_ARCHITECTURE.md`: núcleo puro `.NET` sem dependência da engine, camada de aplicação com fronteira de comandos/consultas, CLI `SimulationLab` headless, projeto `Game` Godot 4 .NET consultando o mesmo estado, determinismo com seed fixa e prova de round-trip de snapshot sem congelar prematuramente SQLite vs JSON.

## Alternativas Consideradas
1. **Escolher SQLite já no M0:** Rejeitada pois `TECHNICAL_ARCHITECTURE.md` e `ANTIGRAVITY_MASTER_PROMPT.md` determinam explicitamente não congelar SQLite vs JSON sem comparação empírica em fixtures representativas.
2. **Colocar código de simulação diretamente nos scripts Godot:** Rejeitada por violar a regra inegociável de Core C# puro testável fora da engine.
3. **Solução modular mínima (`Core`, `Application`, `SimulationLab`, `Game`, `Tests`) com porta `IStateSnapshotStore` e implementação experimental `ExperimentalJsonStateStore`:** Escolhida.

## Decisão
- Criar apenas os módulos necessários ao M0:
  - `src/IndustrialEmpire.Core` (biblioteca `.NET 8` pura; verificada por teste de reflexão para não referenciar `Godot`, `Sqlite` ou `Windows`).
  - `src/IndustrialEmpire.Application` (orquestração de comandos/consultas `SimulationWorkspaceService`, fábrica de fixture `M0FixtureFactory`, porta `IStateSnapshotStore` e implementação `ExperimentalJsonStateStore` com escrita atômica via arquivo temporário + rotação `.bak`).
  - `tools/simulation_lab/IndustrialEmpire.SimulationLab` (CLI headless determinística).
  - `src/IndustrialEmpire.Game` (Godot 4.7.2 .NET consumindo `Application -> Core`, com suporte a modo smoke headless `-- --smoke`).
  - `tests/unit/IndustrialEmpire.Core.Tests` e `tests/integration/IndustrialEmpire.Integration.Tests` (xUnit).
- Utilizar uma **fixture técnica explícita** (`M0 Technical Probe (Non-Physical Fixture)`), nunca declarada como solver hidráulico ou simulação física real.
- Utilizar `CanonicalDigest` (SHA-256 sobre representação canônica com `CultureInfo.InvariantCulture`) como contrato de equivalência bit-a-bit entre CLI, testes e execução dentro do Godot.
- Marcar explicitamente o formato de snapshot como `0.1.0-m0-experimental` (`json-m0-experimental`).

## Consequências
- **Positivas:** Fronteira de persistência desacoplada por interface (`IStateSnapshotStore`), pronta para benchmark comparativo SQLite vs JSON em marco posterior; zero stubs vazios de módulos futuros.
- **Limitações conhecidas:** O formato `0.1.0-m0-experimental` não tem garantia de migração retroativa para saves reais futuros; não inclui solver hidráulico, economia ou cena 3D definitiva.
