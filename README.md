# Industrial Empire | Pacote de pré-produção 0.1.0 — edição Antigravity (r1)

**Revisão:** 27/11/2026 • **Estado:** especificação conceitual, não implementação.

Este pacote consolida as decisões aprovadas pelo fundador do projeto nas versões 0.0.1–0.0.9. Nome, geografia, valores, quantidades, métricas e stack específica de versões são provisórios onde indicado. Não contém executáveis, código do jogo ou assets licenciados.

## Como iniciar
1. Extraia o pacote para uma pasta exclusiva do Industrial Empire, preferencialmente em unidade com espaço suficiente. Não extraia sobre projetos existentes.
2. Abra essa pasta como projeto local no Google Antigravity. Selecione Gemini 4 Neon / High (alternativa: Gemini 4 Hydrogen / High), conforme disponibilidade. Envie `START_M0.md`; o agente deverá ler `ANTIGRAVITY_MASTER_PROMPT.md` e executar o M0.
3. Autorize apenas operações necessárias ao projeto. O agente deve inspecionar ferramentas existentes antes de instalar qualquer coisa.
4. Ao finalizar M0, traga o relatório `reports/M0_FOUNDATION_REPORT.md` à central para revisão. Não inicie M1 até que as pendências bloqueantes estejam resolvidas e o usuário autorize o próximo marco.

## Índice de contexto
| Arquivo | Quando consultar |
|---|---|
| `AGENTS.md` | Toda sessão de desenvolvimento |
| `docs/design/PROJECT_VISION.md` | Decisões de produto e limites |
| `docs/design/GDD_MASTER.md` | Mecânicas, UX, visão e interações |
| `docs/design/MVP_SCOPE.md` | Escopo e primeiro ciclo jogável |
| `docs/design/ECONOMY_SPEC.md` | Empresas, finanças, pessoas e mercado |
| `docs/design/SIMULATION_SPEC.md` | Redes, física, automação e testes |
| `docs/architecture/TECHNICAL_ARCHITECTURE.md` | Núcleo, persistência, engine e contratos de módulos |
| `docs/art/ART_BIBLE.md` | Toda tarefa visual |
| `docs/art/ASSET_PIPELINE.md` | Produção, fontes, licença e QA de recursos |
| `docs/development/DEVELOPMENT_ROADMAP.md` | Marco ativo e dependências |
| `docs/development/QUALITY_GATES.md` | Testes e aceite |
| `docs/development/WORKFLOW.md` | Contexto, skills, Git, relatórios e aprendizado |
| `docs/decisions/DECISION_REGISTER.md` | Decisões e hipóteses em aberto |
| `ANTIGRAVITY_MASTER_PROMPT.md` | Instrução inicial M0; não é ordem para implementar todos os marcos |
| `START_M0.md` | Mensagem curta para iniciar M0 |
| `docs/development/MODEL_POLICY.md` | Seleção de modelo, esforço e escalonamento |

Os documentos especializados detalham o GDD. Em caso de conflito, decisões expressamente aprovadas e ADRs posteriores autorizados prevalecem. Registre conflitos; não os resolva silenciosamente. Propostas numéricas podem ser calibradas mediante evidência sem alterar os pilares.
