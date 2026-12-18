# Ferramentas (96)

Catálogo com contexto de uso para o modelo: [README da raiz](../README.md).

Nomes MCP (o cliente prefixa o servidor, ex.: `mcp_azureDevOps_core_list_projects`).

Escrita ligada por padrão. `AZDO_ENABLE_WRITES=false` deixa o servidor somente leitura.

## Advanced Security (2)

`advsec_get_alerts`, `advsec_get_alert_details` — Azure DevOps Services.

## Core (3)

`core_list_projects`, `core_list_project_teams`, `core_get_identity_ids`

## Pipelines (14)

Leitura: `pipelines_get_builds`, `pipelines_get_build_status`, `pipelines_get_build_log`, `pipelines_get_build_log_by_id`, `pipelines_get_build_changes`, `pipelines_get_build_definitions`, `pipelines_get_build_definition_revisions`, `pipelines_get_run`, `pipelines_list_runs`, `pipelines_list_artifacts`, `pipelines_download_artifact`

Escrita: `pipelines_create_pipeline`, `pipelines_run_pipeline`, `pipelines_update_build_stage`

## Repos (26)

Leitura: `repo_list_repos_by_project`, `repo_get_repo_by_name_or_id`, `repo_list_branches_by_repo`, `repo_list_my_branches_by_repo`, `repo_get_branch_by_name`, `repo_search_commits`, `repo_list_pull_requests_by_repo_or_project`, `repo_list_pull_requests_by_commits`, `repo_get_pull_request_by_id`, `repo_get_pull_request_changes`, `repo_get_file_content`, `repo_list_directory`, `repo_list_pull_request_threads`, `repo_list_pull_request_thread_comments`, `repo_list_my_pull_requests`, `repo_list_pull_request_policies`

Escrita: `repo_create_branch`, `repo_create_pull_request`, `repo_update_pull_request`, `repo_update_pull_request_reviewers`, `repo_vote_pull_request`, `repo_create_pull_request_thread`, `repo_update_pull_request_thread`, `repo_reply_to_comment`, `repo_commit_file`, `repo_complete_pull_request`

## Search (3)

`search_code`, `search_wiki`, `search_workitem` — Search precisa estar habilitado no Server.

## Test Plans (9)

Leitura: `testplan_list_test_plans`, `testplan_list_test_suites`, `testplan_list_test_cases`, `testplan_show_test_results_from_build_id`

Escrita: `testplan_create_test_plan`, `testplan_create_test_suite`, `testplan_add_test_cases_to_suite`, `testplan_create_test_case`, `testplan_update_test_case_steps`

## Wiki (6)

Leitura: `wiki_list_wikis`, `wiki_get_wiki`, `wiki_list_pages`, `wiki_get_page`, `wiki_get_page_content`

Escrita: `wiki_create_or_update_page`

## Work Items (24)

Leitura: `wit_get_work_item`, `wit_get_work_items_batch_by_ids`, `wit_get_work_item_type`, `wit_get_work_item_attachment`, `wit_list_work_item_comments`, `wit_list_work_item_revisions`, `wit_my_work_items`, `wit_get_work_items_for_iteration`, `wit_list_backlogs`, `wit_list_backlog_work_items`, `wit_get_query`, `wit_get_query_results_by_id`, `wit_query_by_wiql`

Escrita: `wit_create_work_item`, `wit_update_work_item`, `wit_update_work_items_batch`, `wit_add_child_work_items`, `wit_work_items_link`, `wit_work_item_unlink`, `wit_add_artifact_link`, `wit_link_work_item_to_pull_request`, `wit_add_work_item_comment`, `wit_update_work_item_comment`, `wit_upload_attachment`

## Fluxo (1)

`start_work` — cria work item + branch + PR e liga o work item ao PR.

## Work (8)

Leitura: `work_list_iterations`, `work_list_team_iterations`, `work_get_team_settings`, `work_get_team_capacity`, `work_get_iteration_capacities`

Escrita: `work_create_iterations`, `work_assign_iterations`, `work_update_team_capacity`
