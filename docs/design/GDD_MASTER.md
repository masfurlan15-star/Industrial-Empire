# GDD Master — Industrial Empire | 0.1.0 conceitual

Este é o índice funcional consolidado do jogo. Leia as especificações associadas para implementação. Estado de todos os sistemas: planejado, não implementado. Prioridades em MVP_SCOPE e DEVELOPMENT_ROADMAP.

## 1. Experiência e ciclo central
O fundador personalizável administra uma empresa de engenharia e serviços em um mundo industrial autônomo. Ciclo: identificar necessidade → avaliar escopo → estimar solução/custos → enviar proposta → disputar e negociar → contratar → engenharia → aquisição → planejamento e montagem → automação → comissionar e aceitar → faturar/receber → operação, manutenção e novos serviços. Cada etapa pode ser manual, assistida ou delegada conforme recursos e competências. A mesma solução pode ter alternativas com custos, desempenho, risco e prazos diferentes. A instalação continua existindo após entrega.

Exemplo: uma indústria precisa de transferência de água confiável; proposta mais barata pode ganhar, mas atraso no fornecedor gera ociosidade, horas extras, retrabalho, multa e perda de margem/reputação. Uma boa solução abre manutenção e modernizações posteriores. Resultados devem ser explicáveis; não apenas rolagens aleatórias.

## 2. Fundação, fundador e progressão
Criar nome, identidade visual, região, formação, experiência e condição financeira da empresa. Formações: mecânica, elétrica, automação, química, produção, civil, técnico, administrador, empreendedor. Atributos técnicos, liderança, negociação, gestão, resolução de problemas, experiência e aprendizagem; escala 1–20 é hipótese. Origem autônomo, familiar, financiada ou investida: capital, dívidas e governança diferentes. Nenhuma formação bloqueia outras especializações para sempre.

Progressão por capacidade real: autônomo → pequena empresa → regional → integradora → grupo → multinacional, sem desbloqueios obrigatórios por número de funcionários. Modelos viáveis independentes: projetos, automação, manutenção, montagem, fabricação, operação de plantas, energia/utilidades e conglomerado. A mesma campanha permite mudar de área. No futuro, fundador envelhece e se aposenta; sucessão por gestores, conselho ou controle da holding, sem fim obrigatório da campanha. Histórico preserva funcionários, contratos, ativos e marcos.

## 3. Ambientes interligados
| Ambiente | Interação |
|---|---|
| Sede | Caixa de entrada, empresa, finanças, RH, departamentos, compras, projetos, calendário, relatórios |
| Mundo industrial | Mapa fictício, polos, clientes, fornecedores, concorrentes, prospecção |
| Engenharia | Diagramas de processo, layout 3D, seleção, conexões, documentação, dimensionamento, planejamento |
| Campo | Obra, montagem, instalação, operação e manutenção visíveis |
| Automação | Blocos lógicos, sinais, testes, alarmes, supervisório |

Um projeto industrial é fonte única de dados; vistas não duplicam estado. Diagramas e layout podem ter metadados de apresentação próprios, mas modificações semânticas passam pelos mesmos comandos. Equipamento selecionável revela histórico, documentos, fornecedor, custos e estado. Planejado versus instalado são revisões distintas; modificar projeto não transforma automaticamente planta existente.

## 4. Gestão empresarial
Finanças: caixa, contas a pagar/receber, capital de giro, patrimônio, depreciação, tributação simplificada, empréstimos, investidores, inadimplência, seguros, dividendos, auditoria. Contratos com diferentes escopos e modalidades (preço global, hora técnica, unitário, administração, turnkey, manutenção, emergência, consultoria, performance). Clientes ponderam preço, técnica, prazo, reputação, risco e garantias. Disputa, revisão, negociação e mudanças de escopo; transparência sobre riscos.

Funcionários têm profissão, competências, personalidade, carga de trabalho, satisfação, salário, ambições e trajetória. Contratação, formação, promoção, saída e concorrência por talentos. Departamentos livremente organizados, terceirização, atribuição de recursos e limites de autonomia. Fundador continua podendo executar engenharia em empresa grande. Filosofia empresarial: preço/qualidade, crescimento conservador/agressivo, terceirização/verticalização, resultado imediato/longo prazo, tecnologia consolidada/inovação, centralização/autonomia. Diretrizes influenciam decisão dos gestores; limites de caixa, compras e margens são restrições explícitas.

Fornecedores: disponibilidade, preço, qualidade, prazo, capacidade, histórico e condições de pagamento; relações recorrentes. Concorrentes aplicam regras econômicas comparáveis ao jogador, com decisões agregadas quando necessário. Reputação multidimensional: qualidade, prazo, preço, inovação, confiabilidade e relacionamento, segmentada por contexto de cliente/mercado.

## 5. Engenharia, processos e automação
Ferramentas integradas para P&ID simplificado, modelo 3D, elétrica, instrumentação, automação, supervisório, lista de materiais e cronograma. Componentes modulares com portas tipadas e comportamento parametrizado. Seleção/dimensionamento assistido ou detalhado; posicionamento e roteamento manual ou assistido; detectar incompatibilidades, acesso e interferências. Geometria, comprimento, diâmetro e componentes afetam custo, perda de carga, montagem, eficiência e manutenção. Catálogos de equipamentos fictícios, variações comerciais e materiais coerentes.

