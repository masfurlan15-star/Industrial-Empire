# MVP Scope — Foundation: Water & Industrial Services

## Alvo
Primeira campanha curta completa e repetível: jogador cria empresa, encontra um contrato, propõe solução viável, projeta, compra, monta, automatiza, testa, entrega, recebe, observa manutenção e repete. Windows offline, 3D isométrico e interface 2D, PT-BR/EN preparados. M0 não é o MVP; M9 é o alvo da primeira fatia representativa.

## Mundo inicial (proposta ajustável)
Vale Meridian; cinco cidades: Meridian (sede), Santa Aurora (agroindústria), Ferrovale (metais), Águas Claras (utilidades), Nova Aliança (alimentos). Aproximadamente 15 clientes, 5 concorrentes e fornecedores suficientes para oferecer escolhas reais. Usar Aurora Alimentos, Santa Aurora Bioenergia, Meridian Utilities, Ferrovale Industrial, Águas Claras Ambiental, Nova Aliança Bebidas, Centralis Process e Vale Norte Logística como nomes provisórios; completar catálogo fictício quando necessário. Indústrias de outros setores apenas agregadas; água/utilidades detalhadas.

## Primeira missão IE-0001 (fixture de teste proposta)
Aurora Alimentos S.A. solicita automatização da transferência de água: vazão mínima 40 m³/h, manual e automático, nível/pressão, CLP virtual, 30 dias, orçamento de referência R$ 58.000. Fundador inicia com capital ilustrativo R$ 75.000 e pequeno escritório, único profissional inicial (fundador). Orçamento referência não é teto rígido salvo se contrato disser; custo real deriva de itens, tarefas e condições. Todos os valores são fictícios; medir solvência e diversidade de soluções antes de congelar.

Primeiro cenário: dois tanques, bomba, motor/inversor quando aplicável, tubulações, válvulas, sensores, painel, controlador e estrutura. Condições de demonstração: origem acima de 15%, destino abaixo de 90%, ausência de falha, comando ativo. Esses limites são parâmetros de gameplay, não especificação de segurança real. Vazão real do jogo deve vir do modelo hidráulico, não de constante 45 m³/h. Testar esvaziamento, enchimento, falha e recuperação; não permitir transferência sem massa disponível.

## Escopo in / out
| Domínio | In (até M9) | Out / futuro |
|---|---|---|
| Fundador | Formação e atributos básicos | Envelhecimento/sucessão |
| Empresa | Uma empresa, caixa e custos | Holdings, aquisições, contabilidade avançada |
| Mercado | Região, clientes persistentes, concorrência básica, fornecedores | Comércio internacional, macroeconomia integral |
| Comercial | Escopo, preço, prazo, pagamentos e aceite | Negociações sofisticadas e consórcios |
| Pessoas | Contratação, capacidade, competência, delegação básica | Carreiras e personalidades profundas |
| Engenharia | Grafo hidráulico, catálogo, layout e conexões 3D, validação | CAD completo, elétrica detalhada, térmica, química |
| Automação | Blocos, sensores, comandos, temporizadores e HMI básico | Ladder/ST, editor HMI completo, PID avançado |
| Execução | Tarefas e dependências, compras, montagem e testes | Obras complexas e fabricação própria |
| Operação | Desgaste, falha e manutenção básica | Preditiva e plantas industriais próprias |
| Conteúdo | Água/armazenamento/bombeamento/utilidades | Tratamento complexo, efluentes, sucroenergia, mineração etc. |
| Interface | Dashboard, caixa de entrada, tutorial e assistência | Customizações avançadas, exportação PDF |
| Persistência | Save versionado, backup, migração e replay de testes | Steam Cloud, ironman |
| Mods | Catálogos validados e IDs preparados | Workshop e ferramentas completas |

## Catálogo mínimo por necessidade
Tanques, bombas centrífugas, motores, inversores, tubos, curvas, tees, reduções, flanges, válvulas de bloqueio/retenção/controle, sensores de nível/pressão/vazão, painel, fonte e CLP virtual, bases/suportes/plataformas e piso. Quantidade de famílias e variações depende do ciclo jogável; não fabricar catálogo grande antecipadamente. M1 usa subconjunto piloto, M2 componentes efetivamente simuláveis, M3 conecta dados e apresentação.

## Aceite do MVP
- Completar IE-0001 e pelo menos um contrato subsequente gerado por necessidade, usando somente UI do jogo; registrar custos e decisões.
- Múltiplas soluções plausíveis, incluindo solução insuficiente detectável e caminho de correção; nenhuma aprovação baseada somente em clique.
- Jogador consegue salvar, fechar, reabrir e continuar com ativos, contrato, dinheiro, calendário e automação consistentes.
- Concorrentes e clientes continuam evoluindo ao avançar dias; contratos não surgem de fonte desvinculada da necessidade.
- Cena 3D coerente e aprovada humanamente; testes reais de FPS/memória, logs e capturas.
- Jogabilidade entendida por pessoa não técnica em playtest; assistência explica resultados. Não confundir passar testes automatizados com diversão comprovada.
