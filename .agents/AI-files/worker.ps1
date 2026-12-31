param(
    [Parameter(Mandatory)][ValidateSet('luna','terra','strong','astra','sol')][string]$Role,
    [Parameter(Mandatory)][string]$ProjectDir,
    [string]$Task,
    [string]$TaskFile,
    [ValidateSet('implement','analysis','verify','review','report')][string]$Mode = 'implement',
    [string]$Session,
    [switch]$DryRun,
    [string]$OpenCode = 'C:\Users\vasya\AppData\Roaming\npm\node_modules\.opencode-ai-KvyXp6N6\node_modules\opencode-windows-x64\bin\opencode.exe'
)
$ErrorActionPreference = 'Stop'
if ([bool]$Task -eq [bool]$TaskFile) { throw 'Provide exactly one of -Task and -TaskFile.' }
if ($TaskFile) { $Task = Get-Content -LiteralPath $TaskFile -Raw }
if ([string]::IsNullOrWhiteSpace($Task)) { throw 'Task brief is empty.' }
if (!(Test-Path -LiteralPath $ProjectDir -PathType Container)) { throw 'Project directory does not exist.' }
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'workers.json') -Raw | ConvertFrom-Json
if ($config.strongRole -notin @('astra','sol')) { throw 'strongRole must be astra or sol.' }
if ($Role -eq 'strong') { $Role = $config.strongRole }
if ($Mode -in @('analysis','verify','review','report') -and $Role -ne $config.strongRole) { throw 'Analysis, verification, review and report require the configured strong worker.' }
if ($Mode -eq 'review' -and $Session) { throw 'Review requires a fresh independent session.' }
$profile = if ($Mode -in @('analysis','review','report')) { 'worker-review' } elseif ($Mode -eq 'verify') { 'worker-verify' } else { 'worker' }
if (!(Test-Path -LiteralPath (Join-Path $ProjectDir ".opencode\agents\$profile.md") -PathType Leaf)) { throw "The required project agent profile $profile is missing; worker was not launched." }
$model = $config.models.$Role
if ($model -notmatch '^[^/\s]+/[^/\s]+$') { throw "Invalid or missing exact provider/model for $Role." }
$runtime = 'G:\Files\AI Directory\Codex\worker-runtime'
if ($DryRun) {
    [pscustomobject]@{ Role=$Role; Mode=$Mode; Model=$model; ProjectDir=$ProjectDir; Runtime=$runtime; Executable=$OpenCode; Session=$Session } | ConvertTo-Json
    return
}
foreach ($name in @('tmp','data','cache','state','config','runtime','home','appdata','localappdata')) { New-Item -ItemType Directory -Force -Path (Join-Path $runtime $name) | Out-Null }
$sourceHome = $env:USERPROFILE
$authPath = Join-Path $sourceHome '.local\share\opencode\auth.json'
$catalogPath = Join-Path $sourceHome '.cache\opencode\models.json'
$provider = $model.Split('/')[0]
if ($provider -ne 'openai') { throw 'Only the explicitly configured OpenAI OAuth provider is supported.' }
if (!(Test-Path -LiteralPath $authPath) -or !(Test-Path -LiteralPath $catalogPath)) { throw 'OpenCode OAuth or model catalog is missing; worker was not launched.' }
$auth = (Get-Content -LiteralPath $authPath -Raw | ConvertFrom-Json).openai
$nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
if ($auth.type -ne 'oauth' -or !$auth.access -or $auth.expires -le ($nowMs + 300000)) { throw 'OpenCode OAuth access is missing or expiring; authenticate before running. No refresh is attempted.' }
$authContent = @{ openai = @{ type='oauth'; access=$auth.access; accountId=$auth.accountId; expires=$auth.expires; refresh='' } } | ConvertTo-Json -Compress
$childEnv = @{
    TEMP=(Join-Path $runtime 'tmp'); TMP=(Join-Path $runtime 'tmp'); TMPDIR=(Join-Path $runtime 'tmp')
    XDG_DATA_HOME=(Join-Path $runtime 'data'); XDG_CACHE_HOME=(Join-Path $runtime 'cache')
    XDG_STATE_HOME=(Join-Path $runtime 'state'); XDG_CONFIG_HOME=(Join-Path $runtime 'config'); XDG_RUNTIME_DIR=(Join-Path $runtime 'runtime')
    HOME=(Join-Path $runtime 'home'); USERPROFILE=(Join-Path $runtime 'home'); OPENCODE_TEST_HOME=(Join-Path $runtime 'home')
    APPDATA=(Join-Path $runtime 'appdata'); LOCALAPPDATA=(Join-Path $runtime 'localappdata')
    OPENCODE_MODELS_PATH=$catalogPath; OPENCODE_DISABLE_MODELS_FETCH='1'; OPENCODE_DISABLE_AUTOUPDATE='1'
    OPENCODE_DISABLE_EXTERNAL_SKILLS='1'; OPENCODE_DISABLE_CLAUDE_CODE='1'; OPENCODE_DISABLE_SHARE='1'
    OPENCODE_AUTH_CONTENT=$authContent
    OPENCODE_CONFIG_CONTENT=(@{ enabled_providers=@('openai'); share='disabled'; snapshot=$false; agent=@{ title=@{disable=$true}; summary=@{disable=$true} }; small_model=$model } | ConvertTo-Json -Compress -Depth 10)
}
function Invoke-IsolatedOpenCode([string[]]$Arguments) {
    $start = [System.Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $OpenCode; $start.WorkingDirectory = $ProjectDir
    $start.UseShellExecute = $false; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [System.Text.Encoding]::UTF8; $start.StandardErrorEncoding = [System.Text.Encoding]::UTF8
    foreach ($arg in $Arguments) { [void]$start.ArgumentList.Add($arg) }
    foreach ($key in @($start.Environment.Keys)) { if ($key -match '^(OPENCODE_|OPENAI_|XDG_)') { [void]$start.Environment.Remove($key) } }
    foreach ($key in $childEnv.Keys) { $start.Environment[$key] = $childEnv[$key] }
    $process = [System.Diagnostics.Process]::Start($start)
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    return @{ ExitCode=$process.ExitCode; Stdout=$stdout.GetAwaiter().GetResult(); Stderr=$stderr.GetAwaiter().GetResult() }
}
$listing = Invoke-IsolatedOpenCode -Arguments @('models',$provider,'--pure')
if ($listing.ExitCode -ne 0) { throw 'OpenCode model listing failed; worker was not launched.' }
$available = $listing.Stdout -split "`r?`n"
if ($available -cnotcontains $model) { throw "Exact model $model is not listed; worker was not launched. No fallback." }
$brief = @"
Role: $Role. Mode: $Mode. Requested exact model: $model.
Follow project AGENTS.md and the task scope. Do not delegate or accept your own implementation.
The brief must specify goal, allowed files, definition of done, and checks. If missing, stop and report the missing information; do not broaden scope.
Report changed files, checks actually performed, checks not performed, and blockers separately.

$Task
"@
$arguments = @('run','--pure','--title','Worker task','--model',$model,'--agent',$profile,'--dir',$ProjectDir,'--format','json')
if ($Session) { $arguments += @('--session',$Session) }
$arguments += $brief
$run = Invoke-IsolatedOpenCode -Arguments $arguments
$events = @($run.Stdout -split "`r?`n" | Where-Object { $_ } | ForEach-Object { try { $_ | ConvertFrom-Json } catch { throw 'OpenCode returned invalid JSON events.' } })
if ($run.ExitCode -ne 0 -or @($events | Where-Object { $_.type -eq 'error' }).Count -gt 0 -or @($events | Where-Object { $_.type -eq 'text' }).Count -eq 0) { throw 'OpenCode worker failed or returned no text; no successful result is claimed.' }
$sessionId = @($events | Where-Object { $_.sessionID } | Select-Object -ExpandProperty sessionID)[-1]
if (!$sessionId) { throw 'OpenCode did not provide a session ID; model identity cannot be verified.' }
$export = Invoke-IsolatedOpenCode -Arguments @('export',$sessionId,'--pure')
if ($export.ExitCode -ne 0) { throw 'Session export failed; model identity cannot be verified.' }
$data = $export.Stdout | ConvertFrom-Json -Depth 100
$last = @($data.messages | Where-Object { $_.info.role -eq 'assistant' } | Select-Object -ExpandProperty info)[-1]
if (!$last -or "$($last.providerID)/$($last.modelID)" -cne $model -or $last.agent -cne $profile -or $last.finish -cne 'stop') { throw 'Session metadata does not confirm the requested model, agent and successful finish; result rejected.' }
$run.Stdout
