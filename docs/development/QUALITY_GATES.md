# Quality Gates — critérios de aceitação

## Status e evidências
Para cada gate use PASS (executado com evidência), FAIL (executado e reprovado), BLOCKED (não executável, motivo e plano), N/A (não aplicável, justificativa). Nenhum teste não executado pode ser PASS. Relatar comando, versão, seed, commit, ambiente, resultado, duração e caminho dos artefatos. Diferenciar teste unitário, integração, smoke, benchmark, revisão humana e hipótese. Não inventar logs, capturas, dados de vendas, testes ou execução.

## Gates gerais
| Gate | Critério | Evidência |
|---|---|---|
| Funcional | Requisitos do marco demonstrados, falhas tratadas | testes e cenário reproduzível |
| Regressão | Suítes existentes preservadas; não excluir teste para passar | logs antes/depois e alterações justificadas |
| Arquitetura | Core sem engine/UI; dependências e IDs consistentes | build independente, revisão |
| Dados | invariantes de domínio, validação, round-trip, migração quando aplicável | fixtures e testes |
| Arte | Art Bible; placeholders identificados; aprovação humana no M1 | captura engine, checklist, parecer |
| Licença | recursos distribuíveis com licença comprovada e inventário | registry e evidência |
| Desempenho | medir no mesmo hardware/configuração; regressões relevantes explicadas | FPS/frame time, tick P50/P95, RAM, tamanho save, duração |
| UX | erros compreensíveis, teclado, localização, contraste, feedback | checklist e playtest quando aplicável |
| Segurança operacional | sem alterar arquivos alheios, sem secrets/serviços pagos | diff, comandos e registro de dependências |
| Documentação | alterações, ADRs, comandos e pendências atualizados | docs, changelog, relatório |
| Versionamento | checkpoint recuperável, árvore de trabalho compreendida | hash e status Git |

## Laboratórios
Simulation Lab: economia 1, 10, 50 anos e lotes até 1.000 campanhas quando desempenho permitir; registrar distribuição e divergências. Engineering Lab: massa, energia, comportamento, lógica e condições-limite. Visual Lab: piloto, capturas de zoom e iluminação, coerência e QA humano. Performance Lab: baseline e escalabilidade, sem metas tratadas como resultados. Regression Lab: fixtures, saves, migrações, replays, recursos já aprovados. Rodar testes focados durante tarefa e suíte relevante antes do checkpoint; campanha massiva só quando necessária, sem gastar tokens em dados brutos enormes.

## Bloqueios obrigatórios
Falhas de integridade ou perda de save, licença incerta em asset distribuído, quebra de arquitetura sem ADR autorizado, arte piloto reprovada, build impossível, regressão crítica, dano a projeto externo ou custos não autorizados bloqueiam avanço. Registrar limitações não críticas explicitamente. M0 aceita somente gates aplicáveis; aprovação artística e benchmark de campanha longa ainda não aplicáveis. O agente não substitui o parecer humano. A liberação de marco subsequente pertence ao usuário.
