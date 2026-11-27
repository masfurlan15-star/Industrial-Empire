# Registro Formal de Aprovação Humana — M3 Engineering Workspace (`0.4.0`)

- **Decisão:** **APROVADO** (`DEC-017`)
- **Data da Aprovação Humana:** `2026-11-27`
- **Aprovador:** Fundador do Projeto (Autorização Expressa de Continuidade)
- **Objeto Aprovado:** Ambiente de engenharia 3D editável (`IndustrialProject` como fonte única de verdade — `ADR-006`), catálogo orientado a dados (`0.4.0-m3-catalog`, 26 itens fictícios), colocação/rotação/movimento/duplicação/exclusão 3D com grade e snap, validação de portas e roteamento ortogonal 3D conectado ao motor M2 ISC sem dupla contagem de elevação, Undo/Redo transacional (200 etapas), Fluxograma 2D interativo desacoplado do 3D, BOM derivada com exportação CSV, Assistente de Engenharia determinístico, Modo Construção ↔ Modo Teste, 5 desafios abertos (`C01`–`C05`), persistência separada (`0.4.0-m3-project` vs `0.2.0-m2-experimental` com leitura compatível M0/M2/M3) e Visual QA (12 PNGs + `m3_build_to_simulate.mp4`) entregues no marco **M3 (`0.4.0`)**.
- **Checkpoint Associado (Preservado sem Alteração Retroativa):**
  - Tag candidata preservada: `v0.4.0-m3-candidate`
  - Commit de referência: `350abab` (implementação `c9da0ac`)
  - Backup limpo preservado: `backups/IndustrialEmpire_M3_0.4.0_backup.zip` (`127,91 MB`, `SHA-256: 3cd161583e3f2d6136d248c287e4e26d2bf7f65ccb0be1ddd0bdede97b7ae16b`)
- **Evidências Históricas Preservadas (Inalteradas):**
  - `reports/M0_FOUNDATION_REPORT.md`, `reports/M1_ART_TECHNOLOGY_REPORT.md`, `reports/M1_1_HYBRID_SCALABILITY_REPORT.md`, `reports/M2_INDUSTRIAL_SIMULATION_REPORT.md`, `reports/M3_ENGINEERING_WORKSPACE_REPORT.md`
  - Tags `v0.2.0-m1-candidate`, `v0.2.1-m1.1-candidate`, `v0.3.0-m2-candidate`, `v0.4.0-m3-candidate`
  - Backups `M1_0.2.0`, `M1_1_0.2.1`, `M2_0.3.0`, `M3_0.4.0`
- **Efeitos de Governança:**
  1. `IndustrialProject` consolidado como fonte única de verdade para evolução de automação (CLPs, tags, sinais, supervisório e alarmes).
  2. Autorizado o desenvolvimento do marco **M4 Automation & Control (`0.5.0`)** incluindo auditoria obrigatória de estabilidade de quadros do M3 (`500 eq / 720p Medium`). O marco **M5** permanece não autorizado.
