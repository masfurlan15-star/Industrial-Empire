# ADR-006 — Fonte Única de Verdade no M3 Engineering Workspace e Separação Projeto vs Execução

- **Status:** Aprovado (implementado em `0.4.0`)
- **Data:** 2026-11-27
- **Relacionado a:** `ADR-002`, `ADR-003`, `ADR-004`, `ADR-005`, `DEC-015`, `DEC-016`

## Contexto

No M3 (`0.4.0`), o jogador passa a construir instalações industriais livres em 3D, conectar tubulações, inspecionar e editar parâmetros, visualizar fluxograma 2D (PFD), consultar BOM e validar/simular a instalação no motor hidráulico M2 (ISC). Sistemas concorrentes em editores CAD/jogos frequentemente sofrem dessincronização quando a cena 3D, o fluxograma 2D, a BOM e o solver físico mantêm grafos próprios ou quando salvar o jogo mistura o projeto editável com estados transitórios de simulação.

## Decisão

1. **Fonte Única de Verdade (`IndustrialProject`):** todas as entidades lógicas (unidades, equipamentos com `StableId`, transform 3D, parâmetros editáveis e conexões roteadas) residem em `IndustrialEmpire.Core.Engineering.IndustrialProject`. Cena 3D AIR, PFD 2D, BOM, Assistente e compilação ISC são derivados puros.
2. **Edição Transacional (`TransactionalProjectEditor`):** toda mutação de projeto passa por comandos atômicos validados com suporte a Undo/Redo (incluindo exclusão em cascata de conexões e reroteamento ortogonal de tubulações).
3. **Desacoplamento PFD 2D ↔ Layout 3D:** `FlowsheetPosition2D` é metadado estritamente visual (`VisualOnlyRevision`); arrastar símbolos no fluxograma 2D jamais altera `SpatialTransform` 3D nem recompila a rede física.
4. **Roteamento 3D sem Dupla Contagem de Elevação:** o roteamento ortogonal Manhattan alimenta o motor M2 com comprimento real $L$ e perdas localizadas $K$ (curvas 90° e reduções), enquanto a carga estática permanece exclusivamente nas cotas $z$ dos nós hidráulicos.
5. **Persistência Explícita Separada:** projetos editáveis (`*.ieproj.json`, `0.4.0-m3-project`) são salvos separadamente de snapshots de execução hidráulica (`*.iesim.json`, `0.2.0-m2-experimental`), ambos com escrita atômica e rotação `.bak`, mantendo compatibilidade de leitura com M0/M2/M3.

## Consequências

- **Positivas:** zero divergência entre 3D, 2D, BOM e física; zero duplicação de contagem por LOD na BOM; retestes limpos sem corromper o projeto editável; base imediata para sinais de sensores/atuadores no M4.
- **Trade-offs aceitos:** alterações topológicas em projetos interativos reconstroem a árvore 3D a partir da fonte única (rápido: `< 40 ms` até 500 equipamentos via MultiMesh/LOD), enquanto edições visuais/2D atualizam incrementalmente sem tocar o 3D.
