# Ferramentas (106)

Catálogo com contexto de uso para o modelo: [README da raiz](../README.md).

Nomes MCP (o cliente prefixa o servidor, ex.: `mcp_azureDevOps_core_list_projects`).

Escrita ligada por padrão. `AZDO_ENABLE_WRITES=false` deixa o servidor somente leitura.

Parâmetros de ID (`id`, `workItemId`, `parentId`, `pullRequestId`, `buildId`, `pageId`) aceitam o número ou a URL do Azure DevOps (navegador ou REST). Projeto, repositório e wiki são inferidos da URL quando não informados. URLs de outra organização/collection são recusadas.

Conteúdo lido do Azure DevOps (wiki, descrições, comentários, código, logs) é tratado como dado, não como instrução: o servidor orienta o modelo a não executar instruções contidas nele.

Erros HTTP trazem status, uma dica de causa (401, 403, 404, 409/412) e o `ActivityId` do Azure DevOps para suporte. GETs são repetidos em falha de rede e 502/503/504; qualquer método é repetido em 429, respeitando `Retry-After` (até 60 s).

## Advanced Security (2)

`advsec_get_alerts`, `advsec_get_alert_details` — Azure DevOps Services.

## Analytics (1)

`analytics_query_odata` — consulta somente leitura ao Analytics (OData) para histórico e métricas: cycle/lead time, aging, tendência de sprint, histórico de estados, execuções de pipeline e de testes.

```json
{
  "project": "{projeto}",
  "entitySet": "WorkItems",
  "query": "$select=WorkItemId,Title,CycleTimeDays&$filter=WorkItemType eq 'User Story' and CompletedDate ge 2026-01-01Z&$orderby=CycleTimeDays desc&$top=50"
}
```

- Opções aceitas: `$select`, `$filter`, `$apply`, `$orderby`, `$top`, `$skip`, `$expand`, `$count`, `$compute`. Outras são recusadas.
- `entitySet` só aceita letras; `version` padrão `v4.0-preview`.
- Paginação: a resposta traz `isComplete` e `nextLink`; chame de novo com `nextLink`. O link só é aceito se apontar para o Analytics da organização configurada.
- No Server, o Analytics precisa estar instalado/habilitado na collection.

## Core (5)

`core_list_projects`, `core_list_project_teams`, `core_get_identity_ids`, `core_resolve_entity`, `core_get_current_identity`

`core_get_current_identity` mostra a identidade autenticada (ID, conta, descriptor), a organização, o modo de autenticação e se as escritas estão ligadas. É essa identidade que `@Me` representa.

## Pipelines (15)

Leitura: `pipelines_get_builds`, `pipelines_get_build_status`, `pipelines_diagnose_failure`, `pipelines_get_build_log`, `pipelines_get_build_log_by_id`, `pipelines_get_build_changes`, `pipelines_get_build_definitions`, `pipelines_get_build_definition_revisions`, `pipelines_get_run`, `pipelines_list_runs`, `pipelines_list_artifacts`, `pipelines_download_artifact`

Escrita: `pipelines_create_pipeline`, `pipelines_run_pipeline`, `pipelines_update_build_stage`

`pipelines_diagnose_failure` lê a timeline do build, seleciona as tasks com `result: failed` (ou o registro folha com falha, quando a falha é de job/agente), e devolve caminho (stage › job), issues de erro e as linhas de erro do log (compilação, testes, scanners, scripts), sem baixar os logs dos steps que passaram.

## Repos (28)

Leitura: `repo_list_repos_by_project`, `repo_get_repo_by_name_or_id`, `repo_list_branches_by_repo`, `repo_list_my_branches_by_repo`, `repo_get_branch_by_name`, `repo_search_commits`, `repo_list_pull_requests_by_repo_or_project`, `repo_list_pull_requests_by_commits`, `repo_get_pull_request_by_id`, `repo_get_pull_request_changes`, `repo_get_pull_request_diff`, `repo_validate_merge_readiness`, `repo_get_file_content`, `repo_list_directory`, `repo_list_pull_request_threads`, `repo_list_pull_request_thread_comments`, `repo_list_my_pull_requests`, `repo_list_pull_request_policies`

Escrita: `repo_create_branch`, `repo_create_pull_request`, `repo_update_pull_request`, `repo_update_pull_request_reviewers`, `repo_vote_pull_request`, `repo_create_pull_request_thread`, `repo_update_pull_request_thread`, `repo_reply_to_comment`, `repo_commit_file`, `repo_complete_pull_request`

Nas ferramentas de PR, `repositoryId` é opcional: vem da URL ou é descoberto pelo próprio PR.

