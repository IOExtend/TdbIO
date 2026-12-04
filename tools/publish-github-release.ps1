$ErrorActionPreference = 'Stop'

$files = @(Get-ChildItem artifacts -File | ForEach-Object { $_.FullName })
$tagName = $env:GITHUB_REF_NAME
# A version with a hyphen is a prerelease.
$flags = @()
if ($tagName.Contains('-')) { $flags += '--prerelease' }

# Only a missing release goes on to create one; any other failure of the lookup (auth, network) stops here.
$view = gh release view $tagName --json isDraft 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -and $view -notmatch 'release not found') {
  throw "gh release view failed with exit code ${LASTEXITCODE}: $view"
}
if ($LASTEXITCODE -eq 0) {
  Write-Host "Updating existing release $tagName..."
  gh release upload $tagName @files --clobber
  if ($LASTEXITCODE -ne 0) { throw "gh release upload failed with exit code $LASTEXITCODE" }
  if (($view | ConvertFrom-Json).isDraft) { $flags += '--draft=false' }
  gh release edit $tagName --notes-file release-notes.md @flags
  if ($LASTEXITCODE -ne 0) { throw "gh release edit failed with exit code $LASTEXITCODE" }
} else {
  Write-Host "Creating release $tagName..."
  gh release create $tagName --verify-tag --title $tagName --notes-file release-notes.md @flags @files
  if ($LASTEXITCODE -ne 0) { throw "gh release create failed with exit code $LASTEXITCODE" }
}
