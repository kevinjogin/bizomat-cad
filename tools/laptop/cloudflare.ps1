<#
.SYNOPSIS
  BIZOMAT on Cloudflare, from your own computer: the installer's public downloads, the deploys and the state.

.DESCRIPTION
  Put this file in the folder that holds the two repositories, cloned under the names it looks for:
    git clone https://github.com/kevinjogin/bizomat-cad.git CADOS
    git clone https://github.com/kevinjogin/bizomat-site.git gocore-website
    copy CADOS\tools\laptop\cloudflare.ps1 .
  Sign in to Cloudflare once: cd gocore-website; npm ci; npx wrangler login. Then:

    .\cloudflare.ps1 publish installer -File <msi>
                                       the SOLIDWORKS installer on bizomat.ai/downloads/cad/ (R2), with its SHA-256
                                       and the release record that downloads and Companion updates read
    .\cloudflare.ps1 check             what is ready: tools, the Cloudflare sign-in and plan, what exists (read only)
    .\cloudflare.ps1 status            who answers at each address now (read only)
    .\cloudflare.ps1 deploy mcp        the Worker bizomat-mcp and its container (CADOS main, Docker)
    .\cloudflare.ps1 deploy tasks      the Worker bizomat-tasks (gocore-website main)
    .\cloudflare.ps1 deploy website    the Worker bizomat (gocore-website main)
    .\cloudflare.ps1 secrets website   the website's secrets on the Worker bizomat, typed at hidden prompts

  The three deploys use the Worker names in the repositories' wrangler files. Production runs in other Workers
  (kevos-solidworks-mcp, kevos-systems, kevos-resources), which these commands neither update nor read: settle the
  names first (tools/laptop/README.md).

  A deploy sends exactly what GitHub holds on main: the folder must be on main, have no local changes and match
  GitHub. Before anything changes, the script shows what it will do and asks you to type yes; -DryRun stops there.
  Secrets are never shown or kept.

.PARAMETER DryRun
  Run every check and stop before changing anything.

.PARAMETER SkipChecks
  Deploy without the repository's own checks (the build still runs). Not recommended.

.PARAMETER ApplyMigrations
  deploy tasks only: apply waiting database migrations to bizomat-tasks-db (a Time Travel point is shown first).

.PARAMETER File
  publish installer only: the MSI to publish (BIZOMAT-CAD-Automation-<version>-x64.msi, from the GitHub release or
  installer\build.ps1).

.PARAMETER Version
  publish installer only: the version, when the file name does not carry it.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)] [ValidateSet('check', 'deploy', 'secrets', 'publish', 'status', 'help')] [string] $Command = 'help',
    [Parameter(Position = 1)] [ValidateSet('mcp', 'tasks', 'website', 'installer')] [string] $App = '',
    [string] $File = '',
    [string] $Version = '',
    [switch] $DryRun,
    [switch] $SkipChecks,
    [switch] $ApplyMigrations
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Root = $PSScriptRoot
$IsWin = ($env:OS -eq 'Windows_NT')
$Curl = if ($IsWin) { 'curl.exe' } else { 'curl' }
$NullDevice = if ($IsWin) { 'NUL' } else { '/dev/null' }

# The names on Cloudflare (gocore-website wrangler.toml and apps/work/wrangler.jsonc env bizomat; CADOS cloudflare/mcp)
$Workers = [ordered]@{ 'bizomat-mcp' = 'CAD Automation'; 'bizomat-tasks' = 'Project Management'; 'bizomat' = 'the website' }
$CadBucket = 'bizomat-mcp-data'
$TasksDb = 'bizomat-tasks-db'
$TasksBucket = 'bizomat-tasks-files'
$McpHost = 'mcp.bizomat.ai'
$DownloadsBucket = 'bizomat-downloads'
$Downloads = 'https://bizomat.ai/downloads/cad'

# ----------------------------------------------------------------------------- helpers

function Write-Title([string] $Text) { Write-Host ''; Write-Host "== $Text" -ForegroundColor Cyan }

function Stop-Here([string] $Text) {
    Write-Host ''
    Write-Host "STOP: $Text" -ForegroundColor Red
    exit 1
}

function Invoke-Step {
    # Runs a program with its output on screen; stops the script if it fails.
    param([string] $Exe, [string[]] $Arguments, [string] $In = $Root)
    Write-Host "> $Exe $($Arguments -join ' ')" -ForegroundColor DarkGray
    Push-Location -LiteralPath $In
    try { & $Exe @Arguments; $code = $LASTEXITCODE } finally { Pop-Location }
    if ($code -ne 0) { Stop-Here "$Exe $($Arguments -join ' ') failed (exit code $code)." }
}