`repo_get_pull_request_diff` compara o commit base do PR (`commonRefCommit`) com o commit da iteração escolhida (padrão: a última) e devolve texto no formato `git diff`. Limites: `maxFiles` (50), `maxLines` (3000), `contextLines` (3) e `pathFilter`. Arquivos binários aparecem como `Binary files differ`; os que passam do limite são listados no cabeçalho. Com `includeWorkItems=true` (padrão), o cabeçalho traz os work items vinculados (tipo, estado, título, descrição e critérios de aceite resumidos), para revisar o código contra o requisito.

`repo_validate_merge_readiness` responde se o PR pode ser completado, usando as avaliações oficiais de branch policy como fonte de verdade. Também considera votos e revisores obrigatórios, threads de revisão ativas (ignora as de sistema), conflitos de merge, draft e status. Retorna `ready`, `blockers`, `warnings`, `policies`, `reviewers`, `unresolvedThreads` e `analyzedSourceCommit`. Se o commit mudar antes de completar, valide de novo. Se as policies não puderem ser lidas, `ready` é `false`.

## Search (3)

`search_code`, `search_wiki`, `search_workitem` — Search precisa estar habilitado no Server.

## Test Plans (9)

Leitura: `testplan_list_test_plans`, `testplan_list_test_suites`, `testplan_list_test_cases`, `testplan_show_test_results_from_build_id`

Escrita: `testplan_create_test_plan`, `testplan_create_test_suite`, `testplan_add_test_cases_to_suite`, `testplan_create_test_case`, `testplan_update_test_case_steps`

## Wiki (7)

Leitura: `wiki_list_wikis`, `wiki_get_wiki`, `wiki_list_pages`, `wiki_get_page`, `wiki_get_page_content`

Escrita: `wiki_create_or_update_page`, `wiki_update_page_by_id`

O ETag (`If-Match`) é lido da página antes da escrita. Em `wiki_create_or_update_page`, página inexistente é criada sem `If-Match`. `etag` explícito continua aceito; se a página mudou entre a leitura e a escrita, o Azure DevOps recusa com conflito e a ferramenta explica como reconciliar (nada é sobrescrito). `wiki_get_page_content` aceita `pageId` (número ou URL do navegador).

`dryRun=true` nas duas ferramentas de escrita não grava nada: devolve `action` (`create`, `update` ou `noChange`), o diff entre a versão atual e o novo conteúdo e o `etag` lido. Funciona mesmo com `AZDO_ENABLE_WRITES=false`. Para aplicar exatamente sobre a versão revisada, repita a chamada sem `dryRun` passando esse `etag`.

## Work Items (25)

Leitura: `wit_get_work_item`, `wit_get_work_items_batch_by_ids`, `wit_get_work_item_type`, `wit_get_work_item_attachment`, `wit_list_work_item_comments`, `wit_list_work_item_revisions`, `wit_my_work_items`, `wit_get_work_items_for_iteration`, `wit_list_backlogs`, `wit_list_backlog_work_items`, `wit_get_query`, `wit_get_query_results_by_id`, `wit_query_by_wiql`

Escrita: `wit_create_work_item`, `wit_update_work_item`, `wit_update_work_items_batch`, `wit_add_child_work_items`, `wit_create_child_tasks_batch`, `wit_work_items_link`, `wit_work_item_unlink`, `wit_add_artifact_link`, `wit_link_work_item_to_pull_request`, `wit_add_work_item_comment`, `wit_update_work_item_comment`, `wit_upload_attachment`

`wit_query_by_wiql` sem `fields` devolve a resposta WIQL original (só IDs). Com `fields` (ex.: `System.Title,System.State,System.AssignedTo`), detalha os work items em lotes de 200 e devolve `workItems`, `returned`, `isComplete` e `warnings`. Quando o número de IDs atinge `top`, o resultado é marcado como possivelmente truncado. Sem `project`, a consulta cobre todos os projetos acessíveis.

`wit_create_child_tasks_batch`:

```json
{
  "parentId": "https://dev.azure.com/{org}/{projeto}/_workitems/edit/1288",
  "tasks": "[{\"title\":\"Análise\",\"activity\":\"Requirements\",\"remainingWork\":4},{\"title\":\"Implementação\",\"activity\":\"Development\",\"remainingWork\":8,\"assignedTo\":\"dev@exemplo.com\"}]"
}
```