Simulação própria de hidráulica inicialmente, expandindo futuramente a elétrica, mecânica, térmica, pneumática, sólidos e química simplificada. CLP virtual com blocos lógicos, temporizadores, permissões, alarmes e monitoramento; FBD/Ladder/texto estruturado e PID mais avançado são posteriores. Supervisório funcional com estados, comandos autorizados, tendências e alarmes. Não exportar código executável de CLP real ou conectar o jogo a hardware de produção. Biblioteca empresarial reutilizável de projetos, funções e padrões, validada antes de reutilização.

## 6. Execução, comissionamento e manutenção
Planejamento com atividades, dependências, materiais, ferramentas, pessoas e capacidade; contratação/terceirização, turnos, desvios, compras, avanço físico e retrabalho. Projeto materializa-se progressivamente no campo. Comissionamento: validações simuladas de instalação, sinais, lógica, acionamento, integração e desempenho contratual. Entrega por critérios técnicos e comerciais, treinamento/documentos simplificados e aceite. Não é checklist profissional certificável. Após entrega, desgaste e manutenção preventiva/corretiva; garantia, falhas, histórico e modernização. Manutenção preditiva mais avançada futuramente.

## 7. Mundo dinâmico e longevidade
Região → cidades → empresas/complexos → unidades → equipamentos. Geração procedural parametrizada, sementes e histórico persistente; nomes e capacidades variados mas coerentes. Oportunidades por falha, desgaste, demanda, eficiência, obsolescência, expansão, crise e regulação fictícia; prospecção espontânea com retorno simulado. Economia de oferta/demanda, suprimentos, energia, mão de obra e infraestrutura. Concorrentes adaptam estratégias, contratam, crescem, falham e entram/saem do mercado. Crises têm sinais e meios de resposta, não punição arbitrária.

Longo prazo: evolução tecnológica heterogênea (convencional, automatizada, conectada, autônoma), P&D, produtos próprios, protótipos, produção e licenciamento fictício, expansão regional/internacional, moedas, aquisições, holdings e integração de subsidiárias. Conhecimento acumulado por experiência, bibliotecas, treinamento e padrões. Relatórios de mercado têm incerteza e não são oniscientes. Campanhas de décadas, sem vitória obrigatória. Modos futuros: sandbox, carreira, desafios, cenários, engenharia livre, recuperação e conteúdo comunitário. Conquistas diversificadas (primeiro contrato, confiança, eficiência, especialização, expansão). Mods de equipamentos, mercados, mapas, empresas, cenários, traduções e compartilhamento de projetos; Workshop futuro, sem scripts arbitrários no MVP.

## 8. Tempo e escalas
Calendário empresarial por horas/dias/meses/anos, pausa, aceleração, avanço até evento e interrupções configuráveis. Tempo industrial por ticks fixos de segundos/subsegundos configurados no núcleo, passo e aceleração. Ambos têm relação explícita: testes em bancada isolada não alteram ativos reais; operação em campo avança o relógio do mundo segundo política definida. Evitar dupla contagem; documentar conversões e transições. L0 detalhado em foco, L1 projetos, L2 indústrias regionais agregadas, L3 macroeconomia futura. Preservar inventário, condição, energia/produção acumuladas, estados e histórico ao mudar de nível.

## 9. UX e acessibilidade
Dashboard personalizável, navegação contextual, caixa de entrada com ações e filtros, busca global por ID/nome, relatórios causais, comparação de propostas/equipamentos. Assistente determinístico explica problemas e alternativas; verificações fundamentais nunca dependem de contratar especialista. Assistência simplificada, assistida e detalhada por sistema; separar dificuldade econômica de nível de interface. Tutoriais opcionais integrados ao primeiro contrato, enciclopédia de conceitos e limites da simulação. Objetivo inicial ilustrativo: fundar, receber primeiro contrato, engenharia, entrega e contratação em primeiras horas; medir com playtests, não impor espera.

Interface 2D profissional; 3D isométrico ajustável. Overlays: fluxo, pressão, elétrica, sinais, temperatura, desgaste, produtividade, custo e construção conforme disponíveis. Indicadores com texto/ícones além de cor, fontes e escala ajustáveis, contraste, temas, teclado, redução de movimento, áudio independente, opções gráficas, desfazer/refazer, favoritos e templates. Português e inglês com chaves localizadas. Sons operacionais respondem a estados, alertas não exclusivamente sonoros. Documentos automáticos: propostas, materiais, instrumentos, diagramas, cronogramas, testes, manutenção e demonstrativos; exportação PDF futura. Saves rotativos, versões, backup, integridade, migração e histórico; Steam Cloud e ironman futuros.

## 10. Arte e tecnologia
Direção: Realismo Industrial Estilizado. Ver ART_BIBLE e ASSET_PIPELINE para requisitos obrigatórios. Núcleo ISC independente de Godot; C#/.NET, Godot 4 .NET candidato aprovado para validação, Blender/Python/glTF, dados versionados. Sem modelos locais, IA generativa não obrigatória no runtime. Ver arquitetura e especificações.

## 11. Escopo de entrega
MVP água e utilidades industriais em Vale Meridian; estação de bombeamento é primeira fatia. O roadmap M0–M9 determina ordem e gates. Visão de longo prazo não autoriza implementar sistemas fora do marco. Validar diversão cedo em cenários pequenos. Não atribuir datas, vendas ou capacidade comprovada sem evidências.
