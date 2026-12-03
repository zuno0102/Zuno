<#
.SYNOPSIS
  Builds the Android App Bundle (.aab) that Google Play takes, against the live APIs.

.DESCRIPTION
  The same settings deploy.ps1 uses for the APK: the live API addresses, overridable from
  .env.deploy, and the FIREBASE_* values from .env.deploy passed as --dart-define. Signed with the
  release key in android/key.properties (both gitignored). Uploads nothing: the .aab is uploaded to
  Play Console by hand, or by a later release step.

.EXAMPLE
  .\mobile\tools\build-play-bundle.ps1
#>
$ErrorActionPreference = 'Stop'
$Root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$Mobile = Join-Path $Root 'mobile'

$Settings = @{
    API_BASE_URL             = 'https://zuno-api-qon8.onrender.com'
    RENT_API_BASE_URL        = 'https://zuno-rent-api.onrender.com'
    MARKETPLACE_API_BASE_URL = 'https://zuno-marketplace-api.onrender.com'
}
$EnvFile = Join-Path $Root '.env.deploy'
if (Test-Path $EnvFile) {
    foreach ($line in Get-Content $EnvFile) {
        if ($line -match '^\s*([A-Z_]+)\s*=\s*(.*?)\s*$') { $Settings[$Matches[1]] = $Matches[2] }
    }
}

# A bundle signed with the debug key is refused by Play; stop before a 10-minute build that would be.
if (-not (Test-Path (Join-Path $Mobile 'android\key.properties'))) {
    throw 'android/key.properties is missing: the bundle would not be signed with the release key.'
}

$defines = @(
    "--dart-define=API_BASE_URL=$($Settings.API_BASE_URL)",
    "--dart-define=RENT_API_BASE_URL=$($Settings.RENT_API_BASE_URL)",
    "--dart-define=MARKETPLACE_API_BASE_URL=$($Settings.MARKETPLACE_API_BASE_URL)",
    # The Play Store build sells plans and fees through Google Play Billing, as Play requires.
    # The APK shared by link (deploy.ps1) leaves this off and keeps Razorpay in the business panel.
    "--dart-define=STORE_BILLING=true"
) + @($Settings.Keys | Where-Object { $_ -like 'FIREBASE_*' -and $Settings[$_] } | Sort-Object |
    ForEach-Object { "--dart-define=$_=$($Settings[$_])" })

Push-Location $Mobile
# Flutter prints warnings (a plugin's Kotlin setup, for one) on stderr, which Windows PowerShell
# turns into errors under 'Stop'. The exit code is what says whether the build worked.
$ErrorActionPreference = 'Continue'
try {
    flutter build appbundle --release @defines 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "flutter build appbundle failed (exit $LASTEXITCODE)." }
}
finally {
    Pop-Location
    $ErrorActionPreference = 'Stop'
}

$bundle = Join-Path $Mobile 'build\app\outputs\bundle\release\app-release.aab'
$size = [math]::Round((Get-Item $bundle).Length / 1MB, 1)
Write-Host "Built $bundle ($size MB). Upload it in Play Console > Test and release." -ForegroundColor Green
