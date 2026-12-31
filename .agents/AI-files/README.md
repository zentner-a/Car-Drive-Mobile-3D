# Worker harness

The manager coordinates work and may use the Codex worker profiles or this OpenCode runner. Supply a brief with goal, allowed files, definition of done, and checks; forbid expanding scope. Assign review to a new independent strong-worker session with primary evidence. Workers cannot delegate or accept their own work. Parallel assignments must have disjoint file scopes.

Run from PowerShell 7 or later:

```powershell
& '.agents/AI-files/worker.ps1' -Role terra -ProjectDir (Get-Location).Path -TaskFile 'G:\Files\AI Directory\Codex\worker-runtime\brief.txt'
& '.agents/AI-files/worker.ps1' -Role strong -Mode review -ProjectDir (Get-Location).Path -Task 'Goal: review ...; allowed files: read only ...; done: findings with evidence; checks: ...'
```

Use `-Task` or `-TaskFile`, and optionally `-Session` for continuation (not review). `strongRole` in workers.json selects `astra` or `sol`; change this one value to switch OpenCode's strong slot. Codex manager must use that same value when selecting the Codex profile. Exact provider/model IDs are checked against `opencode models` before launch; listing alone does not establish entitlement. After the run the runner exports the session and checks the final assistant's provider, model and profile before returning events; a failure is reported rather than claiming success. There is no fallback. Continue only a session previously created with the same role and model; OpenCode session state is backend-controlled.

Add `-DryRun` to resolve role, model, executable and paths without starting OpenCode or making a model request. Remove it for a real, billable smoke task, with a complete brief and a minimal response. The worker `task` permission denies delegation; analysis, review and report also deny edit and bash. Analysis, verification, review and report require the strong role. Use `-Mode verify` for checks that require shell; edit is denied and the brief must restrict shell to the specified checks, with evidence and temporary files on G. Shell can still alter project files, so this restriction is instructional. These controls and the instruction-only Codex manager policy are not a sandbox. The manager must retain its delegation tools.

Runtime and isolated XDG configuration, data, state, cache and temp directories are under `G:\Files\AI Directory\Codex\worker-runtime`. The runner reads the existing OpenCode OpenAI OAuth access credential afresh and supplies only the unexpired access credential and account metadata to each child process through its environment. It does not copy refresh credentials, write auth to the repository, or refresh expired login; renew login through OpenCode when needed. Child processes and any shell commands they launch can inherit this access credential, so run only trusted tasks and do not print environment variables. The local model catalog is read in place without downloading it; catalog availability does not guarantee entitlement or successful execution. Only OpenAI OAuth is supported. `--pure` disables external plugins. Permission rules and briefs do not form a security sandbox.
