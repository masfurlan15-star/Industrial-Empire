# Asset Pipeline — produção e rastreabilidade

## Fontes candidatas
Poly Haven (https://polyhaven.com/), ambientCG (https://ambientcg.com/), Kenney (https://kenney.nl/assets), Fab (https://www.fab.com/), Sketchfab (https://sketchfab.com/), Blender (https://www.blender.org/). As primeiras são conhecidas por bibliotecas CC0; verificar licença específica e termos atuais antes de cada uso. Não assumir que todo asset em marketplace é comercialmente utilizável. Catálogos e bibliotecas CAD de fabricantes são referências, não licença automática para redistribuição. Não baixar conteúdo pago, com login/termos incompatíveis ou licença incerta; registrar bloqueio. Priorizar gratuitos/licença comercial adequada e sem atribuições incompatíveis. Sem instalação de modelos IA locais; geração externa opcional dentro de recursos já autorizados.

## Fluxo
1. Definir necessidade visual e uso real no jogo; reunir referências técnicas permitidas.
2. Comparar recurso externo, modelagem procedural/convencional e IA; escolher por qualidade, custo, licença e desempenho, não pela origem.
3. Registrar fonte antes da importação; guardar licença e atribuições quando exigidas. Não incluir referências não redistribuíveis no build.
4. Modelar/adaptar no Blender, preferindo scripts Python parametrizados para tanques, tubos, flanges, suportes, estruturas e painéis. Bombas/motores por modelos-base reconhecíveis, materiais e componentes próprios. Parâmetros reproduzíveis, seeds, variantes limitadas.
5. Padronizar escala (metros), eixos, origem, pivô, nomes, UV, materiais, normais e posições de portas; alinhar conectores visuais aos IDs de domínio. Exportar GLB/glTF, validar importação e colisões; manter bruto separado.
6. Otimizar mediante medição: malha, textura, LOD, instância, material compartilhado; registrar orçamento por categoria só após benchmark. Texturas em resolução adequada, sem exagero.
7. Renderizar no jogo em zoom de referência, comparar ao padrão visual, executar QA e medir desempenho.
8. Classificar `placeholder`, `candidate`, `approved`, `rejected`; aprovação humana do piloto e revisão de itens críticos. Registrar versão, alterações e evidências; não incluir rejeitados no build.

## Registro de assets (schema inicial proposto)
`asset_id`, `type`, `family`, `source_kind` (original/procedural/external/AI-assisted), `source_url`, `creator`, `license_id`, `license_url`, `license_evidence_path`, `retrieved_at`, `attribution`, `commercial_use_verified`, `redistribution_constraints`, `source_hash`, `derived_from`, `tool_version`, `generation_notes`, `changes`, `runtime_path`, `review_status`, `reviewer`, `review_date`, `qa_evidence`, `performance_notes`. Campos desconhecidos não inventados; candidato sem licença comprovada bloqueado para distribuição. Original procedural registra origem, script e dependências. Uso de IA em conteúdo distribuído identificado para revisão de declaração Steam vigente. Não coletar secrets em metadata.

## Arquivos vivos a criar quando necessários
`ASSET_REGISTRY.json`, `ASSET_LICENSES.md`, `VISUAL_QA.md`, `VISUAL_STYLE_GUIDE.md`, `MATERIAL_LIBRARY.md`, `UI_DESIGN_SYSTEM.md`, `PERFORMANCE_BUDGET.md`, `ART_REFERENCES.md`. M0 prepara estrutura/schema mínimo; M1 valida ferramentas e materiais com exemplos reais. Não duplicar Art Bible em documentos vazios. Capturas de marketing serão de jogo real e aprovadas; arte promocional não deve representar features/qualidade inexistentes. Verificar regras atuais de distribuição e declaração de IA antes de release.
