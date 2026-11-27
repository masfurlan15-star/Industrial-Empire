# Política de modelos e raciocínio — Industrial Empire
Revisão: 27/11/2026. Recomendações operacionais, não benchmarks nem garantias de precisão. Disponibilidade depende do plano e da versão do Antigravity. Fontes oficiais: https://antigravity.google/docs/models ; https://antigravity.google/docs/rules/ ; https://antigravity.google/docs/skills/ . Verificar novamente antes de recomendar modelos em novos marcos.

## Seleção inicial e por marco
| Marco | Modelo preferencial | Esforço | Alternativa econômica |
|---|---|---|---|
| M0 Foundation | Gemini 4 Neon | High | Gemini 4 Hydrogen / High |
| M1 Art & Technology Pilot | Gemini 4 Neon | High | Hydrogen / High para scripts e integração; manter avaliação humana |
| M2 Industrial Simulation Core | Gemini 4 Neon | Extra (tarefas de solver complexas); High nas demais | Hydrogen / High para testes e implementação bem especificada |
| M3 Engineering Workspace | Gemini 4 Neon | High | Hydrogen / High |
| M4 Automation & Control | Gemini 4 Neon | High; Extra só em problemas críticos | Hydrogen / High |
| M5 Business Foundation | Gemini 4 Neon | High | Hydrogen / High |
| M6 Workforce & Execution | Gemini 4 Neon | High | Hydrogen / High |
| M7 Living Industrial World | Gemini 4 Neon | High; Extra em desequilíbrios sistêmicos difíceis | Hydrogen / High |
| M8 Integrated Gameplay | Gemini 4 Neon | High | Hydrogen / High |
| M9 Vertical Slice | Gemini 4 Neon | High | Hydrogen / High para execução; auditoria independente se disponível |

Para tarefas rotineiras: Hydrogen Medium (documentação, testes definidos, scripts) ou Low (alterações triviais). Para revisão independente de arquitetura ou regressões persistentes: Claude Opus 5.5 Thinking, se disponível; não assumir que há seletor separado de esforço. Alternativa: nova sessão Neon High/Extra, com contexto e evidências independentes. Orchestrator opcional em planos compatíveis: Neon High como planejador, Hydrogen Medium/High como executor se a interface permitir configurar; não é necessário ao M0. Não presumir esforço configurável no CLI do Orchestrator.

## Economia e escalonamento
- Começar no esforço suficiente para o risco. Subir apenas quando houver falha persistente, complexidade comprovada ou decisão irreversível; não repetir o mesmo prompt indefinidamente.
- Após duas tentativas sem evidência de progresso, registrar hipótese, logs, teste reproduzível e propor diagnóstico mais profundo; não mascarar falhas.
- Não usar modelos caros para ler arquivos repetidamente ou rodar scripts; usar comandos e estado curto. Evitar paralelismo sem necessidade; não ativar serviços cobrados ou pagar créditos sem autorização.
- Se o modelo recomendado não estiver disponível, utilizar a alternativa autorizada ou informar a limitação; não instalar modelos locais. Não confundir plano ChatGPT com plano Google.
- Toda entrega de prompt ao usuário deve declarar modelo, esforço, alternativa, motivo e marco. Registrar modelo efetivo quando visível; nunca inventar telemetria, custo ou contagem de tokens.
