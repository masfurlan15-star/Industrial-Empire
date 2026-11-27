# Development Roadmap — M0 a M9

Versões representam marcos internos, não datas nem maturidade comercial garantida. Somente implementar marco autorizado; dividir em tarefas pequenas. Ao final, relatório, evidências, checkpoint e revisão. Bloqueios reais suspendem avanço; não marcar PASS sem execução. Pequenos cenários integrados desde cedo, não esperar M8 para experimentar diversão.

| Marco / versão indicativa | Entrega | Critério específico de avanço |
|---|---|---|
| M0 / 0.1.0 | Inspeção segura de hardware/disco/toolchain, Git local, documentação, Core independente, smoke Game/CLI, testes e scripts | Build/test reproduzível, versões registradas, fixture determinística e round-trip, relatório de limitações; sem alterar outros projetos |
| M1 / 0.2.0 | Piloto artístico e tecnológico: duas variações de mesma estação, materiais, kit modular, câmera, UI, benchmarks | Capturas reais da engine e aprovação humana; renderer e orçamento gráfico decididos com evidências; sem arte em massa |
| M1.1 / 0.2.1 | Direção artística híbrida **Adaptive Industrial Realism (AIR)**, sistema de LOD visual 0–3, separação equipamento vs visual, MultiMesh por setor, cenários S1–S5 (25 a 2.500 equipamentos) e benchmarks progressivos | **APROVADO (`DEC-015`)** — `v0.2.1-m1.1-candidate` (`cf442f6`), `m1_human_pilot_approved = true` |
| M2 / 0.3.0 | ISC hidráulico (GGA esparso RCM `LDL^T`, Darcy-Weisbach/Churchill, Wagner PDA), tanques conservativos por eventos, bombas/curvas/afinidade, válvulas/retenção, instrumentos, multi-redes, integração AIR, UI PT-BR/EN, persistência `0.2.0-m2-experimental`, SimulationLab e benchmarks headless/integrados | Conservação de massa (`~1e-12 m³`), validação independente `Colebrook-White`, determinismo, save/load bit a bit, 56/56 testes xUnit, `verify-m2` verde; revisão humana antes do M3 |
| M3 / 0.4.0 | Editor de projeto e conexões, catálogo, layout 3D, diagramas e BOM derivados, revisão | Jogador monta rede simples, valida conexões, desfaz/refaz; todas vistas e custos consistentes |
| M4 / 0.5.0 | CLP virtual em blocos, sinais, temporizadores, manual/auto, HMI básico | Editar e testar IE-0001, falhas e bloqueios, comportamento reproduzível, sem dependência de FPS |
| M5 / 0.6.0 | Fundador, empresa, calendário, ledger, clientes, fornecedores, propostas e contratos | Ciclo comercial simplificado com caixa e obrigações reconciliados, diferentes decisões viáveis |
| M6 / 0.7.0 | Equipe, delegação básica, compra, dependências, montagem, comissionamento e aceite | Contrato completo da proposta ao recebimento; custos, prazos e instalação persistentes |
| M7 / 0.8.0 | Mundo regional, geração de necessidades, concorrentes, manutenção, persistência | Oportunidades ligadas aos ativos, empresas autônomas, save/load e simulações progressivas sem violações |
| M8 / 0.9.0 | Campanha integrada, onboarding, UI, áudio, acessibilidade, localização, saves, balanceamento | IE-0001 e contrato subsequente sem intervenção de desenvolvedor; regressão, migração e playtests |
| M9 / candidato 1.0.0 | Vertical slice polida, benchmark, feedback humano, demonstração candidata | Gates de MVP atendidos, qualidade artística e jogabilidade aprovadas; decisão comercial separada |

## Dependências e riscos
M1 pode usar mockups identificados de dados, mas não declarar simulação pronta. M2 pode usar ativos placeholder de M1. Se stack falhar, comparar alternativas com evidência e obter aprovação antes de migrar. Se hidráulica genérica for complexa demais, limitar topologias em vez de resultados falsos. Se arte estiver abaixo da meta, revisar pipeline e cena, não expandir catálogo. Se gestão parecer burocrática, simplificar interação preservando consequências. Se desempenho falhar, medir e reduzir escopo/nivel de simulação; não ocultar regressões.

## Pós-MVP (não autorizado para M0)
Primeiro avaliar tratamento de água/efluentes, depois sucroenergia; ordem sugerida, não compromisso. Evoluir elétrica, térmica, mecânica, sólidos e demais sistemas conforme necessidade; alimentos, mineração, siderurgia, energia, papel/celulose, automotivo, petroquímica. Expandir carreira, P&D, fabricação, propriedade de indústrias, aquisições, holdings, internacionalização, mods/Workshop. Steam demo, página, playtests e Early Access somente após validação e decisão do usuário. Pesquisa comercial, nome e licenças atualizadas antes da publicação.