function Get-Output {
    # A program's output as text, or $null if it fails. Its error output is not shown.
    param([string] $Exe, [string[]] $Arguments, [string] $In = $Root)
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    Push-Location -LiteralPath $In
    try { $out = & $Exe @Arguments 2>$null; $code = $LASTEXITCODE } finally { Pop-Location; $ErrorActionPreference = $saved }
    if ($code -ne 0) { return $null }
    return (($out | Out-String).Trim())
}

function Test-Exit {
    # $true when the program exits with 0.
    param([string] $Exe, [string[]] $Arguments, [string] $In = $Root)
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    Push-Location -LiteralPath $In
    try { & $Exe @Arguments 2>$null | Out-Null; $ok = ($LASTEXITCODE -eq 0) } finally { Pop-Location; $ErrorActionPreference = $saved }
    return $ok
}

function Test-Tool([string] $Name) { return [bool](Get-Command $Name -ErrorAction SilentlyContinue) }

function Assert-Tool([string] $Name, [string] $Hint) {
    if (-not (Test-Tool $Name)) { Stop-Here "$Name is not installed. $Hint" }
}

function Assert-Node {
    Assert-Tool 'node' 'Install Node.js 22 LTS (22.19 or newer) from https://nodejs.org, then open a new PowerShell window.'
    Assert-Tool 'npm' 'npm comes with Node.js: reinstall Node.js 22 LTS from https://nodejs.org.'
    $v = (Get-Output 'node' @('--version')) -replace '^v', ''
    if (-not $v -or [version]$v -lt [version]'22.19.0') { Stop-Here "Node.js $v is too old: 22.19 or newer is needed (https://nodejs.org)." }
}

function Get-Code([string] $Url) {
    # The HTTP status of one GET, without following redirects (0 when there is no answer).
    $code = Get-Output $Curl @('-s', '-o', $NullDevice, '-w', '%{http_code}', '-m', '30', '-A', 'bizomat-local', $Url)
    if ($code -match '^\d+$') { return [int]$code }
    return 0
}

function Get-Json([string] $Url) {
    try { return Invoke-RestMethod -UseBasicParsing -TimeoutSec 30 -Uri $Url -Headers @{ 'User-Agent' = 'bizomat-local' } }
    catch { return $null }
}

function Get-Prop($Obj, [string] $Name) {
    # A property of a parsed JSON object, or $null where it is missing (Set-StrictMode would stop on it).
    if ($null -eq $Obj) { return $null }
    $p = $Obj.PSObject.Properties[$Name]
    if ($p) { return $p.Value }
    return $null
}

function Get-ServedBy([string] $Url) {
    # Who answered: Cloudflare (a Worker: cf-ray), another server, or nobody.
    $h = Get-Output $Curl @('-s', '-I', '-m', '30', '-A', 'bizomat-local', $Url)
    if (-not $h) { return 'no answer' }
    if ($h -match '(?im)^cf-ray:') { return 'Cloudflare' }
    return 'another server'
}

function Get-Dns([string] $Name, [string] $Type) {
    # Public DNS answers (Google's DNS over HTTPS), or @() when there are none.
    $r = Get-Json "https://dns.google/resolve?name=$Name&type=$Type"
    if (-not $r) { return @() }
    $answers = Get-Prop $r 'Answer'
    if (-not $answers) { return @() }
    return @(@($answers) | ForEach-Object { "$(Get-Prop $_ 'data')".TrimEnd('.') })
}

