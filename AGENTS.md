# AGENTS.md — Industrial Empire

## Missão e fonte de verdade
Construir gradualmente um simulador industrial híbrido, original, offline, para PC/Steam, com qualidade comercial e arquitetura durável. Leia README, marco ativo e decisões relevantes; consulte GDD e specs somente conforme a tarefa. O pacote 0.1.0 é pré-produção; não declare jogo implementado. Não execute próximos marcos sem autorização. Em conflito, preserve decisão aprovada, registre e solicite decisão se essencial.

## Regras inegociáveis
- Trabalhar dentro do workspace Industrial Empire. Inspeção read-only de hardware e caminhos de ferramentas é permitida; não alterar outros projetos, dados pessoais, configurações globais ou desinstalar programas. Não acessar credenciais. Não usar comandos destrutivos. Não criar remotos ou publicar.
- Nenhum gasto, assinatura, serviço pago, modelo de IA local ou download grande desnecessário. Usar ferramentas existentes e dependências gratuitas necessárias, verificadas; instalações devem ser isoladas quando viável. Solicitar autorização se exigir admin, mudanças globais, custo, login ou termo relevante. Registrar versões e origem; não contornar permissões.
- Core C# puro separado de Godot, estado único de projeto/campanha, lógica virtual offline, dados validados e IDs estáveis. Evitar arquitetura excessiva; implementar fatias pequenas, não módulos vazios ou funcionalidades futuras.
- Arte: Realismo Industrial Estilizado; não usar estética genérica IA, saturação/brilho exagerado, geometria falsa, recurso sem licença. Priorizar referências técnicas autorizadas, materiais PBR, Blender procedural e assets licenciados. Ler Art Bible em tarefa visual. M1 requer duas propostas renderizadas na engine e aprovação humana antes de arte definitiva em escala. Placeholders explícitos.
- Testar e medir. Não substituir física por resultados arbitrários, simulações por imagens, nem evidências por afirmações. Testes reproduzíveis, logs reais, regressão, save/backup e qualidade humana conforme gate. Não mudar testes para mascarar falhas. Simulador de jogo, não projeto industrial certificado.
- Google Antigravity é o agente principal; Codex é opcional apenas para auditoria independente autorizada; não sobrepor alterações. Git local, commits recuperáveis, verificar status antes de mudanças; preservar trabalho preexistente. Não incluir secrets, builds/cache, saves pessoais ou arte sem licença.
- Economia de contexto: índice, estado curto, ADR, scripts e skills úteis sob demanda. Não reler tudo ou gerar documentação duplicada. Aprendizado operacional por falhas, testes e procedimentos, não treinamento de modelo.

- Consultar `docs/development/MODEL_POLICY.md` antes de recomendar modelo. Não alterar modelo/effort, plano, limites ou cobrança sem autorização; informar a configuração efetiva se verificável e recomendar escalonamento se necessário. Usar regras deste workspace, skills locais sob demanda e permissões restritas; nunca alterar configuração global. Arte e segurança não podem ser sacrificadas para economizar tokens.

## Autonomia
Autorizado: implementar escopo aprovado, pesquisar docs públicas, testar, corrigir, refatorar dentro da arquitetura, criar scripts, usar assets gratuitos verificados, ajustar balanceamento com evidência. Requer aprovação: alterar identidade/arquitetura fundamental, expandir marco, gastos, acesso/alteração fora do workspace, publicação, instalações invasivas. Decisões provisórias técnicas podem ser propostas e medidas sem congelá-las. Se bloqueado, entregar o que funciona e documentar exatamente o restante.

## Rotina
1. Identificar marco e requisitos, inspecionar estado real e Git.
2. Plano pequeno; implementar com testes.
3. Rodar suíte relevante, validar evidências e diff.
4. Atualizar CURRENT_STATE, decisões, changelog e relatório.
5. Criar checkpoint seguro; reportar PASS/FAIL/BLOCKED/N/A; parar no limite autorizado.
