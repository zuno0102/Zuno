<#
.SYNOPSIS
  Ship the Super Admin website from its own branch, Zuno_Admin, to its own Vercel project.

.DESCRIPTION
  The admin is a separate project from the app: its own branch, its own deploy, its own live site.

      App   : Zuno_Dev -> main -> deploy.ps1        (servers, app website, APK)
      Admin : Zuno_Admin       -> deploy-admin.ps1  (admin website only)

    1. On Zuno_Admin with uncommitted admin-web/ changes: commits them (needs -Message).
    2. Pushes Zuno_Admin to GitHub.
    3. Deploys admin-web/ exactly as Zuno_Admin holds it - taken from the branch, not from the
       working folder - to the Vercel project zuno-admin (VERCEL_ADMIN_PROJECT to change it).

  Nothing here touches Zuno_Dev, main, the servers or the app. The servers accept the admin site
  through Cors:AdminOrigins (appsettings.json); if its address ever changes, change it there too.

  Secrets come from .env.deploy, as for deploy.ps1.

.EXAMPLE
  .\deploy-admin.ps1 -Message "Admin: show refunds on the overview"
.EXAMPLE
  .\deploy-admin.ps1     # nothing to commit: push and redeploy what Zuno_Admin holds
#>
param([string]$Message)

# Not 'Stop': Windows PowerShell turns harmless stderr warnings into errors. Exit codes are checked.
$ErrorActionPreference = 'Continue'
$Root = $PSScriptRoot
$RepoUrl = 'https://github.com/zuno0102/Zuno.git'
$AdminBranch = 'Zuno_Admin'

function Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "ERROR: $text" -ForegroundColor Red; exit 1 }
function Run($what) { if ($LASTEXITCODE -ne 0) { Fail "$what failed (exit $LASTEXITCODE)." } }

Set-Location $Root

$Settings = @{ ADMIN_SITE_URL = 'https://zuno-admin-three.vercel.app' }
$EnvFile = Join-Path $Root '.env.deploy'
if (Test-Path $EnvFile) {
    foreach ($line in Get-Content $EnvFile) {
        if ($line -match '^\s*([A-Z_]+)\s*=\s*(.*?)\s*$') { $Settings[$Matches[1]] = $Matches[2] }
    }
}

Step 'Checking repository'
if ((git remote get-url origin) -ne $RepoUrl) { Fail "origin is not $RepoUrl." }
git fetch --quiet origin; Run 'git fetch'
git rev-parse --verify --quiet $AdminBranch *> $null
if ($LASTEXITCODE -ne 0) { Fail "No $AdminBranch branch. Create it: git branch $AdminBranch origin/main" }

# ---- 1. Commit (only when working on the admin branch) ------------------------------------------
if ((git rev-parse --abbrev-ref HEAD) -eq $AdminBranch -and (git status --porcelain -- admin-web)) {
    if (-not $Message) { Fail 'admin-web/ has uncommitted changes. Pass -Message "what changed".' }
    Step "Committing admin-web/ to $AdminBranch"
    git add -- admin-web; Run 'git add'
    $msgFile = New-TemporaryFile
    [IO.File]::WriteAllText($msgFile, $Message, (New-Object Text.UTF8Encoding $false))
    git commit --quiet -F $msgFile; Run 'git commit'
    Remove-Item $msgFile
}

# ---- 2. Push --------------------------------------------------------------------------------------
git merge-base --is-ancestor "origin/$AdminBranch" $AdminBranch 2>$null
if ($LASTEXITCODE -ne 0 -and (git ls-remote --heads origin $AdminBranch)) {
    Fail "origin/$AdminBranch has commits you do not. Run: git pull --rebase origin $AdminBranch"
}
Step "Pushing $AdminBranch"
git push --quiet origin "${AdminBranch}:${AdminBranch}"; Run 'git push'

# ---- 3. Deploy admin-web/ as the branch holds it -------------------------------------------------
$commit = git rev-parse --short $AdminBranch
$work = Join-Path ([IO.Path]::GetTempPath()) "zuno-admin-$commit"
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $work | Out-Null
$archive = Join-Path $work 'admin.tar'
git archive --format=tar -o $archive $AdminBranch admin-web; Run 'git archive'
tar -xf $archive -C $work; Run 'tar'

Step "Vercel: deploying the Super Admin site from $AdminBranch ($commit)"
Push-Location (Join-Path $work 'admin-web')
try {
    $project = if ($Settings.VERCEL_ADMIN_PROJECT) { $Settings.VERCEL_ADMIN_PROJECT } else { 'zuno-admin' }
    $vercelArgs = @()
    if ($Settings.VERCEL_TOKEN) { $vercelArgs += @('--token', $Settings.VERCEL_TOKEN) }
    if ($Settings.VERCEL_SCOPE) { $vercelArgs += @('--scope', $Settings.VERCEL_SCOPE) }
    vercel link --yes --project $project @vercelArgs; Run 'vercel link'
    vercel deploy --prod --yes @vercelArgs; Run 'vercel deploy'
} finally {
    Pop-Location
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "`nAdmin site: $($Settings.ADMIN_SITE_URL)  ($AdminBranch at $commit)" -ForegroundColor Green