function Show-Domain {
    # bizomat.ai in Cloudflare: its nameservers and records from public DNS, and the zone in the account when
    # CLOUDFLARE_API_TOKEN is set (read only; the token is never shown).
    Write-Title 'bizomat.ai'
    $ns = Get-Dns 'bizomat.ai' 'NS'
    if (@($ns | Where-Object { $_ -like '*.ns.cloudflare.com' }).Count -gt 0) { Write-Host "  ok    its nameservers are Cloudflare's ($($ns -join ', '))" -ForegroundColor Green }
    else { Write-Host "  FAIL  its nameservers are not Cloudflare's ($($ns -join ', ')): the zone must be on Cloudflare" -ForegroundColor Red }
    foreach ($n in @('bizomat.ai', 'www.bizomat.ai', $McpHost)) {
        $a = @(Get-Dns $n 'A') + @(Get-Dns $n 'AAAA')
        $what = if ($a.Count -eq 0) { 'no record yet' } else { $a -join ', ' }
        Write-Host "  dns   $($n.PadRight(15)) $what"
    }
    if ($env:CLOUDFLARE_API_TOKEN) {
        try {
            $z = Invoke-RestMethod -UseBasicParsing -TimeoutSec 30 -Uri 'https://api.cloudflare.com/client/v4/zones?name=bizomat.ai' `
                -Headers @{ Authorization = "Bearer $env:CLOUDFLARE_API_TOKEN"; 'User-Agent' = 'bizomat-local' }
            $zone = @(Get-Prop $z 'result') | Select-Object -First 1
            if ($zone) {
                $plan = Get-Prop (Get-Prop $zone 'plan') 'name'
                $account = Get-Prop (Get-Prop $zone 'account') 'name'
                Write-Host "  ok    bizomat.ai is a zone of the account '$account' (status $(Get-Prop $zone 'status'), plan $plan)" -ForegroundColor Green
            } else { Write-Host '  FAIL  bizomat.ai is not a zone this token can see: add it to the account, or use a token of the right account' -ForegroundColor Red }
        } catch { Write-Host '  note  the API token did not answer for zones (it needs Zone: Read for bizomat.ai)' -ForegroundColor Yellow }
    } else {
        Write-Host '  note  with wrangler login, confirm in the dashboard that Websites lists bizomat.ai as Active in this account.' -ForegroundColor Yellow
        Write-Host '        deploy mcp checks it too: it stops if bizomat.ai is not a zone of the signed-in account.' -ForegroundColor Yellow
    }
}

function Get-DefaultBranch([string] $Dir) {
    if (-not (Test-Exit 'git' @('remote', 'set-head', 'origin', '--auto') $Dir)) { Stop-Here "GitHub did not say which branch is $Dir's default." }
    $ref = Get-Output 'git' @('symbolic-ref', '--quiet', '--short', 'refs/remotes/origin/HEAD') $Dir
    if (-not $ref) { Stop-Here "Cannot tell the default branch of $Dir." }
    return ($ref -replace '^origin/', '')
}

function Get-DeployCommit([string] $Repo) {
    # The folder must be on the default branch, clean and equal to GitHub (one that is only behind is brought up to
    # date; one with commits GitHub does not have is refused): an old checkout once replaced the website (8 Oct 2026).
    $dir = Join-Path $Root $Repo
    if (-not (Test-Path -LiteralPath (Join-Path $dir '.git'))) { Stop-Here "$Repo is not in $Root. Clone it there: see the top of this file." }
    Invoke-Step 'git' @('fetch', '--prune', '--quiet', 'origin') $dir
    $branch = Get-DefaultBranch $dir
    $here = Get-Output 'git' @('rev-parse', '--abbrev-ref', 'HEAD') $dir
    if ($here -ne $branch) { Stop-Here "$Repo is on '$here'. Deploys come only from '$branch'. Switch with: git -C `"$dir`" switch $branch" }
    $changes = Get-Output 'git' @('status', '--porcelain') $dir
    if ($changes) { Stop-Here "$Repo has local changes, and a deploy must match GitHub exactly. Put them on GitHub through a pull request, or undo them:`n$changes" }
    $head = Get-Output 'git' @('rev-parse', 'HEAD') $dir
    $remote = Get-Output 'git' @('rev-parse', "origin/$branch") $dir
    if ($head -ne $remote) {
        if (Test-Exit 'git' @('merge-base', '--is-ancestor', 'HEAD', "origin/$branch") $dir) {
            Write-Host "Bringing $Repo up to GitHub's $branch ..."
            Invoke-Step 'git' @('merge', '--ff-only', '--quiet', "origin/$branch") $dir
            $head = $remote
        } else {
            Stop-Here "$Repo has commits that GitHub does not have. Put them on GitHub through a pull request first."
        }
    }
    $subject = Get-Output 'git' @('log', '-1', '--format=%s', 'HEAD') $dir
    $when = Get-Output 'git' @('log', '-1', '--format=%cd', '--date=format:%Y-%m-%d %H:%M', 'HEAD') $dir
    return @{ Repo = $Repo; Dir = $dir; Branch = $branch; Commit = $head; Short = $head.Substring(0, 7); Subject = $subject; When = $when }
}

function Show-Commit($C) {
    Write-Host "Will deploy $($C.Repo) $($C.Branch) at $($C.Short) ($($C.When)): $($C.Subject)" -ForegroundColor White
}

function Confirm-Step([string] $Question) {
    # $true when you type yes. -DryRun stops here.
    if ($DryRun) { Write-Host 'Dry run: every check is done; stopping before any change.' -ForegroundColor Yellow; return $false }
    Write-Host ''
    $typed = Read-Host "$Question Type yes to go ahead (anything else stops)"
    if ("$typed".Trim() -ne 'yes') { Write-Host 'Stopped. Nothing was changed.'; exit 0 }
    return $true
}

function Invoke-Checks($Checks) {
    # Each check: @{ What = '...'; Test = { $true/$false }; Info = $true when it only informs }. $true if all hard ones pass.
    $all = $true
    foreach ($c in $Checks) {
        $ok = $false
        try { $ok = [bool](& $c.Test) } catch { $ok = $false }
        $info = $c.ContainsKey('Info') -and $c.Info
        if ($ok) { Write-Host "  ok    $($c.What)" -ForegroundColor Green }
        elseif ($info) { Write-Host "  note  $($c.What): not yet" -ForegroundColor Yellow }
        else { Write-Host "  FAIL  $($c.What)" -ForegroundColor Red; $all = $false }
    }
    return $all
}

function Wait-Until([scriptblock] $Test, [int] $Seconds) {
    $end = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $end) {
        try { if (& $Test) { return $true } } catch { }
        Start-Sleep -Seconds 5
    }
    return $false
}

function Write-DeployLog([string] $What, $C, [string] $Result) {
    $who = $env:USERNAME
    if (-not $who) { $who = $env:USER }
    [pscustomobject]@{
        When = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz'); App = $What; Repository = $C.Repo; Commit = $C.Short
        Subject = $C.Subject; Result = $Result; By = $who
    } | Export-Csv -LiteralPath (Join-Path $Root 'deploy-log.csv') -Append -NoTypeInformation -Encoding UTF8
}

# ----------------------------------------------------------------------------- wrangler

function Get-Wrangler([string] $Dir) {
    # The wrangler of that folder (its package-lock.json pins it), after npm ci there.
    $w = Join-Path (Join-Path (Join-Path (Join-Path $Dir 'node_modules') 'wrangler') 'bin') 'wrangler.js'
    if (-not (Test-Path -LiteralPath $w)) { Invoke-Step 'npm' @('ci', '--no-audit', '--no-fund') $Dir }
    if (-not (Test-Path -LiteralPath $w)) { Stop-Here "wrangler is not in $Dir after npm ci." }
    return $w
}

function Get-SiteDir {
    $dir = Join-Path $Root 'gocore-website'
    if (-not (Test-Path -LiteralPath (Join-Path $dir '.git'))) { Stop-Here "gocore-website is not in $Root. Clone it there: see the top of this file." }
    return $dir
}

$AccountHint = 'If wrangler sees more than one Cloudflare account: $env:CLOUDFLARE_ACCOUNT_ID = ''<the account ID>'', then run this again.'

function Test-SignedIn {
    $site = Get-SiteDir
    $w = Get-Wrangler $site
    $who = Get-Output 'node' @($w, 'whoami') $site
    return ($who -and ($who -match 'logged in'))
}

function Assert-SignedIn {
    if (-not (Test-SignedIn)) { Stop-Here "wrangler is not signed in to Cloudflare. Run: cd `"$(Get-SiteDir)`"; npx wrangler login. $AccountHint" }
}

function Test-Worker([string] $Name) {
    $site = Get-SiteDir
    return (Test-Exit 'node' @((Get-Wrangler $site), 'deployments', 'list', '--name', $Name) $site)
}

function Test-Bucket([string] $Name) {
    $site = Get-SiteDir
    return (Test-Exit 'node' @((Get-Wrangler $site), 'r2', 'bucket', 'info', $Name) $site)
}

function Test-Database([string] $Name) {
    $site = Get-SiteDir
    return (Test-Exit 'node' @((Get-Wrangler $site), 'd1', 'info', $Name) $site)
}

# ----------------------------------------------------------------------------- check and status

function Show-Status {
    Write-Title 'Who answers now'
    Write-Host "  bizomat.ai             $(Get-ServedBy 'https://bizomat.ai/')"
    $cad = Get-Json 'https://bizomat.ai/cad/healthz'
    if ($cad) { Write-Host "  bizomat.ai/cad         $(Get-ServedBy 'https://bizomat.ai/cad/healthz'), CAD Automation $(Get-Prop $cad 'version')" }
    else { Write-Host "  bizomat.ai/cad         HTTP $(Get-Code 'https://bizomat.ai/cad/healthz')" }
    Write-Host "  bizomat.ai/tasks       HTTP $(Get-Code 'https://bizomat.ai/tasks/'), $(Get-ServedBy 'https://bizomat.ai/tasks/')"
    $w = Get-Json "https://$McpHost/__worker/health"
    if ($w) { Write-Host "  $McpHost         the Worker bizomat-mcp $(Get-Prop $w 'version')$(if (Get-Prop $w 'paused') { ', paused' })" } else { Write-Host "  $McpHost         no answer yet (deploy mcp creates it)" }
    if ($w) {
        $h = Get-Code "https://$McpHost/healthz"
        $what = if ($h -eq 200) { 'the CAD server answers' } elseif ($h -eq 503) { 'starting, or no data in R2' } else { "HTTP $h" }
        Write-Host "  $McpHost/healthz $what"
    }
}

function Invoke-Check {
    Write-Title 'Tools on this computer'
    Assert-Tool 'git' 'Install Git for Windows from https://git-scm.com/download/win, then open a new PowerShell window.'
    Assert-Node
    Write-Host '  ok    git and Node.js' -ForegroundColor Green
    if (Test-Tool 'docker') {
        if (Test-Exit 'docker' @('info')) { Write-Host '  ok    Docker is running (deploy mcp builds the CAD image with it)' -ForegroundColor Green }
        else { Write-Host '  note  Docker is installed but not running: start Docker Desktop before deploy mcp' -ForegroundColor Yellow }
    } else { Write-Host '  note  Docker is not installed (needed for deploy mcp): https://docs.docker.com/desktop/setup/install/windows-install/' -ForegroundColor Yellow }

    Write-Title 'Folders'
    foreach ($r in @('CADOS', 'gocore-website')) {
        $d = Join-Path $Root $r
        if (Test-Path -LiteralPath (Join-Path $d '.git')) { Write-Host "  ok    $r ($(Get-Output 'git' @('log', '-1', '--format=%h %s', 'HEAD') $d))" -ForegroundColor Green }
        else { Write-Host "  FAIL  $r is not in $Root (clone it there: see the top of this file)" -ForegroundColor Red }
    }

    Write-Title 'Cloudflare'
    if (-not (Test-SignedIn)) { Stop-Here "wrangler is not signed in. Run: cd `"$(Get-SiteDir)`"; npx wrangler login. $AccountHint" }
    Write-Host '  ok    wrangler is signed in' -ForegroundColor Green
    $mcpDir = Join-Path (Join-Path $Root 'CADOS') 'cloudflare\mcp'
    if (Test-Path -LiteralPath (Join-Path $mcpDir 'package.json')) {
        if (Test-Exit 'node' @((Get-Wrangler $mcpDir), 'containers', 'list') $mcpDir) { Write-Host '  ok    Containers are available on this account' -ForegroundColor Green }
        else { Write-Host '  note  Containers did not answer: they need the Workers Paid plan (dashboard: Workers & Pages > Plans)' -ForegroundColor Yellow }
    }
    foreach ($name in $Workers.Keys) {
        if (Test-Worker $name) { Write-Host "  ok    Worker $name ($($Workers[$name])) exists" -ForegroundColor Green }
        else { Write-Host "  note  Worker $name ($($Workers[$name])) not deployed yet" -ForegroundColor Yellow }
    }
    foreach ($b in @($CadBucket, $TasksBucket)) {
        if (Test-Bucket $b) { Write-Host "  ok    R2 bucket $b exists" -ForegroundColor Green } else { Write-Host "  note  R2 bucket $b not made yet (the first deploy makes it)" -ForegroundColor Yellow }
    }
    if (Test-Database $TasksDb) { Write-Host "  ok    D1 database $TasksDb exists" -ForegroundColor Green } else { Write-Host "  note  D1 database $TasksDb not made yet (deploy tasks makes it)" -ForegroundColor Yellow }
    Show-Domain
    Show-Status
}

# ----------------------------------------------------------------------------- deploys

function Deploy-Mcp {
    Write-Title 'CAD Automation on Cloudflare: the Worker bizomat-mcp and its container'
    Assert-Node
    Assert-Tool 'docker' 'Install Docker Desktop: wrangler builds the CAD image with it.'
    if (-not (Test-Exit 'docker' @('info'))) { Stop-Here 'Docker is not running: start Docker Desktop, wait until it says it is running, then run this again.' }
    Assert-SignedIn
    $c = Get-DeployCommit 'CADOS'
    $dir = Join-Path $c.Dir 'cloudflare\mcp'
    if (-not (Test-Path -LiteralPath (Join-Path $dir 'wrangler.jsonc'))) { Stop-Here 'CADOS main has no cloudflare/mcp yet.' }
    Invoke-Step 'npm' @('ci', '--no-audit', '--no-fund') $dir
    if (-not $SkipChecks) { Invoke-Step 'npm' @('run', 'check') $dir }
    $w = Get-Wrangler $dir
    $first = -not (Test-Worker 'bizomat-mcp')
    Show-Commit $c
    Write-Host 'wrangler builds the image from CADOS''s Dockerfile (several minutes the first time) and sends it to Cloudflare.'
    if ($first) {
        Write-Host "First deploy: it also creates the R2 bucket $CadBucket and the address $McpHost (a new DNS record and"
        Write-Host 'its certificate; no record that exists today changes). Until CAD''s data is in R2, every path but'
        Write-Host '/__worker/health answers 503: the server never starts without its accounts.'
    }
    if (-not (Confirm-Step 'Deploy bizomat-mcp now?')) { return }
    Invoke-Step 'node' @($w, 'deploy', '--var', "OPENSKETCH_VERSION:$($c.Short)", '--message', "$($c.Short) from $env:COMPUTERNAME") $dir

    Write-Title "Live checks ($McpHost)"
    $ok = Invoke-Checks @(
        @{ What = "https://$McpHost/__worker/health is $($c.Short) (a new address can take a few minutes)"; Test = { Wait-Until { (Get-Prop (Get-Json "https://$McpHost/__worker/health") 'version') -eq $c.Short } 600 } },
        @{ What = "https://$McpHost/healthz: the CAD server answers"; Info = $true; Test = { Wait-Until { (Get-Code "https://$McpHost/healthz") -eq 200 } 240 } }
    )
    Write-DeployLog 'mcp' $c $(if ($ok) { 'deployed' } else { 'deployed, checks failed' })
    if (-not $ok) { Stop-Here "A live check failed. The Worker's log: cd `"$dir`"; npx wrangler tail. The way back: npx wrangler rollback (there)." }
}

function Deploy-Tasks {
    Write-Title 'Project Management on Cloudflare: the Worker bizomat-tasks'
    Assert-Node
    Assert-SignedIn
    $c = Get-DeployCommit 'gocore-website'
    $dir = Join-Path $c.Dir 'apps\work'
    Invoke-Step 'npm' @('ci', '--no-audit', '--no-fund') $dir
    if ($SkipChecks) { Invoke-Step 'npm' @('run', 'build') $dir } else { Invoke-Step 'npm' @('run', 'check') $dir }
    $w = Get-Wrangler $dir
    $hasDb = Test-Database $TasksDb
    if ($hasDb) {
        $list = Get-Output 'node' @($w, 'd1', 'migrations', 'list', $TasksDb, '--remote', '--env', 'bizomat') $dir
        if ($null -eq $list) { Stop-Here "Could not read $TasksDb's migrations. $AccountHint" }
        $pending = -not ($list -match 'No migrations to apply')
        if ($pending -and -not $ApplyMigrations) { Stop-Here "$TasksDb has migrations waiting:`n$list`nRun again with -ApplyMigrations to apply them (a Time Travel point is shown first)." }
    } else {
        Write-Host "First deploy: it creates the D1 database $TasksDb, the R2 bucket $TasksBucket and a KV namespace, without"
        Write-Host 'tables or data. bizomat-tasks has no address of its own: people reach it through the website Worker.'
    }
    Show-Commit $c
    if (-not (Confirm-Step 'Deploy bizomat-tasks now?')) { return }
    if ($hasDb -and $ApplyMigrations) {
        Invoke-Step 'node' @($w, 'd1', 'time-travel', 'info', $TasksDb, '--env', 'bizomat') $dir
        Invoke-Step 'node' @($w, 'd1', 'migrations', 'apply', $TasksDb, '--remote', '--env', 'bizomat') $dir
    }
    Invoke-Step 'node' @($w, 'deploy', '--env', 'bizomat', '--message', "$($c.Short) from $env:COMPUTERNAME") $dir
    $ok = Invoke-Checks @(@{ What = 'bizomat-tasks is deployed'; Test = { Test-Worker 'bizomat-tasks' } })
    Write-DeployLog 'tasks-cloudflare' $c $(if ($ok) { 'deployed' } else { 'deployed, checks failed' })
    if (-not $ok) { Stop-Here 'The Worker is not listed after the deploy.' }
    if (-not $hasDb) { Write-Host 'Next: deploy tasks -ApplyMigrations (its tables).' }
}

function Deploy-Website {
    Write-Title 'The website on Cloudflare: the Worker bizomat'
    Assert-Node
    Assert-SignedIn
    foreach ($name in @('bizomat-mcp', 'bizomat-tasks')) {
        if (-not (Test-Worker $name)) { Stop-Here "The Worker $name is not deployed yet, and the website is bound to it: run deploy $(if ($name -eq 'bizomat-mcp') { 'mcp' } else { 'tasks' }) first." }
    }
    $c = Get-DeployCommit 'gocore-website'
    $dir = $c.Dir
    Invoke-Step 'npm' @('ci', '--no-audit', '--no-fund') $dir
    if ($SkipChecks) { Invoke-Step 'npm' @('run', 'build') $dir } else { Invoke-Step 'npm' @('run', 'verify') $dir }
    $changed = Get-Output 'git' @('status', '--porcelain') $dir
    if ($changed) { Stop-Here "The build changed files that are on GitHub, so this would not deploy what main holds:`n$changed" }
    $w = Get-Wrangler $dir
    Show-Commit $c
    if (-not (Confirm-Step 'Deploy the website Worker bizomat now?')) { return }
    $env:BIZOMAT_DEPLOY = 'website'   # scripts/deploy-guard.mjs lets this tool's deploy through, and only from origin/main
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'   # wrangler writes progress to stderr; Windows PowerShell 5.1 would stop on it
    $shown = @()
    try {
        Write-Host "> node wrangler deploy --message `"$($c.Short) from $env:COMPUTERNAME`"" -ForegroundColor DarkGray
        Push-Location -LiteralPath $dir
        try { & node $w deploy --message "$($c.Short) from $env:COMPUTERNAME" 2>&1 | ForEach-Object { "$_" } | Tee-Object -Variable shown | Out-Host; $code = $LASTEXITCODE } finally { Pop-Location }
    } finally { $ErrorActionPreference = $saved; Remove-Item Env:BIZOMAT_DEPLOY -ErrorAction SilentlyContinue }
    if ($code -ne 0) {
        if ("$shown" -match 'assigned to another worker') { Stop-Here 'Another Worker still holds the bizomat.ai routes. Remove them from it (Workers & Pages > that Worker > Settings > Domains & Routes), then run this again.' }
        Stop-Here "wrangler deploy failed (exit code $code)."
    }
    $preview = ([regex]::Match("$shown", 'https://bizomat\.[a-z0-9-]+\.workers\.dev')).Value

    Write-Title 'Live checks'
    $ok = Invoke-Checks @(
        @{ What = "the Worker answers at its workers.dev address ($preview)"; Test = { $preview -and (Wait-Until { (Get-Code "$preview/") -eq 200 } 120) } }
    )
    Write-DeployLog 'website-cloudflare' $c $(if ($ok) { 'deployed' } else { 'deployed, checks failed' })
    if (-not $ok) { Stop-Here "A live check failed. The way back: cd `"$dir`"; npx wrangler rollback." }
    Write-Host 'Next: secrets website.'
}

function Set-WebsiteSecrets {
    Write-Title 'The website''s secrets on the Worker bizomat'
    Assert-Node
    Assert-SignedIn
    if (-not (Test-Worker 'bizomat')) { Stop-Here 'The Worker bizomat is not deployed yet: run deploy website first.' }
    $site = Get-SiteDir
    $w = Get-Wrangler $site
    Write-Host 'Each value stays hidden while you type or paste it, and is sent straight to Cloudflare; it is not kept.'
    Write-Host 'Press Enter on an empty prompt to leave that secret as it is.'
    $names = [ordered]@{
        'TURNSTILE_SECRET_KEY'  = 'the contact and assessment forms (Turnstile, from the Cloudflare dashboard)'
        'STRIPE_WEBHOOK_SECRET' = 'optional: Stripe payment checks'
        'RESEND_API_KEY'        = 'optional: mail through Resend'
    }
    foreach ($name in $names.Keys) {
        $secure = Read-Host "$name ($($names[$name]))" -AsSecureString
        $value = (New-Object System.Net.NetworkCredential('', $secure)).Password.Trim()
        if (-not $value) { Write-Host "  $name left as it is"; continue }
        if ($DryRun) { $value = $null; Write-Host "  Dry run: $name not sent" -ForegroundColor Yellow; continue }
        Write-Host "> wrangler secret put $name (the value from the hidden prompt)" -ForegroundColor DarkGray
        $saved = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        Push-Location -LiteralPath $site
        try { $value | & node $w secret put $name 2>&1 | Out-Null; $code = $LASTEXITCODE } finally { Pop-Location; $value = $null; $ErrorActionPreference = $saved }
        if ($code -ne 0) { Stop-Here "wrangler secret put $name failed (exit code $code)." }
        Write-Host "  ok    $name saved" -ForegroundColor Green
    }
}

# ----------------------------------------------------------------------------- downloads

function Invoke-Wrangler([string] $Dir, [string[]] $Arguments) {
    # wrangler with its output shown; stops on failure. Runs with ErrorActionPreference Continue: wrangler writes
    # progress to stderr, which Windows PowerShell 5.1 would otherwise treat as an error.
    $w = Get-Wrangler $Dir
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    Write-Host "> wrangler $($Arguments -join ' ')" -ForegroundColor DarkGray
    Push-Location -LiteralPath $Dir
    try { & node $w @Arguments 2>&1 | ForEach-Object { "$_" } | Out-Host; $code = $LASTEXITCODE } finally { Pop-Location; $ErrorActionPreference = $saved }
    if ($code -ne 0) { Stop-Here "wrangler $($Arguments -join ' ') failed (exit code $code)." }
}

function Publish-Installer {
    Write-Title "The SOLIDWORKS installer on bizomat.ai ($Downloads/)"
    Assert-Node
    if (-not $File) { Stop-Here 'Say which file: .\cloudflare.ps1 publish installer -File <path to BIZOMAT-CAD-Automation-<version>-x64.msi>' }
    $msi = (Resolve-Path -LiteralPath $File -ErrorAction SilentlyContinue)
    if (-not $msi) { Stop-Here "No file at $File." }
    $msi = $msi.Path
    if ([IO.Path]::GetExtension($msi) -ne '.msi') { Stop-Here 'That is not an .msi file.' }
    $v = $Version
    if (-not $v) {
        $m = [regex]::Match([IO.Path]::GetFileName($msi), '-(\d+\.\d+\.\d+)-x64\.msi$')
        if ($m.Success) { $v = $m.Groups[1].Value }
    }
    if ($v -notmatch '^\d+\.\d+\.\d+$') { Stop-Here 'The version is not in the file name: add -Version <x.y.z>.' }
    $item = Get-Item -LiteralPath $msi
    if ($item.Length -lt 1MB) { Stop-Here 'The file is under 1 MB: that is not the installer.' }
    $hash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash.ToLower()
    $thumbs = @()
    if ($IsWin) {
        $sig = Get-AuthenticodeSignature -LiteralPath $msi
        if ($sig.Status -eq 'Valid') { $thumbs = @($sig.SignerCertificate.Thumbprint) }
    }
    $versioned = "BIZOMAT-CAD-Automation-$v-x64.msi"
    $names = @($versioned, 'BIZOMAT-CAD-Automation-x64.msi', 'CADOS-for-SOLIDWORKS-x64.msi')
    Write-Host "  file      $msi"
    Write-Host "  version   $v, $([math]::Round($item.Length / 1MB, 1)) MB, sha256 $hash"
    Write-Host "  signed    $(if ($thumbs.Count) { 'yes (' + $thumbs[0] + ')' } else { 'no (Companion updates need a signed installer; downloads work)' })"
    Write-Host "  goes to   $Downloads/$($names -join ', ') and their .sha256 files"
    $c = Get-DeployCommit 'CADOS'
    $dir = Join-Path $c.Dir 'cloudflare\mcp'
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('bizomat-publish-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        $release = [ordered]@{
            version = $v; msi_url = "$Downloads/$versioned"; sha256 = "sha256:$hash"; size = $item.Length
            signer_thumbprints = $thumbs; notes = "BIZOMAT CAD Automation for SOLIDWORKS $v"
            published_at = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fffZ')
        }
        $releaseFile = Join-Path $tmp 'release.json'
        [IO.File]::WriteAllText($releaseFile, ($release | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
        Write-Host ''
        Write-Host "Also: the release record, as $Downloads/release.json and as CAD Automation's bridge-release.json (in"
        Write-Host 'its data store), so its Download button and the Companions'' update check use this version from its next start.'
        if (-not (Confirm-Step 'Publish this installer now?')) { return }
        Assert-SignedIn
        $siteDir = Get-SiteDir
        if (-not (Test-Bucket $DownloadsBucket)) { Invoke-Wrangler $siteDir @('r2', 'bucket', 'create', $DownloadsBucket) }
        foreach ($n in $names) {
            Invoke-Wrangler $siteDir @('r2', 'object', 'put', "$DownloadsBucket/cad/$n", '--file', $msi, '--remote', '--content-type', 'application/x-msi')
            $sumFile = Join-Path $tmp "$n.sha256"
            [IO.File]::WriteAllText($sumFile, "$hash  $n`n", (New-Object Text.UTF8Encoding($false)))
            Invoke-Wrangler $siteDir @('r2', 'object', 'put', "$DownloadsBucket/cad/$n.sha256", '--file', $sumFile, '--remote', '--content-type', 'text/plain; charset=utf-8')
        }
        Invoke-Wrangler $siteDir @('r2', 'object', 'put', "$DownloadsBucket/cad/release.json", '--file', $releaseFile, '--remote', '--content-type', 'application/json')
        if (Test-Bucket $CadBucket) {
            Invoke-Wrangler $dir @('r2', 'object', 'put', "$CadBucket/data/bridge-release.json", '--file', $releaseFile, '--remote', '--content-type', 'application/octet-stream')
        } else { Write-Host "  note  $CadBucket does not exist yet: run this again after deploy mcp, for the Download button and updates" -ForegroundColor Yellow }

        Write-Title 'Checks (read back from R2)'
        $back = Join-Path $tmp 'back.msi'
        Invoke-Wrangler $siteDir @('r2', 'object', 'get', "$DownloadsBucket/cad/$versioned", '--file', $back, '--remote')
        $ok = Invoke-Checks @(
            @{ What = "$versioned read back whole (sha256)"; Test = { (Get-FileHash -LiteralPath $back -Algorithm SHA256).Hash.ToLower() -eq $hash } },
            @{ What = "$Downloads/$versioned answers (once the website Worker serves bizomat.ai)"; Info = $true; Test = { (Get-Code "$Downloads/$versioned") -eq 200 } }
        )
        Write-DeployLog 'installer-publish' $c $(if ($ok) { "published $v" } else { "published $v, checks failed" })
        if (-not $ok) { Stop-Here 'The copy in R2 does not match the file. Run this again.' }
        Write-Host "Published $v. CAD Automation reads the new release record at its next start (it sleeps after 30 minutes idle)."
    } finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

# ----------------------------------------------------------------------------- main

switch ($Command) {
    'check' { Invoke-Check }
    'status' { Show-Status }
    'deploy' {
        switch ($App) {
            'mcp' { Deploy-Mcp }
            'tasks' { Deploy-Tasks }
            'website' { Deploy-Website }
            default { Stop-Here 'deploy what? mcp, tasks or website (in that order the first time).' }
        }
    }
    'secrets' { if ($App -eq 'website') { Set-WebsiteSecrets } else { Stop-Here 'secrets website is the only one.' } }
    'publish' { if ($App -eq 'installer') { Publish-Installer } else { Stop-Here 'publish installer -File <msi> is the only one.' } }
    default { Get-Help -Detailed $PSCommandPath | Out-String -Width 120 | Write-Host }
}
