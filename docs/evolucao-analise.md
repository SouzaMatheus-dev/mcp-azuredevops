# Evolução 0.2.0: o que entrou e o que ficou de fora

Critérios usados para aceitar uma proposta:

1. É determinística: o servidor não depende de LLM. Interpretar e redigir fica com o cliente MCP.
2. Não duplica ferramenta existente nem algo que uma primitiva genérica já resolve.
3. Serve qualquer organização e qualquer processo; nada de campos, estados ou regras específicos de uma empresa.
4. Mantém compatibilidade: nenhuma ferramenta existente muda de nome nem perde parâmetro; respostas atuais continuam iguais quando os parâmetros novos não são usados.

## Entrou

| Item | Onde | Por quê |
|---|---|---|
| Identidade autenticada | `core_get_current_identity` | Torna explícito quem é `@Me`; base para o cockpit. |
| WIQL com detalhes | `wit_query_by_wiql` + `fields` | Tira o N+1 de "WIQL → um GET por ID"; lotes de 200, sinaliza truncamento. |
| Analytics OData | `analytics_query_odata` | Uma primitiva somente leitura cobre cycle/lead time, aging, tendências, histórico de estados, pipelines e testes, sem uma ferramenta por métrica. |
| Cockpit do dia | `get_developer_workbench` | Junta 4 consultas recorrentes em uma chamada, com resultado parcial por seção. |
| Prontidão de merge | `repo_validate_merge_readiness` | Usa as avaliações oficiais de policy; reporta bloqueios e o commit analisado. |
| Diff com requisito | `repo_get_pull_request_diff` + `includeWorkItems` | O review compara código com descrição e critérios de aceite do item vinculado. |
| Wiki segura | `dryRun` e mensagem de conflito | Mostrar o diff antes de gravar; conflito de versão explica como reconciliar, sem sobrescrever. |
| Resiliência HTTP | cliente | Retry com backoff e jitter (GET em falha transitória; 429 em qualquer método), `Retry-After` limitado a 60 s, timeout explícito, dica por status e `ActivityId`. |
| Prompt injection | instruções do servidor | Conteúdo do Azure DevOps é dado, não instrução. |
| Redação de segredos | `SecretRedactor` | Corrigido: o padrão de `token=` corrompia JSON paginado (`$skiptoken`, `continuationToken`). |

## Ficou de fora (e por quê)

| Proposta | Motivo |
|---|---|
| Ferramentas `generate_*` / `analyze_*` (resumos, release notes, análise de risco, sugestão de revisores, critérios de aceite) | Exigiriam LLM no servidor. O cliente MCP já faz isso sobre os dados que as ferramentas devolvem. |
| Suíte de débito técnico (`list/create/update_technical_debt`, score, sumário) | Cada organização modela débito de um jeito (tipo, tag, campo, área). WIQL com `fields` e OData cobrem a consulta; criação é `wit_create_work_item`. |
| Uma ferramenta por métrica (cycle time, lead time, aging, DORA, throughput, flaky tests) | Viram consultas `analytics_query_odata`; ferramentas fixas engessariam filtros e definições. DORA depende de convenções de deploy de cada time. |
| Detecção de breaking change, arquitetura e risco de PR | Heurística de linguagem/projeto; com o diff completo, o cliente faz melhor. |
| Busca semântica | Requer índice de embeddings; o Search do Azure DevOps já está exposto. |
| Releases clássicas | API legada; pipelines YAML já são cobertos. |
| Contrato de resposta global (`status/scope/data/warnings` em tudo) | Quebraria clientes que já consomem as respostas atuais. Aplicado só nas ferramentas novas e na WIQL com `fields`. |
| Telemetria, consultas salvas no servidor, cache persistente | Estado e coleta de dados no servidor, fora do escopo de um MCP local sem estado. |
| Consulta cross-project dedicada | `wit_query_by_wiql` sem `project` já é cross-project. |
| Integrações com ferramentas de observabilidade de terceiros | Fora do escopo deste servidor. |

## Divergência consciente

`AZDO_PROJECT` continua sendo o projeto padrão quando o parâmetro é omitido. É configuração explícita do usuário, não suposição do servidor; as respostas das ferramentas novas informam o `scope` usado.

## 0.3.0: relatório de sprint

`work_sprint_report` consolida em uma chamada o que antes exigia de 5 a 10 (iterações, work items, capacidade, folgas, backlog, Analytics), com cálculo determinístico. Isso torna o relatório reprodutível e barato em tokens. Não usa nomes de estado fixos: depende das categorias de estado e da configuração de backlog do time, então serve a qualquer processo. A narrativa do relatório continua com o cliente MCP.

Correção junto: `work_list_team_iterations` enviava `timeframe` em vez de `$timeframe`, e o filtro era ignorado.

## 0.3.1: planejado da sprint

`planned`, `plannedDone` e `plannedCompletionPercent` passam a usar os requisitos do primeiro dia, inclusive os que saíram da sprint depois. Mover uma história incompleta para outra sprint deixa de melhorar o percentual. `total`, `done` e `completionPercent` continuam descrevendo o escopo atual.

## Backlog

- `analytics_query_odata` com modelos de consulta prontos (cycle time por tipo, aging do WIP), se o uso real mostrar repetição.
- `repo_validate_merge_readiness` checando status checks externos (`statuses`) além das policies.
- Paginação por `continuationToken` nas listagens de PRs e builds do cockpit.
