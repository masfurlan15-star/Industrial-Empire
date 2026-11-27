# ADR-003 — M1 Renderer Selection, Procedural Blender Pipeline & Runtime Asset Layout

- **Status:** Aceita (provisória para M1 `0.2.0`; direção artística entre Proposta A e Proposta B aguarda aprovação humana obrigatória)
- **Data:** 2026-11-27
- **Autor:** Google Antigravity (M1 Art & Technology Pilot)

## Contexto
Durante o M1 precisamos definir com evidências reais na máquina de referência (`Intel Core i5-1135G7`, `Intel Iris Xe Graphics`, `8 GB RAM`):
1. Qual renderizador do Godot 4.7.2 (`forward_plus`, `mobile`, `gl_compatibility`) entrega o melhor equilíbrio entre fidelidade PBR e estabilidade de quadros.
2. Como estruturar a modelagem procedural no Blender 4.5.9 LTS para atender às Propostas A e B sem duplicar ecossistemas de assets.
3. Onde armazenar assets runtime para que `src/IndustrialEmpire.Game/project.godot` carregue tudo nativamente via `res://` sem duplicação de arquivos binários no Git.

## Evidências Medidas na Máquina de Referência (`1280×720`, Medium, Proposta A, pós-otimização)
- `forward_plus` (Vulkan 1.4): **45,7 FPS médio / 45,0 FPS mediano / 42,5 FPS 1% low**, `95` draw calls, `56,1 MB` RAM estática, `189,4 MB` VRAM. Em `1600×900` Medium: **36,4 FPS** (Proposta A) e **57,0 FPS** (Proposta B). Em `1920×1080` Medium: **30,1 FPS** (média 3×60s Proposta A com troca) e **41,1 FPS** (Proposta B).
- `mobile` (Vulkan 1.4): **33,6 FPS médio / 28,0 FPS 1% low**, `54` draw calls, `156,0 MB` VRAM — consistentemente mais lento que `forward_plus` nesta GPU desktop integrada devido à ausência de depth pre-pass completo e diferenças de agendamento no driver Intel Vulkan, além de não suportar SSAO.
- `gl_compatibility` (OpenGL 3.3): **61,3 FPS médio / 45,8 FPS 1% low** em 720p (`38,6 FPS` em 1080p), `101,5–115,1 MB` VRAM, porém `345` draw calls e fidelidade PBR/sombras mais limitada.
- Otimização de largura de banda (`OL-007`): remover `Uv1Triplanar` (substituído por UVs box geradas no Blender), reduzir o atlas de sombra direcional para `2048` e usar `FXAA` no preset `Medium` elevou a taxa de quadros em **+94% a +101%** sem perda visual perceptível.

## Decisão
1. **Renderizador primário PC/Steam:** Adotar **`forward_plus`** em `src/IndustrialEmpire.Game/project.godot` (com `directional_shadow/size = 2048` e preset `Medium` usando `FXAA`, 2 splits, sem SSAO; `High` reservando `SSAO + MSAA 2× + 4 splits` para GPUs dedicadas). Manter **`gl_compatibility`** testado como fallback leve via `--rendering-method gl_compatibility`.
2. **Pipeline Blender 4.5.9 LTS portátil isolado:** Instalado em `.tools/blender/` (gitignored, verificado por SHA-256). Scripts parametrizados em `art-source/procedural/` geram **18 famílias modulares** em perfis `technical` (Proposta A) e `diorama` (Proposta B — redução de **~41%** de triângulos) com portas SI idênticas e 14 slots de materiais compartilhados. Fontes `.blend` preservadas em `art-source/blender/`.
3. **Layout de assets runtime:** Armazenar GLBs e texturas runtime em `src/IndustrialEmpire.Game/assets/{models,textures}/` (carregamento direto `res://assets/...` sem cópias duplicadas) mantendo o registro canônico em `assets/ASSET_REGISTRY.json` com hashes SHA-256 verificados por testes automatizados.

## Consequências
- **Positivas:** Excelente fluidez em GPU integrada (46 FPS em 720p e 57 FPS em 900p Proposta B) com qualidade PBR completa de desktop; zero duplicação de binários no Git; troca instantânea entre Propostas A e B.
- **Limitações:** Preset `High` com SSAO + MSAA 2× exige GPU dedicada para >30 FPS em 900p/1080p; requisitos mínimos finais só poderão ser definidos após testar em múltiplas máquinas.