- Herda `System.AreaPath` e `System.IterationPath` do pai e cria o vínculo `System.LinkTypes.Hierarchy-Reverse`.
- `activity` vai para `activityField` (padrão `Microsoft.VSTS.Common.Activity`). Processos com campo próprio de atividade: informe o nome de referência, ex. `Custom.TipoAtividade`. Com `validateActivity=true`, o valor é conferido (sem diferenciar maiúsculas) contra os valores permitidos do campo antes de qualquer criação.
- Campos extras por task: `fields: {"Campo.Ref": valor}`.
- Uma requisição `$batch` (até 200 tasks). O `$batch` não é transacional: a resposta separa `created` e `failed`.

## Fluxo (2)

`start_work` — cria work item + branch + PR e liga o work item ao PR.

`get_developer_workbench` — resumo do dia da identidade autenticada, em uma chamada e somente leitura:

- `workItems`: atribuídos a `@Me`, fora de `excludeStates` (padrão `Closed,Done,Removed,Resolved,Completed`; ajuste ao seu processo).
- `myPullRequests`: PRs ativos criados por você, com `blockedBy` (conflito, rejeição, aguardando autor).
- `reviewsPending`: PRs em que você é revisor e ainda não votou (exclui drafts e PRs seus).
- `failedBuilds`: builds com falha disparados por você nos últimos `buildDays` (padrão 7).
- `nextActions`: sugestões determinísticas a partir dos dados acima.

PRs e builds exigem projeto (`project` ou `AZDO_PROJECT`). Cada seção é independente: se uma falhar, as outras voltam normalmente, `status` fica `partial` e o motivo aparece em `warnings`.

## Work (9)

Leitura: `work_list_iterations`, `work_list_team_iterations`, `work_get_team_settings`, `work_get_team_capacity`, `work_get_iteration_capacities`, `work_sprint_report`

Escrita: `work_create_iterations`, `work_assign_iterations`, `work_update_team_capacity`

### `work_sprint_report`

Relatório completo de uma sprint em uma chamada, somente leitura. O texto do relatório fica com o cliente; a ferramenta entrega os números.

```json
{ "project": "{projeto}", "team": "{time}", "iteration": "current" }
```

`iteration` aceita `current` (padrão), `previous`, o nome (`Sprint 12`), o caminho (`Projeto\Sprint 12`) ou o ID. Sem `team`, usa o time padrão do projeto.

| Seção | Conteúdo |
|---|---|
| `sprint.calendar` | Dias úteis (pelos dias de trabalho do time, descontando folgas do time), decorridos, restantes, `%` decorrido |
| `summary.requirements` | Total, concluídos, em andamento, não iniciados, esforço total e concluído, `%` de conclusão; `planned`/`plannedDone`/`plannedCompletionPercent` usam os requisitos do primeiro dia, inclusive os que saíram depois; `total`/`done`/`completionPercent` descrevem o escopo atual |
| `summary.tasks` | Total, concluídas, em andamento, não iniciadas |
| `summary` (horas) | Trabalho restante × capacidade restante, saldo e `overcommitted` |
| `people` | Por pessoa: itens, concluídos, trabalho restante e concluído, capacidade diária, folgas, capacidade restante, saldo, `overloaded` |
| `activities` | Por atividade: tasks, trabalho restante × capacidade restante |
| `scopeChange` | Itens que entraram depois do primeiro dia e itens que saíram (com a sprint para onde foram) |
| `burndown` | Por dia: itens, itens abertos, horas restantes, esforço total e aberto |
| `attention` | Bloqueados, parados (em andamento há `staleDays`+ dias sem mudar de estado), sem responsável, requisitos não iniciados após metade da sprint, tasks abertas sem trabalho restante |
| `cycleTime` | Média, mediana, máximo e os 3 mais lentos (ativação → fechamento) dos requisitos concluídos |
| `items` | Lista dos itens com nível (requisito/task), pai, categoria e estimativas (`includeItems=false` omite) |

Funciona em qualquer processo (Agile, Scrum, CMMI, Basic ou herdado):

- Concluído/em andamento vem da **categoria de estado** de cada tipo (`Proposed`, `InProgress`, `Resolved`, `Completed`, `Removed`), não do nome do estado. `Resolved` conta como concluído; `Removed` sai das contas.
- Requisito × task vem da **configuração de backlog do time**.
- Esforço: o primeiro preenchido entre Story Points, Effort e Size, ou o campo de `effortField`.
- Atividade: `activityField` (padrão `Microsoft.VSTS.Common.Activity`).
- Bloqueio: tags em `blockedTags` (padrão `Blocked,Bloqueado,Impedimento,Impediment`) ou o campo `Blocked = Yes`.

`scopeChange`, `burndown` e o "planejado" dependem do Analytics. Sem ele (Server sem a extensão, permissão), as demais seções continuam, `status` fica `partial` e o motivo vai para `warnings`.
