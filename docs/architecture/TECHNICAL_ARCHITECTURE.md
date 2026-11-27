# Technical Architecture — Godot 4 .NET + Industrial Simulation Core

## Stack e hipóteses
Godot 4 .NET e C# aprovados como stack proposta, condicionada à validação M0/M1; não instalar automaticamente última versão. .NET SDK compatível com engine; Python e Blender para ferramentas, glTF/GLB para modelos, SVG para ícones, FFmpeg sob demanda, Git. xUnit e BenchmarkDotNet candidatos para testes/benchmarks; registrar versões, licenças e lockfiles. SQLite candidato para saves, JSON para catálogos/mods; decidir persistência via ADR após provas. Renderer Forward+/Mobile/Compatibility a comparar com hardware real. Windows desktop prioritário, sem runtime cloud ou LLM local.

## Dependências
`Core` biblioteca .NET pura: domínio, regras, tempo, física, decisões. Não importa Godot, UI, SQLite ou rede. `Application` orquestra casos de uso, interfaces de persistência, comandos/queries e eventos. `Persistence` implementa portas de armazenamento, esquema, backup e migrações. `Game` integra Godot: cenas 3D, UI, input, áudio e snapshots. `SimulationLab` CLI usa Core/Application sem renderização. Testes de Core independentes da engine. Preferir monólito modular simples, não microsserviços/ECS/frameworks prematuros. Dependências apontam para domínio, não apresentação. Separar comandos mutáveis de consultas e snapshots; não exigir event sourcing integral.

Módulos futuros: World, Time, Economy, Company, Finance, Workforce, Contract, Engineering, Process, Automation, Construction, Maintenance, Technology, Decision, Persistence, Analytics. Criar apenas módulos ativos; fronteiras documentadas, interfaces quando necessárias, sem dezenas de stubs vazios. Transações entre módulos via casos de uso com invariantes explícitas. Uma autoridade de estado da campanha; UI/3D não possuem cópias mutáveis de domínio.

## Estrutura alvo
```
AGENTS.md README.md CHANGELOG.md
/docs/{design,architecture,art,decisions,development,balancing}
/src/{IndustrialEmpire.Core,IndustrialEmpire.Application,IndustrialEmpire.Persistence,IndustrialEmpire.Game}
/content/{equipment,industries,contracts,companies,localization}
/assets/{models,materials,textures,animations,audio,ui}
/art-source/{blender,references,procedural}
/tools/{asset_pipeline,simulation_lab,content_validation,automation}
/tests/{unit,integration,regression,benchmarks}
/skills /licenses /reports /builds
```
Não criar pastas/arquivos inúteis. Separar arte bruta, assets runtime e distribuição. Gitignore para caches, builds, saves pessoais, secrets e downloads; política de arquivos binários grandes e LFS somente se necessidade e custo justificados. Não criar remotos nem publicar sem autorização.

## Contratos técnicos
IDs estáveis e nunca derivados de índices de UI. Catálogos versionados e validados: ID, categoria, fabricante fictício, parâmetros SI, unidades, preço/prazo, modelo de simulação, asset ID e portas. Comandos carregam ID de entidade/revisão, parâmetros e validação; erros estruturados com causa. Eventos têm sequência, calendário, entidade e causa; histórico selecionado para auditoria, não log infinito de cada tick. Seed e streams de RNG separados por subsistema, ordem estável de iteração; não prometer determinismo bit a bit entre plataformas sem teste. Calendário e ticks como valores explícitos; UI renderiza interpolação sem mudar física. Dinheiro exato, física double com tolerância e validação. Localização por chave e formatação cultural; não concatenar frases traduzidas indiscriminadamente.

## Persistência
Salvar estado em snapshot consistente, schemaVersion, versão do jogo/conteúdo, seed/estado RNG, relógios, entidades, revisões, programas, histórico e referências. Definir política de migração e IDs de catálogos; nunca remover ID usado sem migração. Escrita atômica (transação ou arquivo temporário e substituição segura), backup anterior, autosave rotativo e teste de recuperação. SQLite vs JSON: medir tamanho, latência, migração, transação e simplicidade com fixtures; não congelar escolha em M0 sem evidências. Guardar fixtures versionadas pequenas, não saves pessoais. Dados de mods declarativos validados, caminhos confinados, limites de tamanho/complexidade; não carregar executáveis arbitrários. Steam Cloud posterior.

## Desempenho e arte
Camadas L0–L3, processamento por agenda/eventos quando adequado, não atualizar toda empresa por frame. Profiling antes de multithreading; Godot scene tree só conforme garantias da API. Reuso de materiais, instâncias, LOD quando necessário, culling, pools apenas medidos. Hardware de referência real registrado. Objetivos indicativos 1080p/60 FPS desejável, 30 FPS estável mínimo a definir, 50 anos simulados, benchmark 1.000 empresas em fase apropriada. Registrar P50/P95 de frame/tick, memória, tempo e configuração; nunca chamar metas de resultados. Arte e UI renderizadas na engine devem ser avaliadas antes da escala; ver Art Bible.

## M0 — prova técnica mínima
Verificar Godot .NET, SDK e exportação desktop mínima se disponível; build/test Core fora da engine; smoke de integração Game → Application → Core com cenário pequeno; CLI determinística e log de duas execuções com seed fixa; teste de round-trip de fixture experimental, sem fechar tecnologia de save prematuramente. Documentar versão, comandos e limitações. Não implementar solver, editor, economia ou cena definitiva neste marco.
