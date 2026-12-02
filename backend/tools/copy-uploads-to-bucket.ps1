<#
.SYNOPSIS
  Copies uploads already on a disk into the S3-compatible bucket, keeping their keys, so the
  /uploads/... addresses stored in the database keep working once FileStorage:Provider is S3.

.DESCRIPTION
  A dry run by default: it lists what would be copied and copies nothing. Add -Apply to copy.

  Uses the AWS CLI (https://aws.amazon.com/cli/), which talks to Cloudflare R2, Backblaze B2 and MinIO
  as well as AWS. The bucket's keys are read from the environment, never from this script:
    $env:AWS_ACCESS_KEY_ID = '...'; $env:AWS_SECRET_ACCESS_KEY = '...'

  Run it once per folder: each service's public uploads (wwwroot/uploads) to the public bucket, and the
  Service API's private documents (private-uploads) to the private bucket. Use the same -KeyPrefix as
  the service's FileStorage:S3:KeyPrefix.

  It can only copy files that still exist. Uploads on Render's free disk are lost on every deploy or
  restart; whatever is already gone there has to be uploaded again by its owner.

.EXAMPLE
  # What would be copied from the Rent API's uploads (nothing is copied):
  .\copy-uploads-to-bucket.ps1 -Source ..\Zuno_rent\src\Zuno.Rent.Api\wwwroot\uploads -Bucket zuno-public `
      -Endpoint https://<account-id>.r2.cloudflarestorage.com -KeyPrefix rent

.EXAMPLE
  # The same, for real:
  .\copy-uploads-to-bucket.ps1 -Source ..\Zuno_rent\src\Zuno.Rent.Api\wwwroot\uploads -Bucket zuno-public `
      -Endpoint https://<account-id>.r2.cloudflarestorage.com -KeyPrefix rent -Apply
#>
param(
    [Parameter(Mandatory)] [string] $Source,
    [Parameter(Mandatory)] [string] $Bucket,
    [string] $Endpoint = '',
    [string] $KeyPrefix = '',
    [string] $Region = 'auto',
    [switch] $Apply
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command aws -ErrorAction SilentlyContinue)) {
    throw 'The AWS CLI is not installed. Install it from https://aws.amazon.com/cli/ and run this again.'
}
if (-not $env:AWS_ACCESS_KEY_ID -or -not $env:AWS_SECRET_ACCESS_KEY) {
    throw 'Set $env:AWS_ACCESS_KEY_ID and $env:AWS_SECRET_ACCESS_KEY to the bucket''s API token first.'
}
if (-not (Test-Path $Source -PathType Container)) {
    throw "No folder at $Source."
}

$prefix = $KeyPrefix.Trim('/')
$target = if ($prefix) { "s3://$Bucket/$prefix/" } else { "s3://$Bucket/" }

$arguments = @('s3', 'cp', (Resolve-Path $Source).Path, $target, '--recursive', '--region', $Region)
if ($Endpoint) { $arguments += @('--endpoint-url', $Endpoint) }
if (-not $Apply) { $arguments += '--dryrun' }

Write-Host ("{0} {1} -> {2}" -f $(if ($Apply) { 'Copying' } else { 'Dry run, nothing copied:' }), $Source, $target)
& aws @arguments
if ($LASTEXITCODE -ne 0) { throw "aws s3 cp failed (exit $LASTEXITCODE)." }
if (-not $Apply) { Write-Host 'Add -Apply to copy for real.' -ForegroundColor Yellow }
